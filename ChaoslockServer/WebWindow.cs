using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ChaoslockServer;

/// <summary>
/// The app's window: the web UI in ui/ (shipped inside the exe) shown in WebView2, with the
/// server, updates and settings behind it. The page and this class talk in JSON messages; ui/app.js
/// lists them. It needs the WebView2 runtime (part of Windows 11, and of Windows 10 with Edge).
/// </summary>
sealed class WebWindow : Form {
	private const string Origin = "https://chaoslock.app/";
	private const string RepoUrl = "https://github.com/IAmNotGrass/chaoslock";
	private static readonly Color Back = Color.FromArgb(20, 17, 13);

	private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Back };
	private readonly System.Windows.Forms.Timer _flush = new() { Interval = 100 };
	private readonly System.Windows.Forms.Timer _updates = new() { Interval = 60_000 };
	private readonly ServerHost _host = new();
	private readonly GameImages _images;

	private readonly record struct Entry(string Text, LogKind Kind, bool Key);
	private readonly ConcurrentQueue<Entry> _pending = new();
	// Every line for the export; the page keeps its own copy for display.
	private readonly List<Entry> _all = new();
	private const int MaxEntries = 60_000;
	private volatile string? _progress;
	private volatile string? _stateLine;
	private DateTime _showAllUntil;

	private bool _ready;
	private string _state = "stopped";
	private string? _stateDetail;
	private string? _connect;
	private JsonObject? _currentMode;
	private DateTime _matchStart;
	private string? _appUpdateVersion;
	private string? _lastUpdateError;

	public static bool RuntimeAvailable() {
		try {
			return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
		} catch (Exception) {
			return false; // WebView2RuntimeNotFoundException, or a broken install
		}
	}

	public WebWindow() {
		Text = "Chaoslock";
		BackColor = Back;
		Size = new Size(1200, 800);
		MinimumSize = new Size(980, 640);
		StartPosition = FormStartPosition.CenterScreen;
		if (Environment.ProcessPath is { } exe) Icon = Icon.ExtractAssociatedIcon(exe);
		Controls.Add(_web);
		ModeStore.Load();
		_images = new GameImages(() => _host.ClientDir ?? (_host.Settings.DeadlockDir is { } d && Steam.IsDeadlockDir(d) ? d : Steam.FindDeadlock()));

		Log.Line += OnLog;
		Log.Progress += OnProgress;
		_flush.Tick += (_, _) => Flush();
		_flush.Start();

		_host.ConnectReady += cmd => OnUi(() => OnConnect(cmd));
		_host.Exited += code => OnUi(() => OnExited(code));
		_host.Stage += stage => OnUi(() => OnStage(stage));
		FormClosing += OnClosing;
		Shown += async (_, _) => await Init();

		_updates.Tick += async (_, _) => await CheckUpdates(quiet: true);
		_updates.Start();
		Log.Info($"服务器文件放在独立目录（{ServerHost.AppDir}），不会修改 Deadlock 游戏目录。");
	}

	private void OnProgress(string text) => _progress = text;

	protected override void OnFormClosed(FormClosedEventArgs e) {
		_flush.Stop();
		_updates.Stop();
		_images.Dispose();
		Log.Line -= OnLog;
		Log.Progress -= OnProgress;
		base.OnFormClosed(e);
	}

	protected override void OnHandleCreated(EventArgs e) {
		base.OnHandleCreated(e);
		DarkTitleBar();
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

	private void DarkTitleBar() {
		try {
			int on = 1;
			if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
			int caption = ColorTranslator.ToWin32(Color.FromArgb(14, 12, 9));
			DwmSetWindowAttribute(Handle, 35, ref caption, 4); // Windows 11 caption colour
		} catch (Exception) {
			// older Windows: keep the default title bar
		}
	}

	private void OnUi(Action action) {
		if (IsDisposed || !IsHandleCreated) return;
		try {
			BeginInvoke(action);
		} catch (InvalidOperationException) {
			// handle destroyed between the check and the call
		}
	}

	// ── WebView2 ───────────────────────────────────────────────────

	private async Task Init() {
		try {
			var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(ServerHost.AppDir, "webview"));
			await _web.EnsureCoreWebView2Async(env);
		} catch (Exception ex) {
			Program.ExplainWebView2($"界面组件 WebView2 启动失败（{ex.Message}）。");
			Close();
			return;
		}
		var core = _web.CoreWebView2;
		core.Settings.AreDefaultContextMenusEnabled = false;
		core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
		core.Settings.IsZoomControlEnabled = false;
		core.Settings.IsStatusBarEnabled = false;
		core.Settings.AreBrowserAcceleratorKeysEnabled = false; // no F5 / Ctrl+R reloading the app away
		core.AddWebResourceRequestedFilter(Origin + "*", CoreWebView2WebResourceContext.All);
		core.WebResourceRequested += Serve;
		core.WebMessageReceived += (_, e) => {
			try {
				OnMessage(JsonNode.Parse(e.WebMessageAsJson)!.AsObject());
			} catch (Exception ex) {
				Log.Error($"界面消息处理失败：{ex.Message}");
			}
		};
		// Links leave the app for the browser.
		core.NewWindowRequested += (_, e) => { e.Handled = true; OpenUrl(e.Uri); };
		core.NavigationStarting += (_, e) => {
			if (e.Uri.StartsWith(Origin, StringComparison.Ordinal)) return;
			e.Cancel = true;
			OpenUrl(e.Uri);
		};
		core.ProcessFailed += (_, e) => Log.Error($"界面进程出错（{e.ProcessFailedKind}），可以重启程序");
		_web.Source = new Uri(Origin + "index.html");
		Updater.CleanUpOldExe();
	}

	// ui/ files are embedded as "ui/<path>" (backslashes when built on Windows).
	private static readonly Dictionary<string, string> Files = Assembly.GetExecutingAssembly().GetManifestResourceNames()
		.Where(n => n.StartsWith("ui/", StringComparison.Ordinal) || n.StartsWith("ui\\", StringComparison.Ordinal))
		.ToDictionary(n => n[3..].Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

	private void Serve(object? sender, CoreWebView2WebResourceRequestedEventArgs e) {
		var env = _web.CoreWebView2.Environment;
		var path = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath.TrimStart('/'));
		if (path.Length == 0) path = "index.html";
		if (path.StartsWith("game-image/", StringComparison.Ordinal)) {
			var png = _images.Png(path["game-image/".Length..]);
			e.Response = png == null
				? env.CreateWebResourceResponse(null, 404, "Not Found", "")
				: env.CreateWebResourceResponse(new MemoryStream(png), 200, "OK", "Content-Type: image/png\r\nCache-Control: max-age=86400");
			return;
		}
		if (!Files.TryGetValue(path, out var name)) {
			e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
			return;
		}
		var data = new MemoryStream();
		using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!) s.CopyTo(data);
		data.Position = 0;
		var type = Path.GetExtension(path).ToLowerInvariant() switch {
			".html" => "text/html; charset=utf-8",
			".css" => "text/css; charset=utf-8",
			".js" => "text/javascript; charset=utf-8",
			".woff2" => "font/woff2",
			".png" => "image/png",
			_ => "application/octet-stream",
		};
		e.Response = env.CreateWebResourceResponse(data, 200, "OK", $"Content-Type: {type}\r\nCache-Control: no-store");
	}

	private void Post(JsonObject message) {
		if (!_ready || IsDisposed) return;
		try {
			_web.CoreWebView2?.PostWebMessageAsJson(message.ToJsonString());
		} catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) {
			// the window is closing; nothing left to show it in
		}
	}

	private void Post(string type, params (string Key, JsonNode? Value)[] fields) {
		var m = new JsonObject { ["type"] = type };
		foreach (var (k, v) in fields) m[k] = v;
		Post(m);
	}

	private void Status(string text) => Post("status", ("text", text));

	// ── Messages from the page ─────────────────────────────────────

	private void OnMessage(JsonObject m) {
		var s = _host.Settings;
		switch ((string?)m["type"]) {
			case "ready":
				_ready = true;
				SendEverything();
				_ = CheckUpdates(quiet: true);
				StartAutoPrepare();
				break;
			case "start":
				_ = StartServer(m["mode"]!.AsObject(), m["room"] as JsonObject);
				break;
			case "stop":
				_ = StopServer();
				break;
			case "switchMode":
				_ = SwitchMode(m["mode"]!.AsObject());
				break;
			case "command":
				_ = Run((string?)m["text"] ?? "");
				break;
			case "copy":
				if ((string?)m["text"] is { Length: > 0 } text) Clipboard.SetText(text);
				break;
			case "open":
				Open((string?)m["what"]);
				break;
			case "player":
				int slot = (int?)m["slot"] ?? -1;
				_ = Run(((string?)m["act"]) == "kick" ? $"chaos_kick {slot}" : $"chaos_team {slot}");
				break;
			case "saveRoom":
				SaveRoom(m["room"] as JsonObject);
				break;
			case "saveSettings": {
				var d = m["data"]!;
				var name = ((string?)d["name"] ?? "").Trim();
				if (!Settings.CfgSafe(name)) { Post("serverStatus", ("text", "服务器名称不能包含英文双引号或换行")); break; }
				s.Name = name.Length > 0 ? name : "Chaoslock";
				s.Port = Math.Clamp((int?)d["port"] ?? s.Port, 1025, 65535);
				var dir = ((string?)d["deadlockDir"] ?? "").Trim();
				s.DeadlockDir = dir.Length > 0 ? dir : null;
				_host.SaveSettings();
				Post("serverStatus", ("text", _host.Running ? "设置已保存，重启服务器后生效" : "设置已保存"));
				if (_prepStage is "notfound" or "failed") StartAutoPrepare();
				break;
			}
			case "setDevMode":
				s.DevMode = (bool?)m["on"] ?? false;
				_host.SaveSettings();
				break;
			case "checkUpdates":
				_ = CheckUpdates(quiet: false);
				break;
			case "saveMode":
				ModeStore.Upsert(m["mode"]!.AsObject());
				ModeStore.Save();
				// quiet: saved from the 开局 panel, so the 玩法 page keeps whatever it has open.
				Post((bool?)m["quiet"] == true ? ModesMessage()
					: ModesMessage(edit: (string?)m["mode"]!["id"], status: (bool?)m["edit"] == true ? "已复制，可以开始修改" : "已保存"));
				break;
			case "resetMode":
				ModeStore.Reset((string?)m["id"] ?? "");
				ModeStore.Save();
				Post(ModesMessage(edit: (string?)m["id"], status: "已恢复默认"));
				break;
			case "deleteMode":
				ModeStore.Delete((string?)m["id"] ?? "");
				ModeStore.Save();
				Post(ModesMessage(edit: "chaos"));
				break;
			case "restartApp":
				RestartApp();
				break;
			case "closeConfirmed":
				_ = CloseWithServer();
				break;
		}
	}

	private void SendEverything() {
		UpdateVersions();
		var s = _host.Settings;
		Post("settings", ("data", new JsonObject {
			["name"] = s.Name, ["password"] = s.Password, ["map"] = s.Map, ["maxPlayers"] = s.MaxPlayers,
			["sdr"] = s.Sdr, ["port"] = s.Port, ["deadlockDir"] = s.DeadlockDir ?? "", ["devMode"] = s.DevMode,
		}));
		Post(ModesMessage());
		SendReadiness();
		SendState();
		if (_connect != null) Post("connect", ("command", _connect));
		Post("current", ("mode", (string?)_currentMode?["id"]));
		if (_appUpdateVersion != null) Post("appUpdate", ("version", _appUpdateVersion));
		var recent = _all.TakeLast(4000).ToList();
		if (recent.Count > 0) Post("log", ("entries", Entries(recent)));
	}

	private JsonObject ModesMessage(string? edit = null, string? status = null) {
		var m = new JsonObject { ["type"] = "modes", ["custom"] = ModeStore.Custom.DeepClone(), ["adjusted"] = ModeStore.Adjusted.DeepClone(), ["selected"] = ModeStore.Selected };
		if (edit != null) m["edit"] = edit;
		if (status != null) m["status"] = status;
		return m;
	}

	private void SaveRoom(JsonObject? room) {
		if (room == null) return;
		var s = _host.Settings;
		var password = (string?)room["password"] ?? "";
		if (!Settings.CfgSafe(password)) { Status("密码不能包含英文双引号或换行"); return; }
		s.Map = (string?)room["map"] is { Length: > 0 } map ? map : "dl_midtown";
		s.MaxPlayers = Math.Clamp((int?)room["maxPlayers"] ?? s.MaxPlayers, 1, 32);
		s.Password = password;
		s.Sdr = (bool?)room["sdr"] ?? s.Sdr;
		_host.SaveSettings();
	}

	// Getting the server ready (Prepare: components, game files, plugin) starts by itself when the
	// window opens, so the first start doesn't wait for it; the 开局 page shows how far it got.
	private Task? _autoPrepare;
	private string _prepStage = "idle"; // idle, notfound, components, sync, done, failed
	private string? _prepError;

	private void StartAutoPrepare() {
		if (_autoPrepare is { IsCompleted: false } || _prepStage == "done" || _host.Running) return;
		_autoPrepare = AutoPrepare();
	}

	private async Task AutoPrepare() {
		var s = _host.Settings;
		if ((s.DeadlockDir is { } d && Steam.IsDeadlockDir(d) ? d : Steam.FindDeadlock()) == null) {
			_prepStage = "notfound";
			SendReadiness();
			return;
		}
		_prepStage = "components";
		SendReadiness();
		try {
			await Task.Run(() => _host.Prepare(() => null));
		} catch (Exception ex) {
			_prepStage = "failed";
			_prepError = ex.Message;
			Log.Warn($"开服准备没有完成：{ex.Message}（开服时会重试）");
			SendReadiness();
		}
	}

	private void OnStage(string stage) {
		if (_prepStage == "done") return; // later starts run Prepare again; the card stays folded away
		_prepStage = stage;
		SendReadiness();
	}

	/// <summary>The 开局 page's checklist: the game, the server components, the game files.</summary>
	private void SendReadiness() {
		var items = new JsonArray();
		void Item(string label, string state, string detail) => items.Add(new JsonObject { ["label"] = label, ["state"] = state, ["detail"] = detail });
		const string Components = "服务器组件", Files = "同步游戏文件";
		string order = "components sync done";
		string StateOf(string step) => _prepStage == "failed" ? (_prepError != null && step == "components" ? "fail" : "todo")
			: order.IndexOf(_prepStage, StringComparison.Ordinal) > order.IndexOf(step, StringComparison.Ordinal) ? "ok"
			: _prepStage == step ? "busy" : "todo";
		if (_prepStage == "notfound") {
			Item("找到 Deadlock", "fail", "没有自动找到，在「设置」里填 Deadlock 目录");
			Item(Components, "todo", "找到 Deadlock 后自动准备");
			Item(Files, "todo", "找到 Deadlock 后自动准备");
		} else {
			var client = _host.ClientDir ?? _host.Settings.DeadlockDir ?? Steam.FindDeadlock() ?? "";
			Item("找到 Deadlock", _prepStage == "idle" ? "busy" : "ok", client);
			Item(Components, StateOf("components"), StateOf("components") switch {
				"ok" => "Deadworks 和 .NET 运行时已就绪",
				"busy" => "下载和检查 Deadworks、.NET 运行时（第一次约 40 MB）",
				"fail" => $"失败：{_prepError}（开服时会重试）",
				_ => "等待中",
			});
			Item(Files, StateOf("sync"), StateOf("sync") switch {
				"ok" => "完成",
				"busy" => "从你的 Deadlock 链接游戏文件，不下载也不占额外空间",
				_ => "等待中",
			});
		}
		Post("readiness", ("items", items));
	}

	// ── Server ─────────────────────────────────────────────────────

	private void SetState(string state, string? detail = null) {
		_state = state;
		_stateDetail = detail;
		SendState();
	}

	private void SendState() => Post("state", ("state", _state), ("detail", _stateDetail));

	private async Task StartServer(JsonObject mode, JsonObject? room) {
		if (_state is not ("stopped" or "failed")) return;
		SaveRoom(room);
		ModeStore.Selected = (string?)mode["id"];
		ModeStore.Save();
		SetState("preparing");
		try {
			// Never two Prepares at once: wait for the one started with the window.
			if (_autoPrepare is { IsCompleted: false } auto) await auto;
			await CheckUpdates(quiet: true);
			await Task.Run(() => _host.Prepare(AskDeadlockDir));
			ApplyMode(mode);
			await Task.Run(_host.Launch); // may wait a few seconds for a dying server to free the port
			_currentMode = mode;
			Post("current", ("mode", (string?)mode["id"]));
			SetState("loading", _host.Settings.Map);
		} catch (Exception ex) {
			Log.Error(ex.Message);
			SetState("failed");
		}
	}

	private void ApplyMode(JsonObject mode) {
		var file = _host.PluginConfigFile ?? throw new InvalidOperationException("找不到插件配置文件");
		ModeConfig.Apply(file, mode);
		Log.Ok($"玩法：{(string?)mode["title"]}");
	}

	private string? AskDeadlockDir() => (string?)Invoke(() => {
		using var dlg = new FolderBrowserDialog { Description = "选择 Deadlock 安装目录（包含 game 文件夹的那一层）", UseDescriptionForTitle = true };
		return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
	});

	private async Task StopServer() {
		if (!_host.Running) return;
		SetState("stopping");
		await _host.Stop();
	}

	private async Task SwitchMode(JsonObject mode) {
		if (!_host.Running) return;
		try {
			ApplyMode(mode);
			ModeStore.Selected = (string?)mode["id"];
			ModeStore.Save();
			await Run("dw_reloadconfig Chaoslock");
			await Run($"citadel_allow_duplicate_heroes {(ModeConfig.DuplicateHeroes(mode) ? 1 : 0)}");
			await Run("chaos_restart");
			_currentMode = mode;
			Post("current", ("mode", (string?)mode["id"]));
			Status($"已切换到「{(string?)mode["title"]}」，比赛重新开始");
		} catch (Exception ex) {
			Log.Error($"切换玩法失败：{ex.Message}");
		}
	}

	private void OnConnect(string cmd) {
		_connect = cmd;
		_matchStart = DateTime.UtcNow;
		SetState("running", _host.Settings.Map);
		Post("connect", ("command", cmd));
		Log.Ok($"服务器已就绪！朋友加入命令：{cmd}");
		if (_currentMode != null) _ = Run($"citadel_allow_duplicate_heroes {(ModeConfig.DuplicateHeroes(_currentMode) ? 1 : 0)}");
	}

	private void OnExited(int code) {
		Log.Warn($"服务器已退出（退出码 {code}）。如果不是你手动停止的，请到「设置」保存日志发给开发者。");
		_connect = null;
		_currentMode = null;
		SetState("stopped");
		Post("current", ("mode", null));
		Post("live", ("live", null));
	}

	private async Task Run(string command) {
		command = command.Trim();
		if (command.Length == 0 || !_host.Running) return;
		// Whatever the server prints in reply is shown even under the key-only filter.
		_showAllUntil = DateTime.UtcNow.AddSeconds(2.5);
		if (command.EndsWith("chaos_restart", StringComparison.Ordinal)) _matchStart = DateTime.UtcNow;
		try {
			await _host.Command(command);
		} catch (Exception ex) {
			Log.Error($"命令失败：{ex.Message}");
		}
	}

	// ── Log and live state ─────────────────────────────────────────

	private void OnLog(string text, LogKind kind) {
		if (kind == LogKind.Server) {
			int i = text.IndexOf(LogFilter.StatePrefix, StringComparison.Ordinal);
			if (i >= 0) {
				_stateLine = text[(i + LogFilter.StatePrefix.Length)..];
				return;
			}
		}
		_pending.Enqueue(new Entry(text, kind, LogFilter.IsKey(text, kind, DateTime.UtcNow < _showAllUntil)));
	}

	private static JsonArray Entries(IEnumerable<Entry> entries) => new(entries.Select(e => (JsonNode)new JsonObject {
		["t"] = e.Text, ["k"] = e.Kind.ToString().ToLowerInvariant(), ["key"] = e.Key,
	}).ToArray());

	private void Flush() {
		if (_progress is { } p) {
			_progress = null;
			Post("progress", ("text", p));
		}
		if (_stateLine is { } line) {
			_stateLine = null;
			SendLive(line);
		}
		if (_pending.IsEmpty) return;
		var batch = new List<Entry>();
		while (batch.Count < 2000 && _pending.TryDequeue(out var e)) batch.Add(e);
		_all.AddRange(batch);
		if (_all.Count > MaxEntries) _all.RemoveRange(0, _all.Count - MaxEntries);
		Post("log", ("entries", Entries(batch)));
	}

	/// <summary>The plugin's state line, reshaped for the 对局 page.</summary>
	private void SendLive(string line) {
		if (_state != "running" || _currentMode == null) return;
		try {
			var s = JsonNode.Parse(line)!.AsObject();
			Post("live", ("live", new JsonObject {
				["mode"] = (string?)_currentMode["id"],
				["map"] = (string?)s["map"] ?? _host.Settings.Map,
				["uptime"] = (int)(DateTime.UtcNow - _matchStart).TotalSeconds,
				["players"] = s["players"]?.DeepClone() ?? new JsonArray(),
				["event"] = s["main"]?.DeepClone(),
				["next"] = s["next"]?.DeepClone(),
				["bonus"] = s["bonus"]?.DeepClone() ?? new JsonArray(),
			}));
		} catch (Exception) {
			// a line cut short; the next one comes two seconds later
		}
	}

	private void SaveLog() {
		using var dlg = new SaveFileDialog { FileName = $"chaos-server-{DateTime.Now:yyyyMMdd-HHmmss}.log", Filter = "日志 (*.log)|*.log|所有文件|*.*" };
		if (dlg.ShowDialog(this) != DialogResult.OK) return;
		static string Prefix(LogKind k) => k switch { LogKind.Step => "▶ ", LogKind.Ok => "✔ ", LogKind.Warn => "! ", LogKind.Error => "✘ ", _ => "" };
		File.WriteAllLines(dlg.FileName, _all.Select(e => Prefix(e.Kind) + e.Text), Encoding.UTF8);
		Log.Ok($"日志已保存：{dlg.FileName}");
		Status("日志已保存");
	}

	// ── Files and links ────────────────────────────────────────────

	private void Open(string? what) {
		switch (what) {
			case "config": OpenPath(_host.LocatePluginConfig(), "找不到插件配置（先在「设置」填好 Deadlock 目录）"); break;
			case "serverDir": OpenPath(_host.Root ?? ServerHost.AppDir, null); break;
			case "gameDir": OpenPath(_host.ClientDir ?? _host.Settings.DeadlockDir ?? Steam.FindDeadlock(), "没有找到 Deadlock 目录"); break;
			case "probe": OpenPath(_host.ProbeLogFile, "还没有探测日志（先开启记录）"); break;
			case "saveLog": SaveLog(); break;
			case "testing": OpenUrl($"{RepoUrl}/blob/main/TESTING.md"); break;
		}
	}

	private void OpenPath(string? path, string? missing) {
		if (path == null || (!File.Exists(path) && !Directory.Exists(path))) {
			Status(missing ?? $"找不到 {path}");
			return;
		}
		Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
	}

	private static void OpenUrl(string url) {
		if (url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith("http://", StringComparison.Ordinal))
			Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
	}

	// ── Updates ────────────────────────────────────────────────────

	private bool _checking, _appDownloading;

	private void UpdateVersions() =>
		Post("versions", ("app", Updater.Current.ToString(3)), ("plugin", Updater.PluginVersion));

	/// <summary>A new plugin goes into the running server at once (Deadworks reloads it); a new exe waits for a restart.</summary>
	private async Task CheckUpdates(bool quiet) {
		var url = _host.Settings.UpdateUrl;
		if (string.IsNullOrWhiteSpace(url) || _checking) return;
		_checking = true;
		try {
			var m = await Updater.FetchManifest(url);
			bool newPlugin = await Updater.UpdatePluginCache(url, m);
			if (_host.PluginDir is { } dir && _host.Running && Updater.DeployCachedPlugin(dir)) {
				Log.Ok($"插件已更新到 v{m.Version}，服务器正在热加载（正在进行的事件会先结束）");
				Post("banner", ("text", $"插件已更新到 v{m.Version}，服务器已自动热加载"), ("tone", "success"), ("seconds", 30));
			} else if (newPlugin) {
				Log.Ok($"已下载插件 v{m.Version}，下次启动服务器时使用");
				Post("banner", ("text", $"已下载插件 v{m.Version}，下次开服时生效"), ("tone", "success"), ("seconds", 30));
			}
			if (newPlugin) UpdateVersions();
			// The exe is big: fetched on its own track so plugin updates never wait for it.
			if (!_appDownloading && _appUpdateVersion == null) _ = DownloadApp(url, m);
			_lastUpdateError = null;
			if (!quiet) Post("serverStatus", ("text", $"已检查更新：最新 v{m.Version}，本程序 v{Updater.Current.ToString(3)}"));
		} catch (Exception ex) {
			if (!quiet || _lastUpdateError != ex.Message) Log.Warn($"检查更新失败：{ex.Message}");
			if (!quiet) Post("serverStatus", ("text", $"检查更新失败：{ex.Message}"));
			_lastUpdateError = ex.Message;
		} finally {
			_checking = false;
		}
	}

	private async Task DownloadApp(string url, Updater.Manifest m) {
		_appDownloading = true;
		try {
			if (await Updater.UpdateApp(url, m)) {
				_appUpdateVersion = m.Version;
				Post("appUpdate", ("version", m.Version));
				Log.Ok($"新版本 v{m.Version} 已下载，点右上角「重启以更新」生效");
			}
		} catch (Exception ex) {
			// The partial file stays; the next check (a minute later) carries on from it.
			Log.Warn($"程序更新暂未下载完（{ex.Message}），稍后会接着下载");
		} finally {
			_appDownloading = false;
		}
	}

	private async void RestartApp() {
		FormClosing -= OnClosing;
		if (_host.Running) await _host.Stop();
		Updater.Restart();
		Close();
	}

	// ── Closing ────────────────────────────────────────────────────

	private void OnClosing(object? sender, FormClosingEventArgs e) {
		if (!_host.Running) return;
		e.Cancel = true;
		if (_ready) {
			Post("confirmClose");
		} else if (MessageBox.Show(this, "服务器正在运行，关闭窗口会同时停止服务器。确定吗？", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) {
			_ = CloseWithServer();
		}
	}

	private async Task CloseWithServer() {
		FormClosing -= OnClosing;
		if (_host.Running) await _host.Stop();
		Close();
	}
}
