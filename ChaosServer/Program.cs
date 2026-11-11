using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ChaosServer;

static class Program {
	private const string PluginName = "ChaosEventsPlugin";
	private const string ServerCfg = "chaos_server.cfg";

	static async Task<int> Main(string[] args) {
		Console.OutputEncoding = System.Text.Encoding.UTF8;
		Console.Title = "Deadlock 混沌服务器";
		Ui.Title("Deadlock 混沌服务器 · 一键开服");
		Ui.Info("所有服务器文件都放在独立目录，不会修改你的 Deadlock 游戏目录。");

		try {
			await Run(args);
			return 0;
		} catch (Exception ex) {
			Ui.Error(ex.Message);
			Ui.Info("按回车退出");
			Console.ReadLine();
			return 1;
		}
	}

	private static async Task Run(string[] args) {
		// ── 1. Find Deadlock ─────────────────────────────────────────
		Ui.Step("查找 Deadlock");
		var bootstrapSettings = Path.Combine(AppContext.BaseDirectory, "settings.json");
		var client = Steam.FindDeadlock();
		while (client == null) {
			Ui.Warn("没有自动找到 Deadlock。请把 Deadlock 安装目录粘贴进来（包含 game 文件夹的那一层，例如 D:\\SteamLibrary\\steamapps\\common\\Deadlock）");
			var input = Ui.Ask("Deadlock 目录", "").Trim('"');
			if (Steam.IsDeadlockDir(input)) client = Path.GetFullPath(input);
		}
		Ui.Ok(client);

		// ── 2. Server folder on the same disk (hardlinks only work within a volume) ──
		var root = ServerRoot(client);
		Directory.CreateDirectory(root);
		Ui.Ok($"服务器目录: {root}");

		var settingsFile = Path.Combine(root, "settings.json");
		var settings = Settings.Load(File.Exists(settingsFile) ? settingsFile : bootstrapSettings);
		bool firstRun = !File.Exists(settingsFile);
		if (firstRun || args.Contains("--setup")) {
			Ui.Step("服务器设置（直接回车使用默认值）");
			settings.Edit();
		} else {
			Ui.Info($"名称「{settings.Name}」 地图 {settings.Map} 端口 {settings.Port} {(settings.Sdr ? "Steam 中继" : "直连")}{(settings.Password.Length > 0 ? " 有密码" : "")}");
			Ui.Info("想改设置的话，用 --setup 参数启动，或删掉服务器目录里的 settings.json");
		}
		if (!Settings.CfgSafe(settings.Name) || !Settings.CfgSafe(settings.Password))
			throw new Exception("服务器名称和密码不能包含英文双引号或换行");
		settings.DeadlockDir = client;
		settings.Save(settingsFile);

		// ── 3. Runtime and Deadworks ─────────────────────────────────
		Ui.Step("准备 .NET 运行时");
		var dotnet = await Downloads.EnsureDotnet(Path.Combine(root, "dotnet"));
		Ui.Ok(Path.GetFileName(dotnet));

		Ui.Step("准备 Deadworks");
		var (tag, release) = await Downloads.EnsureDeadworks(Path.Combine(root, "deadworks"));
		Ui.Ok(tag);

		// ── 4. Mirror the game ───────────────────────────────────────
		Ui.Step("同步游戏文件到服务器目录（首次需要一两分钟，之后只处理有变化的文件）");
		var tree = new ServerTree(client, Path.Combine(root, "server"));
		tree.Sync(ServerTree.ReleaseFiles(release));
		tree.ApplyRelease(release);
		File.WriteAllText(tree.GameInfo, GameInfo.Render(File.ReadAllText(tree.ClientGameInfo), settings.Sdr));
		Ui.Ok(tree.UsedCopyFallback ? "完成（部分文件为复制）" : "完成");

		// ── 5. Plugin, configs, admin ────────────────────────────────
		Ui.Step("安装混沌事件插件");
		InstallPlugin(tree);
		var host = Steam.LastUser();
		if (host is { } h) {
			MakeAdmin(tree, h.SteamId64, h.Name);
			Ui.Ok($"已把 {h.Name} 设为服务器管理员（可以使用 chaos_* 命令）");
		}
		var rconPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
		WriteServerCfg(tree, settings, rconPassword);

		// ── 6. Launch ────────────────────────────────────────────────
		Ui.Step("启动服务器");
		var exe = Path.Combine(tree.Win64, "deadworks.exe");
		// ShellExecute gives the server its own console window; it inherits our environment.
		Environment.SetEnvironmentVariable("DOTNET_ROOT", dotnet);
		var server = Process.Start(new ProcessStartInfo(exe, ServerArgs(settings)) {
			UseShellExecute = true,
			WorkingDirectory = tree.Win64,
		}) ?? throw new Exception("服务器启动失败");
		Ui.Ok("服务器窗口已打开（关闭那个窗口即可停止服务器）");
		Ui.Info("如果 Windows 防火墙弹窗询问 deadworks.exe，请点「允许」。");

		await ShowConnectInfo(server, settings, rconPassword);

		Ui.Info("\n这个窗口可以关掉了，服务器会继续运行。按回车关闭。");
		Console.ReadLine();
	}

	/// <summary>%LOCALAPPDATA%\DeadlockChaos when it is on the game's disk, else &lt;game disk&gt;:\DeadlockChaos.</summary>
	private static string ServerRoot(string client) {
		var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		var drive = Path.GetPathRoot(client)!;
		return string.Equals(Path.GetPathRoot(local), drive, StringComparison.OrdinalIgnoreCase)
			? Path.Combine(local, "DeadlockChaos")
			: Path.Combine(drive, "DeadlockChaos");
	}

	private static void InstallPlugin(ServerTree tree) {
		var asm = Assembly.GetExecutingAssembly();
		var pluginDir = Path.Combine(tree.Win64, "managed", "plugins");
		Directory.CreateDirectory(pluginDir);
		using (var dll = asm.GetManifestResourceStream($"{PluginName}.dll")!)
		using (var dst = File.Create(Path.Combine(pluginDir, $"{PluginName}.dll")))
			dll.CopyTo(dst);
		Ui.Ok("插件已更新");

		// Keep the host's edits: only write the default config the first time.
		var cfg = Path.Combine(tree.Configs, PluginName, $"{PluginName}.jsonc");
		if (!File.Exists(cfg)) {
			Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
			using var src = asm.GetManifestResourceStream($"{PluginName}.jsonc")!;
			using var dst = File.Create(cfg);
			src.CopyTo(dst);
		}
		Ui.Ok($"插件配置: {cfg}");
	}

	/// <summary>Adds the host to Deadworks' players.jsonc with the admin role, keeping existing entries.</summary>
	private static void MakeAdmin(ServerTree tree, string steamId64, string name) {
		var file = Path.Combine(tree.Configs, "permissions", "players.jsonc");
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		JsonObject players = new();
		if (File.Exists(file)) {
			try {
				players = JsonNode.Parse(File.ReadAllText(file), documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject ?? new();
			} catch {
				Ui.Warn("players.jsonc 格式有误，未自动添加管理员");
				return;
			}
		}
		if (players[steamId64] is JsonObject existing &&
			existing["roles"] is JsonArray roles && roles.Any(r => (string?)r == "admin"))
			return;
		players[steamId64] = new JsonObject { ["name"] = name, ["roles"] = new JsonArray("admin") };
		File.WriteAllText(file, players.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
	}

	private static void WriteServerCfg(ServerTree tree, Settings s, string rconPassword) {
		Directory.CreateDirectory(tree.CitadelCfg);
		File.WriteAllText(Path.Combine(tree.CitadelCfg, ServerCfg),
			"// Written by ChaosServer.exe on every start.\n" +
			$"hostname \"{s.Name}\"\n" +
			$"sv_password \"{s.Password}\"\n" +
			$"rcon_password \"{rconPassword}\"\n");
	}

	/// <summary>Same flags the official Deadworks launcher uses, plus RCON so we can read the SDR address.</summary>
	private static string ServerArgs(Settings s) {
		var a = new List<string> {
			"-dedicated", "-console", "-insecure", "-allow_no_lobby_connect",
			"-maxplayers", s.MaxPlayers.ToString(), "-usercon",
		};
		if (s.Sdr) a.Add("-nomaster");
		a.AddRange([
			"+hostport", s.Port.ToString(),
			"+tv_citadel_auto_record", "0",
			"+spec_replay_enable", "0",
			"+tv_enable", "0",
			"+citadel_upload_replay_enabled", "0",
			"+exec", ServerCfg,
			"+map", s.Map,
		]);
		return string.Join(' ', a);
	}

	/// <summary>Waits for the server to come up, then prints what players type to join.</summary>
	private static async Task ShowConnectInfo(Process server, Settings s, string rconPassword) {
		Ui.Step("等待服务器加载地图（可能需要一两分钟）");
		var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(10);
		string? status = null;
		while (DateTime.UtcNow < deadline && !server.HasExited) {
			await Task.Delay(3000);
			try {
				using var rcon = await Rcon.Connect(s.Port, rconPassword);
				status = rcon.Execute("status");
				if (!s.Sdr || Regex.IsMatch(status, @"\[A:1:\d+:\d+\]")) break;
			} catch {
				Ui.Progress($"等待中… {(int)(deadline - DateTime.UtcNow).TotalSeconds}s");
			}
		}
		Ui.EndProgress();

		if (server.HasExited) throw new Exception("服务器窗口已关闭或启动失败。请查看服务器窗口里的报错（游戏刚更新时，Deadworks 可能需要等它发布新版本）");

		string connect;
		if (s.Sdr) {
			var id = status == null ? null : Regex.Match(status, @"\[A:1:\d+:\d+\]").Value;
			if (string.IsNullOrEmpty(id)) {
				Ui.Warn("没能自动取到中继地址。在服务器窗口输入 status，找到 steamid 那一行的 [A:1:…]，然后让朋友输入 connect [A:1:…]");
				return;
			}
			connect = $"connect {id}";
		} else {
			connect = $"connect {LanIp() ?? "你的公网IP"}:{s.Port}";
		}

		Ui.Step("服务器已就绪！");
		Ui.Info("让朋友打开 Deadlock，按 F7 打开控制台（需要先在 设置 → 选项 里启用控制台），输入：");
		if (s.Password.Length > 0) connect = $"password {s.Password}; {connect}";
		Ui.Highlight(connect);
		if (TryCopyToClipboard(connect)) Ui.Ok("已复制到剪贴板");
		Ui.Info($"你自己在这台电脑上玩，输入：connect 127.0.0.1:{s.Port}");
		if (s.Sdr) Ui.Info("Steam 中继地址每次开服都会变，重启服务器后要把新地址发给朋友。");
		else Ui.Info($"直连模式需要在路由器上把 UDP {s.Port} 端口转发到这台电脑（上面显示的是局域网 IP，外网朋友要用你的公网 IP）。");
		Ui.Info("管理命令（在游戏控制台或服务器窗口输入）：chaos_list、chaos_next [事件]、chaos_start、chaos_stop、chaos_debug on");
	}

	private static string? LanIp() {
		try {
			using var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
			sock.Connect("192.0.2.1", 9); // picks the default route; sends nothing
			return (sock.LocalEndPoint as IPEndPoint)?.Address.ToString();
		} catch {
			return null;
		}
	}

	private static bool TryCopyToClipboard(string text) {
		try {
			using var clip = Process.Start(new ProcessStartInfo("clip.exe") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
			clip.StandardInput.Write(text);
			clip.StandardInput.Close();
			clip.WaitForExit(2000);
			return true;
		} catch {
			return false;
		}
	}
}
