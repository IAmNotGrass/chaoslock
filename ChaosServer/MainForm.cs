using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace ChaosServer;

sealed class MainForm : Form {
	// Event ids and the names shown on the test buttons; ids match the plugin's.
	private static readonly (string Id, string Title)[] EventButtons = [
		("ability_shuffle", "技能大乱炖"),
		("legendary_item", "传说降临"),
		("werewolf", "狼人之夜（变身持续整个事件）"),
		("goo_ball", "魔液滚滚（滚球持续整个事件）"),
		("hotel", "欢迎入住（关进酒店）"),
		("hero_copy", "千人一面（复制英雄）"),
		("plants_zombies", "植物大战僵尸"),
		("giants_tiny", "巨人国与小人国"),
		("shrink", "缩小药水"),
		("enhanced_shop", "加强商店"),
		("corrupted_shop", "异化商店"),
		("rejuv_stones", "复活石雨"),
		("sinners_sacrifice", "迷失者狂欢（20 个满充能）"),
		("no_cooldown", "技能无限（0.1秒冷却）"),
		("rift_troopers", "裂隙大军"),
		("rapid_stamina", "耐力速回"),
		("stealth", "隐身对决"),
		("seraphim_wings", "炽天使降临"),
		("melee_fists", "铁拳时刻（近战装+沉默缴械+禁购）"),
		("all_flex_slots", "槽位全开（本局有效）"),
	];

	private const string RepoUrl = "https://github.com/IAmNotGrass/deadlock-chaos";

	private readonly ServerHost _host = new();
	/// <summary>A log line, and whether it shows even with the key-only filter (command output).</summary>
	private readonly record struct Entry(string Text, LogKind Kind, bool Forced);

	private readonly ConcurrentQueue<Entry> _pending = new();
	// Every line, filtered or not: the filter can be switched off later, and exports are complete.
	private readonly List<Entry> _all = new();
	private const int MaxEntries = 60_000;
	private readonly CheckBox _keyOnly = new() { Text = "只显示关键日志（插件、错误、崩溃、连接信息；导出时保存完整日志）", Checked = true, AutoSize = true };
	private DateTime _showAllUntil;
	private volatile string? _progress;

	private readonly Button _start = new() { Text = "▶ 启动服务器", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
	private readonly Button _stop = new() { Text = "■ 停止", AutoSize = true, Enabled = false, Padding = new Padding(8, 2, 8, 2) };
	private readonly Label _state = new() { Text = "未启动", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold) };
	private readonly TextBox _connect = new() { ReadOnly = true, Font = new Font("Consolas", 12f), Dock = DockStyle.Fill, Text = "启动服务器后显示" };
	private readonly Button _copy = new() { Text = "复制", AutoSize = true, Enabled = false };
	private readonly Label _connectHint = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
	private readonly RichTextBox _log = new() { ReadOnly = true, Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f), BackColor = Color.FromArgb(24, 24, 28), ForeColor = Color.Gainsboro, BorderStyle = BorderStyle.None, WordWrap = false, DetectUrls = false };
	private readonly TextBox _command = new() { Dock = DockStyle.Fill, PlaceholderText = "输入服务器命令后回车，例如 status、chaos_list、chaos_next shrink（chaos_ 命令会自动加上 dw_ 前缀）" };
	private readonly Button _send = new() { Text = "发送", AutoSize = true, Enabled = false };
	private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
	private readonly List<Control> _needsServer = new();

	public MainForm() {
		Text = "Deadlock 混沌服务器";
		Font = new Font("Microsoft YaHei UI", 9f);
		Size = new Size(1100, 760);
		MinimumSize = new Size(800, 560);
		StartPosition = FormStartPosition.CenterScreen;

		var tabs = new TabControl { Dock = DockStyle.Fill };
		tabs.TabPages.Add(LogTab());
		tabs.TabPages.Add(EventsTab());
		tabs.TabPages.Add(new EventSettingsPage(_host, EventButtons, Run));
		tabs.TabPages.Add(SettingsTab());
		tabs.TabPages.Add(FilesTab());

		var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
		root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
		root.Controls.Add(TopBar(), 0, 0);
		root.Controls.Add(ConnectBox(), 0, 1);
		root.Controls.Add(tabs, 0, 2);

		var strip = new StatusStrip();
		strip.Items.Add(_status);
		Controls.Add(root);
		Controls.Add(strip);

		Log.Line += (text, kind) => _pending.Enqueue(new Entry(text, kind, DateTime.UtcNow < _showAllUntil));
		_keyOnly.CheckedChanged += (_, _) => Rerender();
		Log.Progress += text => _progress = text;
		var flush = new System.Windows.Forms.Timer { Interval = 100 };
		flush.Tick += (_, _) => Flush();
		flush.Start();

		_host.ConnectReady += cmd => OnUi(() => ShowConnect(cmd));
		_host.Exited += code => OnUi(() => OnServerExited(code));
		_start.Click += async (_, _) => await StartServer();
		_stop.Click += async (_, _) => await StopServer();
		_copy.Click += (_, _) => CopyConnect();
		_send.Click += async (_, _) => await SendTyped();
		_command.KeyDown += async (_, e) => {
			if (e.KeyCode != Keys.Enter) return;
			e.SuppressKeyPress = true;
			await SendTyped();
		};
		FormClosing += OnClosing;

		Log.Info($"服务器文件放在独立目录（{ServerHost.AppDir}），不会修改 Deadlock 游戏目录。点击「启动服务器」开始。");
	}

	/// <summary>Runs on the UI thread; dropped once the window is gone (the server can exit while it closes).</summary>
	private void OnUi(Action action) {
		if (IsDisposed || !IsHandleCreated) return;
		try {
			BeginInvoke(action);
		} catch (InvalidOperationException) {
			// handle destroyed between the check and the call
		}
	}

	// ── Layout ─────────────────────────────────────────────────────

	private Control TopBar() {
		var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
		var pause = CommandButton("⏸ 暂停游戏", "chaos_pause");
		var resume = CommandButton("▶ 继续游戏", "chaos_unpause");
		var restart = new Button { Text = "⟲ 重新开始比赛", AutoSize = true, Enabled = false };
		restart.Click += async (_, _) => {
			if (MessageBox.Show(this, "重新加载地图并按标准流程开局：所有人在出生点热身（时长见插件配置 WarmupSeconds，默认 45 秒），之后滑索出发，自动分路。当前对局会结束。确定吗？",
					Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
				await Run("chaos_restart");
		};
		_needsServer.Add(restart);
		pause.Margin = new Padding(16, 3, 3, 3);
		bar.Controls.AddRange([_start, _stop, pause, resume, restart, new Label { Text = "状态:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(16, 8, 0, 0) }, _state]);
		_state.Margin = new Padding(4, 6, 0, 0);
		return bar;
	}

	private Control ConnectBox() {
		var box = new GroupBox { Text = "朋友加入：在 Deadlock 里按 F7 打开控制台（设置 → 选项 → 启用控制台），粘贴这条命令", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8) };
		var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		grid.Controls.Add(_connect, 0, 0);
		grid.Controls.Add(_copy, 1, 0);
		grid.Controls.Add(_connectHint, 0, 1);
		grid.SetColumnSpan(_connectHint, 2);
		box.Controls.Add(grid);
		return box;
	}

	private TabPage LogTab() {
		var page = new TabPage("日志与控制台");
		var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, Height = 34, Padding = new Padding(0, 4, 0, 0) };
		bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		bottom.Controls.Add(_command, 0, 0);
		bottom.Controls.Add(_send, 1, 0);
		_needsServer.Add(_send);
		var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 4) };
		top.Controls.Add(_keyOnly);
		page.Controls.Add(_log);
		page.Controls.Add(top);
		page.Controls.Add(bottom);
		return page;
	}

	private TabPage EventsTab() {
		var page = new TabPage("事件测试") { AutoScroll = true };
		var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(8) };

		col.Controls.Add(Hint("服务器运行后可用。按钮会把命令输入服务器控制台，结果显示在「日志与控制台」里。"));

		var trigger = Group("立即替换定时事件（chaos_next）", out var triggerFlow);
		foreach (var (id, title) in EventButtons)
			triggerFlow.Controls.Add(CommandButton($"{title}\n{id}", $"chaos_next {id}", width: 130, height: 48));
		col.Controls.Add(trigger);

		var bonus = Group("额外事件（Walker / 中路 Boss 被击倒时自动触发，持续 3 分钟，和定时事件同时存在）", out var bonusFlow);
		bonusFlow.Controls.Add(CommandButton("模拟 Boss 被击倒（随机）", "chaos_bonus"));
		var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Enabled = false };
		foreach (var (id, title) in EventButtons) pick.Items.Add($"{title}  {id}");
		pick.SelectedIndex = 0;
		_needsServer.Add(pick);
		var pickRun = new Button { Text = "作为额外事件触发", AutoSize = true, Enabled = false };
		pickRun.Click += async (_, _) => await Run($"chaos_bonus {EventButtons[pick.SelectedIndex].Id}");
		_needsServer.Add(pickRun);
		bonusFlow.Controls.Add(pick);
		bonusFlow.Controls.Add(pickRun);
		col.Controls.Add(bonus);

		var cycle = Group("事件循环", out var cycleFlow);
		cycleFlow.Controls.Add(CommandButton("开始循环", "chaos_start"));
		cycleFlow.Controls.Add(CommandButton("停止循环（撤销当前事件）", "chaos_stop"));
		cycleFlow.Controls.Add(CommandButton("随机下一个", "chaos_next"));
		cycleFlow.Controls.Add(CommandButton("列出事件", "chaos_list"));
		col.Controls.Add(cycle);

		var bots = Group("机器人（刷在第一个真人玩家旁边，要先进服选好英雄）", out var botFlow);
		botFlow.Controls.Add(CommandButton("+3 敌方", "chaos_bot 3 enemy"));
		botFlow.Controls.Add(CommandButton("+1 敌方", "chaos_bot 1 enemy"));
		botFlow.Controls.Add(CommandButton("+2 友方", "chaos_bot 2 ally"));
		botFlow.Controls.Add(CommandButton("踢出所有机器人", "bot_kick_all"));
		col.Controls.Add(bots);

		var probe = Group("购买探测（重复物品准备工作，步骤见测试清单 D 部分）", out var probeFlow);
		probeFlow.Controls.Add(CommandButton("开启记录", "chaos_debug on"));
		probeFlow.Controls.Add(CommandButton("关闭记录", "chaos_debug off"));
		probeFlow.Controls.Add(ActionButton("打开探测日志", () => OpenPath(_host.ProbeLogFile, "还没有探测日志（先开启记录并买点东西）")));
		col.Controls.Add(probe);

		var misc = Group("其他", out var miscFlow);
		miscFlow.Controls.Add(CommandButton("status", "status"));
		miscFlow.Controls.Add(CommandButton("重放开场动画", "citadel_test_cinematic_intro"));
		miscFlow.Controls.Add(CommandButton("开启作弊 sv_cheats 1", "sv_cheats 1"));
		miscFlow.Controls.Add(CommandButton("关闭作弊 sv_cheats 0", "sv_cheats 0"));
		col.Controls.Add(misc);

		page.Controls.Add(col);
		return page;
	}

	private TabPage SettingsTab() {
		var s = _host.Settings;
		var page = new TabPage("设置");
		var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Padding = new Padding(12) };
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));

		var name = new TextBox { Text = s.Name, Dock = DockStyle.Fill };
		var password = new TextBox { Text = s.Password, Dock = DockStyle.Fill, PlaceholderText = "留空表示不设密码" };
		var map = new ComboBox { Text = s.Map, Dock = DockStyle.Fill };
		map.Items.AddRange(["dl_midtown", "dl_streetbrawl", "dl_hideout"]);
		var players = new NumericUpDown { Minimum = 1, Maximum = 32, Value = Math.Clamp(s.MaxPlayers, 1, 32), Dock = DockStyle.Left, Width = 80 };
		var sdr = new RadioButton { Text = "Steam 中继（推荐，不用端口转发）", Checked = s.Sdr, AutoSize = true };
		var direct = new RadioButton { Text = "直连 IP（需要在路由器开放 UDP 端口）", Checked = !s.Sdr, AutoSize = true };
		var mode = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown };
		mode.Controls.AddRange([sdr, direct]);
		var port = new NumericUpDown { Minimum = 1025, Maximum = 65535, Value = Math.Clamp(s.Port, 1025, 65535), Dock = DockStyle.Left, Width = 100 };
		var deadlock = new TextBox { Text = s.DeadlockDir ?? "", Dock = DockStyle.Fill, PlaceholderText = "留空自动查找" };

		void Row(string label, Control c) {
			grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 12, 0) });
			grid.Controls.Add(c);
		}
		Row("服务器名称", name);
		Row("服务器密码", password);
		Row("地图", map);
		Row("最大玩家数", players);
		Row("连接方式", mode);
		Row("端口", port);
		Row("Deadlock 目录", deadlock);

		var save = new Button { Text = "保存", AutoSize = true };
		save.Click += (_, _) => {
			if (!Settings.CfgSafe(name.Text) || !Settings.CfgSafe(password.Text)) {
				MessageBox.Show(this, "服务器名称和密码不能包含英文双引号或换行。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
				return;
			}
			s.Name = name.Text.Trim();
			s.Password = password.Text;
			s.Map = string.IsNullOrWhiteSpace(map.Text) ? "dl_midtown" : map.Text.Trim();
			s.MaxPlayers = (int)players.Value;
			s.Sdr = sdr.Checked;
			s.Port = (int)port.Value;
			s.DeadlockDir = string.IsNullOrWhiteSpace(deadlock.Text) ? null : deadlock.Text.Trim();
			_host.SaveSettings();
			Log.Ok(_host.Running ? "设置已保存，重启服务器后生效" : "设置已保存");
		};
		grid.Controls.Add(new Label());
		grid.Controls.Add(save);

		page.Controls.Add(grid);
		return page;
	}

	private TabPage FilesTab() {
		var page = new TabPage("文件");
		var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false };
		col.Controls.Add(Hint("事件开关、权重和时间在「事件设置」页改最方便。直接改配置文件的话，保存后在命令框执行 dw_reloadconfig ChaosEventsPlugin 才会生效。"));
		col.Controls.Add(ActionButton("打开插件配置（事件开关、间隔、数值）", () => OpenPath(_host.PluginConfigFile, "先启动一次服务器才会生成配置")));
		col.Controls.Add(ActionButton("打开服务器目录", () => OpenPath(_host.Root ?? ServerHost.AppDir, null)));
		col.Controls.Add(ActionButton("打开购买探测日志", () => OpenPath(_host.ProbeLogFile, "还没有探测日志")));
		col.Controls.Add(ActionButton("打开 Deadlock 游戏目录", () => OpenPath(_host.ClientDir ?? _host.Settings.DeadlockDir, "先启动一次服务器")));
		col.Controls.Add(ActionButton("保存当前日志到文件…", SaveLog));
		col.Controls.Add(ActionButton("打开测试清单（GitHub）", () => OpenPath($"{RepoUrl}/blob/main/TESTING.md", null)));
		page.Controls.Add(col);
		return page;
	}

	private static Label Hint(string text) => new() { Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 3, 3, 8) };

	private static GroupBox Group(string title, out FlowLayoutPanel flow) {
		var box = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8), MinimumSize = new Size(700, 0) };
		flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(1000, 0) };
		box.Controls.Add(flow);
		return box;
	}

	private Button CommandButton(string text, string command, int width = 0, int height = 0) {
		var b = new Button { Text = text, Enabled = false };
		if (width > 0) b.Size = new Size(width, height);
		else b.AutoSize = true;
		b.Click += async (_, _) => await Run(command);
		_needsServer.Add(b);
		return b;
	}

	private static Button ActionButton(string text, Action action) {
		var b = new Button { Text = text, AutoSize = true };
		b.Click += (_, _) => action();
		return b;
	}

	// ── Server ─────────────────────────────────────────────────────

	private async Task StartServer() {
		_start.Enabled = false;
		SetState("准备中…", Color.DarkOrange);
		_connect.Text = "等待服务器加载…";
		_copy.Enabled = false;
		_connectHint.Text = "";
		try {
			await Task.Run(() => _host.Prepare(AskDeadlockDir));
			await Task.Run(_host.Launch); // may wait a few seconds for a dying server to free the port
			_stop.Enabled = true;
			foreach (var c in _needsServer) c.Enabled = true;
			SetState("加载地图中…", Color.DarkOrange);
		} catch (Exception ex) {
			Log.Error(ex.Message);
			SetState("启动失败", Color.Firebrick);
			_start.Enabled = true;
			_connect.Text = "启动服务器后显示";
		}
	}

	private string? AskDeadlockDir() => (string?)Invoke(() => {
		using var dlg = new FolderBrowserDialog { Description = "选择 Deadlock 安装目录（包含 game 文件夹的那一层）", UseDescriptionForTitle = true };
		return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
	});

	private async Task StopServer() {
		_stop.Enabled = false;
		SetState("停止中…", Color.DarkOrange);
		await _host.Stop();
	}

	private void OnServerExited(int code) {
		Log.Warn($"服务器已退出（退出码 {code}）。如果不是你手动停止的，请往上翻日志看报错。");
		SetState("未启动", SystemColors.ControlText);
		_start.Enabled = true;
		_stop.Enabled = false;
		_copy.Enabled = false;
		_connect.Text = "启动服务器后显示";
		_connectHint.Text = "";
		foreach (var c in _needsServer) c.Enabled = false;
	}

	private void ShowConnect(string cmd) {
		_connect.Text = cmd;
		_copy.Enabled = true;
		SetState("运行中", Color.ForestGreen);
		var lines = new List<string> { $"你自己在这台电脑上玩：connect 127.0.0.1:{_host.Settings.Port}" };
		if (_host.Settings.Sdr) {
			lines.Add("Steam 中继地址每次开服都会变，重启后要把新命令发给朋友。");
		} else {
			lines.Add($"直连模式：外网朋友要用你的公网 IP，并在路由器把 UDP {_host.Settings.Port} 转发到这台电脑。");
		}
		_connectHint.Text = string.Join("\n", lines);
		Log.Ok($"服务器已就绪！朋友加入命令：{cmd}");
	}

	private void CopyConnect() {
		Clipboard.SetText(_connect.Text);
		_status.Text = "已复制到剪贴板";
	}

	private async Task SendTyped() {
		var cmd = _command.Text.Trim();
		if (cmd.Length == 0 || !_host.Running) return;
		_command.Clear();
		await Run(cmd);
	}

	// The server echoes the command and prints its output; both show up in the log.
	private async Task Run(string command) {
		// Whatever the server prints in reply is shown even under the key-only filter.
		_showAllUntil = DateTime.UtcNow.AddSeconds(2.5);
		try {
			await _host.Command(command);
		} catch (Exception ex) {
			Log.Error($"命令失败：{ex.Message}");
		}
	}

	private async void OnClosing(object? sender, FormClosingEventArgs e) {
		if (!_host.Running) return;
		var answer = MessageBox.Show(this, "服务器正在运行，关闭窗口会同时停止服务器。确定吗？", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
		e.Cancel = true;
		if (answer != DialogResult.OK) return;
		FormClosing -= OnClosing;
		await _host.Stop();
		Close();
	}

	// ── Log ────────────────────────────────────────────────────────

	private void SetState(string text, Color color) {
		_state.Text = text;
		_state.ForeColor = color;
	}

	private static Color ColorOf(LogKind kind) => kind switch {
		LogKind.Step => Color.FromArgb(97, 175, 239),
		LogKind.Ok => Color.FromArgb(152, 195, 121),
		LogKind.Warn => Color.FromArgb(229, 192, 123),
		LogKind.Error => Color.FromArgb(224, 108, 117),
		LogKind.Server => Color.FromArgb(171, 178, 191),
		_ => Color.Gainsboro,
	};

	private static string Prefix(LogKind kind) => kind switch {
		LogKind.Step => "▶ ",
		LogKind.Ok => "✔ ",
		LogKind.Warn => "! ",
		LogKind.Error => "✘ ",
		_ => "",
	};

	/// <summary>Server lines worth seeing by default. Everything else is engine chatter.</summary>
	private static bool IsKey(Entry e) {
		if (e.Kind != LogKind.Server || e.Forced) return true;
		var t = e.Text;
		if (t.Contains("ERROR_FILEOPEN", StringComparison.Ordinal)) return false; // missing cosmetic assets, harmless
		return t.Contains("[Chaos", StringComparison.Ordinal)
			|| t.Contains("[PluginLoader]", StringComparison.Ordinal)
			|| t.Contains("[WRN]", StringComparison.Ordinal) || t.Contains("[ERR]", StringComparison.Ordinal) || t.Contains("[CRT]", StringComparison.Ordinal)
			|| t.Contains("Assert", StringComparison.Ordinal)
			|| t.Contains("Fatal", StringComparison.OrdinalIgnoreCase)
			|| t.Contains("Exception", StringComparison.Ordinal)
			|| t.Contains("0xC0000", StringComparison.Ordinal)
			|| t.StartsWith("   at ", StringComparison.Ordinal) // .NET stack trace after a crash
			|| t.Contains("ServerSteamID", StringComparison.Ordinal)
			|| t.Contains("Deadworks v", StringComparison.Ordinal)
			|| t.Contains("was not precached", StringComparison.Ordinal) // the usual cause of a crash
			|| t.StartsWith("Client #", StringComparison.Ordinal) || t.StartsWith("Disconnect", StringComparison.Ordinal) // players joining and leaving
			|| t.StartsWith("dw_", StringComparison.Ordinal); // our commands, echoed
	}

	private bool Shows(Entry e) => !_keyOnly.Checked || IsKey(e);

	private void Flush() {
		if (_progress is { } p) {
			_status.Text = p;
			_progress = null;
		}
		if (_pending.IsEmpty) return;

		var batch = new List<Entry>();
		while (batch.Count < 2000 && _pending.TryDequeue(out var item)) batch.Add(item);
		_all.AddRange(batch);
		if (_all.Count > MaxEntries) _all.RemoveRange(0, _all.Count - MaxEntries);
		Append(batch.Where(Shows));
	}

	private void Rerender() {
		_log.Clear();
		// The newest few thousand are plenty on screen; the export has the rest.
		Append(_all.Where(Shows).TakeLast(5000));
	}

	private void Append(IEnumerable<Entry> entries) {
		bool atBottom = _log.SelectionStart >= _log.TextLength - 1;
		_log.SuspendLayout();
		foreach (var item in entries) {
			// Highlight the plugin's own lines and errors among the server's.
			var color = item.Kind == LogKind.Server
				? item.Text.Contains("[Chaos") ? Color.FromArgb(198, 120, 221)
				: item.Text.Contains("rror", StringComparison.Ordinal) || item.Text.Contains("Exception") || item.Text.Contains("Fatal") || item.Text.Contains("Assert") ? ColorOf(LogKind.Error)
				: ColorOf(LogKind.Server)
				: ColorOf(item.Kind);
			_log.SelectionStart = _log.TextLength;
			_log.SelectionLength = 0;
			_log.SelectionColor = color;
			_log.AppendText(Prefix(item.Kind) + item.Text + "\n");
		}
		// Keep the box from growing forever over a long session.
		if (_log.TextLength > 2_000_000) {
			_log.Select(0, _log.TextLength / 2);
			_log.SelectedText = "";
		}
		_log.ResumeLayout();
		if (atBottom) {
			_log.SelectionStart = _log.TextLength;
			_log.ScrollToCaret();
		}
	}

	private void SaveLog() {
		using var dlg = new SaveFileDialog { FileName = $"chaos-server-{DateTime.Now:yyyyMMdd-HHmmss}.log", Filter = "日志 (*.log)|*.log|所有文件|*.*" };
		if (dlg.ShowDialog(this) == DialogResult.OK) {
			File.WriteAllLines(dlg.FileName, _all.Select(e => Prefix(e.Kind) + e.Text), Encoding.UTF8);
			Log.Ok($"日志已保存：{dlg.FileName}");
		}
	}

	private void OpenPath(string? path, string? missing) {
		if (path == null || (!path.StartsWith("http") && !File.Exists(path) && !Directory.Exists(path))) {
			MessageBox.Show(this, missing ?? $"找不到 {path}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
	}
}
