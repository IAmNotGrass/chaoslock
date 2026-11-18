using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ChaoslockServer;

/// <summary>
/// Prepares and runs one Deadworks server: mirror the game, install Deadworks and the plugin,
/// launch it headless with its output piped here, and type commands into its console.
/// </summary>
sealed partial class ServerHost {
	private const string PluginName = "Chaoslock";
	private const string ServerCfg = "chaos_server.cfg";

	public static string AppDir => _appDir.Value;
	private static readonly Lazy<string> _appDir = new(() => Rename.DataFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
	public static string SettingsFile => Path.Combine(AppDir, "settings.json");

	public Settings Settings { get; } = Settings.Load(SettingsFile);

	public string? ClientDir { get; private set; }
	public string? Root { get; private set; }
	public ServerTree? Tree { get; private set; }
	private string? _dotnet;

	private Process? _process;
	private CancellationTokenSource? _watch;
	private readonly SemaphoreSlim _sendGate = new(1, 1);
	private volatile string? _awaitingEcho;
	private TaskCompletionSource? _echo;

	/// <summary>What players type to join, once the server is up.</summary>
	public event Action<string>? ConnectReady;
	/// <summary>The server process ended (stopped, crashed or closed).</summary>
	public event Action<int>? Exited;

	public bool Running => _process is { HasExited: false };

	public string? PluginConfigFile => Tree == null ? null : Path.Combine(Tree.Configs, PluginName, $"{PluginName}.jsonc");

	/// <summary>
	/// The plugin's config file, also before the server was ever started on this PC: found from
	/// the Deadlock folder, and written from the default the exe carries if it isn't there yet.
	/// </summary>
	public string? LocatePluginConfig() {
		if (PluginConfigFile is { } known && File.Exists(known)) return known;
		var client = ClientDir ?? (Settings.DeadlockDir is { } d && Steam.IsDeadlockDir(d) ? d : Steam.FindDeadlock());
		if (client == null) return null;
		var win64 = Path.Combine(ServerRoot(client), "server", "game", "bin", "win64");
		Rename.ServerFiles(Path.Combine(win64, "managed", "plugins"), Path.Combine(win64, "configs"));
		var file = Path.Combine(win64, "configs", PluginName, $"{PluginName}.jsonc");
		if (!File.Exists(file)) {
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			using var src = Assembly.GetExecutingAssembly().GetManifestResourceStream($"{PluginName}.jsonc")!;
			using var dst = File.Create(file);
			src.CopyTo(dst);
		}
		return file;
	}
	/// <summary>Where the plugin writes it (game/bin, one up from its win64 base directory); older builds used win64.</summary>
	public string? ProbeLogFile => Tree == null ? null
		: new[] { Path.Combine(Tree.Win64, "..", "chaos_probe.log"), Path.Combine(Tree.Win64, "chaos_probe.log") }
			.Select(Path.GetFullPath).FirstOrDefault(File.Exists) ?? Path.GetFullPath(Path.Combine(Tree.Win64, "..", "chaos_probe.log"));

	// ── Prepare ────────────────────────────────────────────────────

	/// <summary>Everything up to launching. <paramref name="askDeadlockDir"/> is called when auto-detection fails.</summary>
	/// <summary>Which part of <see cref="Prepare"/> is running: "components", "sync", then "done".</summary>
	public event Action<string>? Stage;

	public async Task Prepare(Func<string?> askDeadlockDir) {
		Log.Step("查找 Deadlock");
		ClientDir = Settings.DeadlockDir is { } saved && Steam.IsDeadlockDir(saved) ? saved : Steam.FindDeadlock();
		while (ClientDir == null) {
			Log.Warn("没有自动找到 Deadlock，请选择 Deadlock 安装目录（包含 game 文件夹的那一层）");
			var picked = askDeadlockDir() ?? throw new OperationCanceledException("已取消");
			if (Steam.IsDeadlockDir(picked)) ClientDir = picked;
			else if (Steam.IsDeadlockDir(Path.GetDirectoryName(picked) ?? "")) ClientDir = Path.GetDirectoryName(picked);
		}
		Log.Ok(ClientDir);
		Settings.DeadlockDir = ClientDir;
		SaveSettings();

		Root = ServerRoot(ClientDir);
		Directory.CreateDirectory(Root);
		Log.Ok($"服务器目录: {Root}");

		Stage?.Invoke("components");
		Log.Step("准备 .NET 运行时");
		_dotnet = await Downloads.EnsureDotnet(Path.Combine(Root, "dotnet"));
		Log.Ok(Path.GetFileName(_dotnet));

		Log.Step("准备 Deadworks");
		var (tag, release) = await Downloads.EnsureDeadworks(Path.Combine(Root, "deadworks"));
		Log.Ok(tag);

		Stage?.Invoke("sync");
		Log.Step("同步游戏文件到服务器目录（首次需要一两分钟，之后只处理有变化的文件）");
		Tree = new ServerTree(ClientDir, Path.Combine(Root, "server"));
		Tree.Sync(ServerTree.ReleaseFiles(release));
		Tree.ApplyRelease(release);
		File.WriteAllText(Tree.GameInfo, GameInfo.Render(File.ReadAllText(Tree.ClientGameInfo), Settings.Sdr));
		Log.Ok(Tree.UsedCopyFallback ? "完成（部分文件为复制）" : "完成");

		Log.Step("安装 Chaoslock 插件");
		InstallPlugin(Tree);
		if (Steam.LastUser() is { } host) {
			MakeAdmin(Tree, host.SteamId64, host.Name);
			Log.Ok($"已把 {host.Name} 设为服务器管理员");
		}
		WriteServerCfg(Tree, Settings);
		Log.Status("");
		Stage?.Invoke("done");
	}

	public void SaveSettings() {
		Directory.CreateDirectory(AppDir);
		Settings.Save(SettingsFile);
	}

	/// <summary>%LOCALAPPDATA%\Chaoslock when it is on the game's disk (hardlinks only work within a volume), else &lt;game disk&gt;:\Chaoslock.</summary>
	public static string ServerRoot(string client) {
		var drive = Path.GetPathRoot(client)!;
		return string.Equals(Path.GetPathRoot(AppDir), drive, StringComparison.OrdinalIgnoreCase)
			? AppDir
			: Rename.DataFolder(drive);
	}

	/// <summary>Where Deadworks loads plugins from (and watches, reloading a plugin whose file changes).</summary>
	public string? PluginDir => Tree == null ? null : Path.Combine(Tree.Win64, "managed", "plugins");

	private static void InstallPlugin(ServerTree tree) {
		var asm = Assembly.GetExecutingAssembly();
		var pluginDir = Path.Combine(tree.Win64, "managed", "plugins");
		Directory.CreateDirectory(pluginDir);
		Rename.ServerFiles(pluginDir, tree.Configs);
		// A plugin from the update server, when it's at least as new as the one in this exe.
		if (Updater.PluginToInstall() is { } updated) {
			File.Copy(updated, Path.Combine(pluginDir, $"{PluginName}.dll"), true);
			Log.Ok("插件已安装（来自更新服务器）");
		} else {
			using (var dll = asm.GetManifestResourceStream($"{PluginName}.dll")!)
			using (var dst = File.Create(Path.Combine(pluginDir, $"{PluginName}.dll")))
				dll.CopyTo(dst);
			Log.Ok("插件已安装");
		}

		// Keep the host's edits: only write the default config the first time.
		var cfg = Path.Combine(tree.Configs, PluginName, $"{PluginName}.jsonc");
		if (!File.Exists(cfg)) {
			Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
			using var src = asm.GetManifestResourceStream($"{PluginName}.jsonc")!;
			using var dst = File.Create(cfg);
			src.CopyTo(dst);
		}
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
				Log.Warn("players.jsonc 格式有误，未自动添加管理员");
				return;
			}
		}
		if (players[steamId64] is JsonObject existing &&
			existing["roles"] is JsonArray roles && roles.Any(r => (string?)r == "admin"))
			return;
		players[steamId64] = new JsonObject { ["name"] = name, ["roles"] = new JsonArray("admin") };
		File.WriteAllText(file, players.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
	}

	private static void WriteServerCfg(ServerTree tree, Settings s) {
		Directory.CreateDirectory(tree.CitadelCfg);
		File.WriteAllText(Path.Combine(tree.CitadelCfg, ServerCfg),
			"// Written by Chaoslock.exe on every start.\n" +
			$"hostname \"{s.Name}\"\n" +
			$"sv_password \"{s.Password}\"\n" +
			"sv_pausable 1\n"); // lets the pause button work; setpause is ignored otherwise
	}

	// ── Run ────────────────────────────────────────────────────────

	/// <summary>
	/// Starts deadworks.exe without a window, its output piped to the log.
	/// </summary>
	/// <remarks>
	/// Same recipe as the official launcher: a hidden console of its own, stdin left on that
	/// console (this app has none, so the handle passed is null) and stdout/stderr on pipes.
	/// A piped stdin makes the engine spam errors and ignore input; commands are typed into the
	/// hidden console instead (<see cref="ConsoleInput"/>).
	/// </remarks>
	public void Launch() {
		if (Tree == null || _dotnet == null) throw new InvalidOperationException("Prepare first");
		_connect = null;
		KillLeftovers(Tree.Win64);
		if (!PortFree(Settings.Port))
			throw new Exception($"UDP 端口 {Settings.Port} 被其他程序占用（可能是另一个服务器或游戏）。关掉它，或在「设置」里换一个端口。");
		ConsoleInput.ResetStdHandles();
		var psi = new ProcessStartInfo(Path.Combine(Tree.Win64, "deadworks.exe")) {
			WorkingDirectory = Tree.Win64,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8,
		};
		foreach (var a in ServerArgs(Settings)) psi.ArgumentList.Add(a);
		psi.Environment["DOTNET_ROOT"] = _dotnet;

		var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
		p.OutputDataReceived += (_, e) => OnOutput(e.Data);
		p.ErrorDataReceived += (_, e) => OnOutput(e.Data);
		p.Exited += (_, _) => {
			_watch?.Cancel();
			Exited?.Invoke(SafeExitCode(p));
		};
		if (!p.Start()) throw new Exception("服务器启动失败");
		JobObject.Add(p);
		p.BeginOutputReadLine();
		p.BeginErrorReadLine();
		_process = p;
		Log.Ok("服务器已启动，正在加载地图…");

		_watch = new CancellationTokenSource();
		_ = WaitForReady(_watch.Token);
	}

	/// <summary>
	/// A server that crashed can take a few seconds to die and keeps its port meanwhile; a new
	/// one started on top of it fails to bind and crashes too. Only ours (by path) are touched.
	/// </summary>
	private static void KillLeftovers(string win64) {
		foreach (var p in Process.GetProcessesByName("deadworks")) {
			try {
				var path = p.MainModule?.FileName;
				if (path == null || !path.StartsWith(win64, StringComparison.OrdinalIgnoreCase)) continue;
				Log.Warn($"结束上次残留的服务器进程（PID {p.Id}）");
				p.Kill(entireProcessTree: true);
				p.WaitForExit(10_000);
			} catch (Exception ex) {
				Log.Warn($"无法结束残留进程 {p.Id}：{ex.Message}");
			} finally {
				p.Dispose();
			}
		}
	}

	/// <summary>True when nothing on this PC holds the game port; retried briefly while a dying process lets go.</summary>
	private static bool PortFree(int port) {
		for (int i = 0; i < 10; i++) {
			try {
				using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
				return true;
			} catch (SocketException) {
				Thread.Sleep(500);
			}
		}
		return false;
	}

	private static int SafeExitCode(Process p) {
		try { return p.ExitCode; } catch { return -1; }
	}

	// "SV:  ServerSteamID=[A:1:570253314:51555] (90293420156608514)." and status's "steamid : [A:1:…] (…)".
	// Players must use the bracketed form; the SteamID64 in parentheses doesn't connect.
	[GeneratedRegex(@"\[A:1:\d+:\d+\]")]
	private static partial Regex SdrId();

	private string? _connect;

	private void OnOutput(string? line) {
		if (line == null) return;
		Log.Server(line);
		// Plugin load results are easy to miss among thousands of lines; call them out.
		if (line.Contains("[PluginLoader] Failed to load", StringComparison.Ordinal))
			Log.Error($"插件加载失败，事件不会生效：{line[(line.IndexOf("Failed to load", StringComparison.Ordinal))..]}。请导出日志发给开发者。");
		else if (line.Contains("[Chaos] Loaded with", StringComparison.Ordinal))
			Log.Ok("Chaoslock 插件已加载");
		if (_awaitingEcho is { } cmd && line.Trim().EndsWith(cmd, StringComparison.Ordinal))
			_echo?.TrySetResult();
		// Logged once the server has signed in to Steam, i.e. when it can take players.
		if (_connect == null && line.Contains("ServerSteamID", StringComparison.Ordinal)) {
			if (Settings.Sdr) TakeSdrId(line);
			else Announce($"connect {LanIp() ?? "你的公网IP"}:{Settings.Port}");
		}
	}

	private bool TakeSdrId(string text) {
		if (SdrId().Match(text) is not { Success: true } m) return false;
		Announce($"connect {m.Value}");
		return true;
	}

	private void Announce(string connect) {
		if (_connect != null) return;
		_connect = connect;
		ConnectReady?.Invoke(Settings.Password.Length > 0 ? $"password {Settings.Password}; {connect}" : connect);
	}

	/// <summary>Warns if the server never logs its Steam ID (and so never shows a connect command).</summary>
	private async Task WaitForReady(CancellationToken ct) {
		try {
			await Task.Delay(TimeSpan.FromMinutes(10), ct);
		} catch (OperationCanceledException) {
			return;
		}
		if (_connect == null)
			Log.Warn("等了 10 分钟仍没取到连接地址。在命令框输入 status，找 steamid 那一行的 [A:1:…]");
	}

	/// <summary>
	/// Types a console command into the server. Its output arrives in the log like any other
	/// server output. Commands go one at a time, each waiting briefly for the server's echo.
	/// </summary>
	/// <remarks>
	/// Deadworks registers plugin commands for the console as <c>dw_&lt;name&gt;</c>, so a bare
	/// <c>chaos_…</c> gets the prefix added.
	/// </remarks>
	public async Task Command(string command) {
		var p = _process;
		if (p == null || p.HasExited) throw new InvalidOperationException("服务器没有在运行");
		command = command.Trim();
		if (command.Length == 0) return;
		if (command.StartsWith("chaos_", StringComparison.Ordinal)) command = "dw_" + command;

		await _sendGate.WaitAsync();
		try {
			_echo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_awaitingEcho = command;
			await Task.Run(() => ConsoleInput.SendLine(p.Id, command));
			await Task.WhenAny(_echo.Task, Task.Delay(3000));
		} finally {
			_awaitingEcho = null;
			_sendGate.Release();
		}
	}

	/// <summary>Asks the server to quit, then kills it if it hasn't after a few seconds.</summary>
	public async Task Stop() {
		var p = _process;
		if (p == null || p.HasExited) return;
		Log.Step("停止服务器");
		try { await Command("quit"); } catch (Exception ex) { Log.Warn($"无法发送 quit（{ex.Message}），直接结束进程"); }
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
		try {
			await p.WaitForExitAsync(cts.Token);
		} catch (OperationCanceledException) {
			p.Kill(entireProcessTree: true);
		}
	}

	/// <summary>Same flags the official Deadworks launcher uses.</summary>
	private static List<string> ServerArgs(Settings s) {
		var a = new List<string> {
			"-dedicated", "-console", "-insecure", "-allow_no_lobby_connect",
			"-maxplayers", s.MaxPlayers.ToString(),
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
		return a;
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
}
