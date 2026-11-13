using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace ChaosServer;

sealed class MainForm : Form {
	// Event ids and the names shown on the test buttons; ids match the plugin's.
	private static readonly (string Id, string Title)[] EventButtons = [
		("ability_shuffle", "技能大乱炖"),
		("legendary_item", "传说降临"),
		("werewolf", "狼人之夜"),
		("goo_ball", "魔液滚滚"),
		("hotel", "欢迎入住"),
		("hero_copy", "千人一面"),
		("lash_kit", "鞭笞时刻"),
		("plants_zombies", "植物大战僵尸"),
		("giants_tiny", "巨人国与小人国"),
		("shrink", "缩小药水"),
		("enhanced_shop", "加强商店"),
		("corrupted_shop", "异化商店"),
		("rejuv_stones", "复活石雨"),
		("sinners_sacrifice", "迷失者狂欢"),
		("no_cooldown", "技能无限"),
		("rift_troopers", "裂隙大军"),
		("rapid_stamina", "耐力速回"),
		("stealth", "隐身对决"),
		("seraphim_wings", "炽天使降临"),
		("melee_fists", "铁拳时刻"),
		("all_flex_slots", "槽位全开"),
	];

	private const string RepoUrl = "https://github.com/IAmNotGrass/deadlock-chaos";

	private readonly ServerHost _host = new();
	/// <summary>A log line, and whether it shows even with the key-only filter (command output).</summary>
	private readonly record struct Entry(string Text, LogKind Kind, bool Forced);

	private readonly ConcurrentQueue<Entry> _pending = new();
	// Every line, filtered or not: the filter can be switched off later, and exports are complete.
	private readonly List<Entry> _all = new();
	private const int MaxEntries = 60_000;
	private readonly CheckBox _keyOnly = new() { Text = "只显示关键日志", Checked = true, AutoSize = true, Anchor = AnchorStyles.Right };
	private DateTime _showAllUntil;
	private volatile string? _progress;

	private readonly Button _start = Theme.Button("启动服务器", Theme.ButtonKind.Primary);
	private readonly Button _stop = Theme.Button("停止", Theme.ButtonKind.Danger);
	private readonly Button _restartApp = Theme.Button("重启以更新程序", Theme.ButtonKind.Primary);
	private string? _lastUpdateError;
	private readonly StatusBadge _state = new() { Text = "未启动", Anchor = AnchorStyles.Left };
	private readonly TextBox _connect = new() { ReadOnly = true, Font = Theme.MonoLarge, Dock = DockStyle.Fill, Text = "启动服务器后显示", BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text, Margin = new Padding(0, 6, 12, 0) };
	private readonly Button _copy = Theme.Button("复制命令", Theme.ButtonKind.Primary);
	private readonly Label _connectHint = Theme.Hint("", 900);
	private readonly RichTextBox _log = new() { ReadOnly = true, Dock = DockStyle.Fill, Font = Theme.Mono, BackColor = Theme.LogBack, ForeColor = Color.Gainsboro, BorderStyle = BorderStyle.None, WordWrap = false, DetectUrls = false };
	private readonly TextBox _command = new() { Dock = DockStyle.Fill, PlaceholderText = "输入服务器命令后回车，例如 status、chaos_list、chaos_next shrink" };
	private readonly Button _send = Theme.Button("发送");
	private readonly Label _status = Theme.Label("", Theme.Small, Theme.Faint);
	private readonly List<Control> _needsServer = new();

	private readonly Panel _pages = new() { Dock = DockStyle.Fill, BackColor = Theme.Window };
	// Update notices: a coloured strip under the header; click to dismiss.
	private readonly Label _banner = new() { AutoSize = false, Dock = DockStyle.Fill, Height = 34, Visible = false, Font = Theme.Bold, ForeColor = Color.White, BackColor = Theme.Green, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(14, 0, 0, 0), Margin = new Padding(0, 0, 0, 12), Cursor = Cursors.Hand };
	private System.Windows.Forms.Timer? _bannerTimer;
	private readonly Label _versions = Theme.Label("", Theme.Small, Theme.Faint);
	private readonly List<(NavButton Nav, Control Page)> _nav = new();

	public MainForm() {
		Text = "Deadlock 混沌服务器";
		Font = Theme.Body;
		BackColor = Theme.Window;
		ForeColor = Theme.Text;
		Size = new Size(1180, 800);
		MinimumSize = new Size(900, 600);
		StartPosition = FormStartPosition.CenterScreen;
		_stop.Enabled = false;
		_copy.Enabled = false;
		_send.Enabled = false;
		_send.Margin = new Padding(8, 0, 0, 0);
		Theme.Input(_command);
		Theme.Input(_keyOnly);
		Theme.DarkScrollbars(_log);

		var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(20, 16, 20, 8), BackColor = Theme.Window };
		// One column as wide as the window; left without a style it grows to fit its widest content.
		main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
		main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		main.Controls.Add(Header(), 0, 0);
		_banner.Click += (_, _) => _banner.Visible = false;
		main.Controls.Add(_banner, 0, 1);
		main.Controls.Add(ConnectCard(), 0, 2);
		main.Controls.Add(_pages, 0, 3);
		_status.Margin = new Padding(2, 6, 0, 0);
		main.Controls.Add(_status, 0, 4);

		Controls.Add(main);
		Controls.Add(Sidebar(
			(NavIcon.Console, Color.FromArgb(59, 130, 246), "控制台", ConsolePage()),
			(NavIcon.Events, Color.FromArgb(245, 158, 11), "事件测试", EventsPage()),
			(NavIcon.Sliders, Color.FromArgb(168, 85, 247), "事件设置", new EventSettingsPage(_host, EventButtons, Run)),
			(NavIcon.Gear, Color.FromArgb(16, 185, 129), "服务器设置", SettingsPage()),
			(NavIcon.Folder, Color.FromArgb(6, 182, 212), "文件", FilesPage())));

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

		Updater.CleanUpOldExe();
		var updates = new System.Windows.Forms.Timer { Interval = 60_000 };
		updates.Tick += async (_, _) => await CheckUpdates(quiet: true);
		updates.Start();
		Shown += async (_, _) => await CheckUpdates(quiet: true);
	}

	// ── Updates ────────────────────────────────────────────────────

	private bool _checking;

	/// <summary>
	/// Asks the update server for a newer plugin or exe. A new plugin goes into the running
	/// server at once (Deadworks reloads it); a new exe waits for a restart of this program.
	/// </summary>
	private async Task CheckUpdates(bool quiet) {
		var url = _host.Settings.UpdateUrl;
		if (string.IsNullOrWhiteSpace(url) || _checking) {
			if (!quiet && string.IsNullOrWhiteSpace(url)) _status.Text = "没有填写更新地址（「服务器设置」页）";
			return;
		}
		_checking = true;
		try {
			var m = await Updater.FetchManifest(url);
			bool newPlugin = await Updater.UpdatePluginCache(url, m);
			if (_host.PluginDir is { } dir && _host.Running && Updater.DeployCachedPlugin(dir)) {
				Log.Ok($"插件已更新到 v{m.Version}，服务器正在热加载（正在进行的事件会先结束）");
				ShowBanner($"插件已更新到 v{m.Version}，服务器已自动热加载", Theme.Green, 30);
			} else if (newPlugin) {
				Log.Ok($"已下载插件 v{m.Version}，下次启动服务器时使用");
				ShowBanner($"已下载插件 v{m.Version}，下次启动服务器时生效", Theme.Green, 30);
			}
			if (newPlugin) UpdateVersions();
			// The exe is big: fetched on its own track so plugin updates never wait for it.
			if (!_appDownloading && !_restartApp.Visible) _ = DownloadApp(url, m);
			_lastUpdateError = null;
			if (!quiet) _status.Text = $"已检查更新：服务器上是 v{m.Version}，本程序 v{Updater.Current.ToString(3)}";
		} catch (Exception ex) {
			// Said once, not every minute.
			if (!quiet || _lastUpdateError != ex.Message) Log.Warn($"检查更新失败：{ex.Message}");
			_lastUpdateError = ex.Message;
		} finally {
			_checking = false;
		}
	}

	private bool _appDownloading;

	private async Task DownloadApp(string url, Updater.Manifest m) {
		_appDownloading = true;
		try {
			if (await Updater.UpdateApp(url, m) && !_restartApp.Visible) {
				_restartApp.Text = $"重启以更新到 v{m.Version}";
				_restartApp.Visible = true;
				Log.Ok($"开服程序 v{m.Version} 已下载，点右上角「重启以更新」生效");
				ShowBanner($"开服程序 v{m.Version} 已下载，点右上角「重启以更新」生效", Theme.Accent, 0);
			}
		} catch (Exception ex) {
			// The partial file stays; the next check (a minute later) carries on from it.
			Log.Warn($"开服程序更新暂未下载完（{ex.Message}），稍后会接着下载");
		} finally {
			_appDownloading = false;
		}
	}

	private async void RestartApp() {
		if (_host.Running && MessageBox.Show(this, "重启程序会同时停止服务器。确定吗？", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
			return;
		FormClosing -= OnClosing;
		if (_host.Running) await _host.Stop();
		Updater.Restart();
		Close();
	}

	protected override void OnHandleCreated(EventArgs e) {
		base.OnHandleCreated(e);
		Theme.DarkTitleBar(this);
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

	private static string Version =>
		typeof(MainForm).Assembly.GetName().Version is { } v ? $"v{v.Major}.{v.Minor}.{v.Build}" : "";

	private Control Sidebar(params (NavIcon Icon, Color Color, string Title, Control Page)[] pages) {
		var side = new Panel { Dock = DockStyle.Left, Width = 200, BackColor = Theme.Sidebar };
		var brand = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Theme.Sidebar };
		var title = Theme.Label("混沌服务器", Theme.Title);
		title.Location = new Point(20, 22);
		var subtitle = Theme.Label("Deadlock Chaos", Theme.Small, Theme.Muted);
		subtitle.Location = new Point(22, 54);
		brand.Controls.AddRange([title, subtitle]);

		var nav = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Sidebar, Padding = new Padding(0, 6, 0, 0) };
		foreach (var (icon, color, text, page) in pages) {
			var button = new NavButton(icon, color, text) { Width = 200, Margin = Padding.Empty };
			page.Dock = DockStyle.Fill;
			page.Visible = false;
			_pages.Controls.Add(page);
			_nav.Add((button, page));
			button.Click += (_, _) => SelectPage(button);
			nav.Controls.Add(button);
		}

		var foot = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Sidebar };
		var version = _versions;
		version.Location = new Point(22, 8);
		UpdateVersions();
		var link = new LinkLabel { Text = "GitHub · 测试清单", AutoSize = true, Font = Theme.Small, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline, Location = new Point(22, 28), BackColor = Theme.Sidebar };
		link.LinkClicked += (_, _) => OpenPath($"{RepoUrl}/blob/main/TESTING.md", null);
		foot.Controls.AddRange([version, link]);

		side.Controls.Add(nav);
		side.Controls.Add(foot);
		side.Controls.Add(brand);
		SelectPage(_nav[0].Nav);
		return side;
	}

	/// <summary>Opens on one page for a while (see Program: --page).</summary>
	public async Task ShowPageFor(int page, TimeSpan time, string folder) {
		Directory.CreateDirectory(folder);
		int i = Math.Clamp(page, 1, _nav.Count) - 1;
		SelectPage(_nav[i].Nav);
		Activate();
		await Task.Delay(800); // laid out and painted
		File.WriteAllText(Path.Combine(folder, $"{i + 1}.ready"), _nav[i].Nav.Text);
		await Task.Delay(time);
	}

	private void UpdateVersions() => _versions.Text = $"程序 {Version} · 插件 v{Updater.PluginVersion}";

	/// <summary>A notice under the header; <paramref name="seconds"/> 0 keeps it until clicked.</summary>
	private void ShowBanner(string text, Color color, int seconds) {
		_banner.Text = text + "（点击关闭）";
		_banner.BackColor = color;
		_banner.Visible = true;
		_bannerTimer?.Dispose();
		_bannerTimer = null;
		if (seconds <= 0) return;
		_bannerTimer = new System.Windows.Forms.Timer { Interval = seconds * 1000 };
		_bannerTimer.Tick += (_, _) => { _banner.Visible = false; _bannerTimer?.Dispose(); _bannerTimer = null; };
		_bannerTimer.Start();
	}

	private void SelectPage(NavButton selected) {
		foreach (var (nav, page) in _nav) {
			nav.Selected = nav == selected;
			page.Visible = nav == selected;
		}
	}

	private Control Header() {
		var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, BackColor = Theme.Window, Margin = new Padding(0, 0, 0, 12) };
		header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		header.Controls.Add(_state, 0, 0);

		var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Window, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
		var pause = CommandButton("暂停", "chaos_pause");
		var resume = CommandButton("继续", "chaos_unpause");
		var restart = Theme.Button("重新开始比赛");
		restart.Enabled = false;
		restart.Click += async (_, _) => {
			if (MessageBox.Show(this, "重新加载地图并按标准流程开局：所有人在出生点热身（时长见「事件设置」），之后滑索出发，自动分路。当前对局会结束。确定吗？",
					Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
				await Run("chaos_restart");
		};
		_needsServer.Add(restart);
		var tips = new ToolTip();
		tips.SetToolTip(pause, "暂停游戏（事件倒计时也会暂停）");
		tips.SetToolTip(resume, "继续游戏");
		tips.SetToolTip(restart, "重新加载地图，热身后滑索出发");
		pause.Margin = new Padding(16, 0, 8, 0);
		foreach (var b in new[] { _start, _stop, resume, restart }) b.Margin = new Padding(0, 0, 8, 0);
		_restartApp.Visible = false;
		_restartApp.Margin = new Padding(0, 0, 16, 0);
		_restartApp.Click += (_, _) => RestartApp();
		buttons.Controls.AddRange([_restartApp, _start, _stop, pause, resume, restart]);
		header.Controls.Add(buttons, 1, 0);
		return header;
	}

	private Control ConnectCard() {
		var card = new Card { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
		var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Location = new Point(card.Padding.Left, card.Padding.Top) };
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		var title = Theme.Label("朋友加入", Theme.Bold);
		var hint = Theme.Label("在 Deadlock 里按 F7 打开控制台（设置 → 选项 → 启用控制台），粘贴下面这条命令", Theme.Small, Theme.Muted);
		hint.Margin = new Padding(0, 2, 0, 0);
		var titles = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 6), WrapContents = false };
		title.Margin = new Padding(0, 0, 10, 0);
		titles.Controls.AddRange([title, hint]);
		grid.Controls.Add(titles, 0, 0);
		grid.SetColumnSpan(titles, 2);
		_connect.Dock = DockStyle.None;
		_connect.Anchor = AnchorStyles.Left | AnchorStyles.Right;
		_connect.Margin = new Padding(0, 0, 12, 0);
		_connect.Font = Theme.Body;
		_connect.ForeColor = Theme.Muted;
		grid.Controls.Add(_connect, 0, 1);
		_copy.Margin = Padding.Empty;
		_copy.Anchor = AnchorStyles.Right;
		grid.Controls.Add(_copy, 1, 1);
		_connectHint.Margin = new Padding(0, 6, 0, 0);
		// Only takes a line when there is something to say.
		_connectHint.Visible = false;
		_connectHint.TextChanged += (_, _) => _connectHint.Visible = _connectHint.Text.Length > 0;
		grid.Controls.Add(_connectHint, 0, 2);
		grid.SetColumnSpan(_connectHint, 2);
		card.Controls.Add(grid);
		// The grid isn't docked (an auto-sizing card would collapse around it), so stretch it by hand.
		card.Resize += (_, _) => grid.Width = card.ClientSize.Width - card.Padding.Horizontal;
		return card;
	}

	/// <summary>A page that scrolls: cards stacked top to bottom, as wide as the page.</summary>
	private static FlowLayoutPanel Stack() {
		var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Window, Padding = new Padding(0, 0, 6, 0) };
		Theme.DarkScrollbars(col);
		col.Resize += (_, _) => {
			int width = col.ClientSize.Width - col.Padding.Horizontal - 2;
			col.SuspendLayout();
			foreach (Control c in col.Controls)
				if (c is Card) Card.FitWidth(c, width);
				else if (c is Label l) l.MaximumSize = new Size(width, 0);
			col.ResumeLayout();
		};
		return col;
	}

	private Control ConsolePage() {
		var card = new Card { Padding = new Padding(1) };
		var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
		grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

		var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface, Padding = new Padding(14, 10, 14, 8) };
		top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		var title = Theme.Label("服务器日志", Theme.Bold);
		title.Anchor = AnchorStyles.Left;
		top.Controls.Add(title, 0, 0);
		top.Controls.Add(_keyOnly, 1, 0);
		new ToolTip().SetToolTip(_keyOnly, "只显示插件、错误、崩溃和连接信息。导出的日志始终是完整的");

		var logHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.LogBack, Padding = new Padding(12, 8, 4, 8), Margin = Padding.Empty };
		logHost.Controls.Add(_log);

		var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface, Padding = new Padding(12, 10, 12, 10) };
		bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		_command.Margin = new Padding(0, 3, 0, 0);
		bottom.Controls.Add(_command, 0, 0);
		bottom.Controls.Add(_send, 1, 0);
		_needsServer.Add(_send);

		grid.Controls.Add(top, 0, 0);
		grid.Controls.Add(logHost, 0, 1);
		grid.Controls.Add(bottom, 0, 2);
		card.Controls.Add(grid);
		return card;
	}

	private Control EventsPage() {
		var col = Stack();
		col.Controls.Add(Theme.Hint("服务器运行后可用。按钮会把命令送进服务器控制台，结果显示在「控制台」页。"));

		var trigger = Card.Section("立即触发事件", "替换当前的定时事件（chaos_next），倒计时从头开始", out var tiles);
		foreach (var (id, title) in EventButtons) {
			var tile = new EventTile(title, id) { Enabled = false };
			tile.Click += async (_, _) => { if (tile.Enabled) await Run($"chaos_next {id}"); };
			_needsServer.Add(tile);
			tiles.Controls.Add(tile);
		}
		col.Controls.Add(trigger);

		var bonus = Card.Section("额外事件", "Walker 或中路 Boss 被击倒时自动触发，持续 3 分钟，和定时事件同时存在", out var bonusFlow);
		bonusFlow.Controls.Add(CommandButton("模拟 Boss 被击倒（随机）", "chaos_bonus"));
		var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, Enabled = false, Margin = new Padding(16, 3, 8, 8) };
		Theme.Input(pick);
		foreach (var (id, title) in EventButtons) pick.Items.Add(title);
		pick.SelectedIndex = 0;
		_needsServer.Add(pick);
		var pickRun = Theme.Button("作为额外事件触发");
		pickRun.Enabled = false;
		pickRun.Click += async (_, _) => await Run($"chaos_bonus {EventButtons[pick.SelectedIndex].Id}");
		_needsServer.Add(pickRun);
		bonusFlow.Controls.AddRange([pick, pickRun]);
		col.Controls.Add(bonus);

		var cycle = Card.Section("事件循环", null, out var cycleFlow);
		cycleFlow.Controls.Add(CommandButton("开始循环", "chaos_start"));
		cycleFlow.Controls.Add(CommandButton("停止循环（撤销当前事件）", "chaos_stop"));
		cycleFlow.Controls.Add(CommandButton("随机下一个", "chaos_next"));
		cycleFlow.Controls.Add(CommandButton("列出事件", "chaos_list"));
		col.Controls.Add(cycle);

		var bots = Card.Section("机器人", "刷在第一个真人玩家旁边，要先进服选好英雄", out var botFlow);
		botFlow.Controls.Add(CommandButton("+3 敌方", "chaos_bot 3 enemy"));
		botFlow.Controls.Add(CommandButton("+1 敌方", "chaos_bot 1 enemy"));
		botFlow.Controls.Add(CommandButton("+2 友方", "chaos_bot 2 ally"));
		botFlow.Controls.Add(CommandButton("踢出所有机器人", "bot_kick_all"));
		col.Controls.Add(bots);

		var tools = Card.Section("工具", null, out var toolFlow);
		toolFlow.Controls.Add(CommandButton("服务器状态（status）", "status"));
		toolFlow.Controls.Add(CommandButton("重放开场动画", "citadel_test_cinematic_intro"));
		toolFlow.Controls.Add(CommandButton("开启作弊", "sv_cheats 1"));
		toolFlow.Controls.Add(CommandButton("关闭作弊", "sv_cheats 0"));
		col.Controls.Add(tools);

		var probe = Card.Section("购买探测", "记录商店相关的指令和魂魄变化，步骤见测试清单 D 部分", out var probeFlow);
		probeFlow.Controls.Add(CommandButton("开启记录", "chaos_debug on"));
		probeFlow.Controls.Add(CommandButton("关闭记录", "chaos_debug off"));
		probeFlow.Controls.Add(ActionButton("打开探测日志", () => OpenPath(_host.ProbeLogFile, "还没有探测日志（先开启记录并买点东西）")));
		col.Controls.Add(probe);
		return col;
	}

	private Control SettingsPage() {
		var s = _host.Settings;
		var col = Stack();
		var card = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
		var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface, Location = new Point(card.Padding.Left, card.Padding.Top) };
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));

		var name = new TextBox { Text = s.Name, Dock = DockStyle.Fill };
		var password = new TextBox { Text = s.Password, Dock = DockStyle.Fill, PlaceholderText = "留空表示不设密码" };
		var map = new ComboBox { Text = s.Map, Dock = DockStyle.Fill };
		map.Items.AddRange(["dl_midtown", "dl_streetbrawl", "dl_hideout"]);
		var players = new NumericUpDown { Minimum = 1, Maximum = 32, Value = Math.Clamp(s.MaxPlayers, 1, 32), Width = 90 };
		var sdr = new RadioButton { Text = "Steam 中继（推荐，不用端口转发）", Checked = s.Sdr, AutoSize = true };
		var direct = new RadioButton { Text = "直连 IP（需要在路由器开放 UDP 端口）", Checked = !s.Sdr, AutoSize = true };
		var mode = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, BackColor = Theme.Surface, Margin = new Padding(0, 4, 0, 4) };
		mode.Controls.AddRange([sdr, direct]);
		var port = new NumericUpDown { Minimum = 1025, Maximum = 65535, Value = Math.Clamp(s.Port, 1025, 65535), Width = 110 };
		var deadlock = new TextBox { Text = s.DeadlockDir ?? "", Dock = DockStyle.Fill, PlaceholderText = "留空自动查找" };
		var update = new TextBox { Text = s.UpdateUrl, Dock = DockStyle.Fill, PlaceholderText = "留空则不自动更新" };
		foreach (var c in new Control[] { name, password, map, players, sdr, direct, port, deadlock, update }) Theme.Input(c);

		void Row(string label, Control c) {
			var l = Theme.Label(label, Theme.Body, Theme.Muted);
			l.Anchor = AnchorStyles.Left;
			l.Margin = new Padding(0, 8, 12, 8);
			c.Margin = new Padding(0, 5, 0, 5);
			grid.Controls.Add(l);
			grid.Controls.Add(c);
		}
		Row("服务器名称", name);
		Row("服务器密码", password);
		Row("地图", map);
		Row("最大玩家数", players);
		Row("连接方式", mode);
		Row("端口", port);
		Row("Deadlock 目录", deadlock);
		Row("更新地址", update);

		var save = Theme.Button("保存设置", Theme.ButtonKind.Primary);
		save.Margin = new Padding(0, 14, 0, 0);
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
			s.UpdateUrl = update.Text.Trim();
			_host.SaveSettings();
			Log.Ok(_host.Running ? "设置已保存，重启服务器后生效" : "设置已保存");
			_status.Text = _host.Running ? "设置已保存，重启服务器后生效" : "设置已保存";
		};
		var check = Theme.Button("立即检查更新");
		check.Margin = new Padding(8, 14, 0, 0);
		check.Click += async (_, _) => await CheckUpdates(quiet: false);
		var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
		actions.Controls.AddRange([save, check]);
		grid.Controls.Add(new Label { AutoSize = true });
		grid.Controls.Add(actions);
		var hint = Theme.Hint("更新地址：一个放着 latest.json、插件和开服程序的网址目录。填了之后，每分钟检查一次：新插件直接装进正在运行的服务器（自动热加载），新开服程序下载好后右上角会出现「重启以更新」。", 520);
		grid.Controls.Add(new Label { AutoSize = true });
		grid.Controls.Add(hint);

		card.Controls.Add(grid);
		col.Controls.Add(card);
		return col;
	}

	private Control FilesPage() {
		var col = Stack();
		col.Controls.Add(Theme.Hint("事件开关、权重和时间在「事件设置」页改最方便。直接改配置文件的话，保存后在控制台执行 dw_reloadconfig ChaosEventsPlugin 才会生效。"));
		var card = Card.Section("文件和目录", null, out var flow);
		flow.FlowDirection = FlowDirection.TopDown;
		void Item(string text, Action action) {
			var b = ActionButton(text, action);
			b.AutoSize = false;
			b.Size = new Size(380, 36);
			b.TextAlign = ContentAlignment.MiddleLeft;
			flow.Controls.Add(b);
		}
		Item("插件配置（事件开关、间隔、数值）", () => OpenPath(_host.PluginConfigFile, "先启动一次服务器才会生成配置"));
		Item("服务器目录", () => OpenPath(_host.Root ?? ServerHost.AppDir, null));
		Item("购买探测日志", () => OpenPath(_host.ProbeLogFile, "还没有探测日志"));
		Item("Deadlock 游戏目录", () => OpenPath(_host.ClientDir ?? _host.Settings.DeadlockDir, "先启动一次服务器"));
		Item("保存当前日志到文件…", SaveLog);
		Item("测试清单（GitHub）", () => OpenPath($"{RepoUrl}/blob/main/TESTING.md", null));
		col.Controls.Add(card);
		return col;
	}

	private Button CommandButton(string text, string command) {
		var b = Theme.Button(text);
		b.Enabled = false;
		b.Click += async (_, _) => await Run(command);
		_needsServer.Add(b);
		return b;
	}

	private static Button ActionButton(string text, Action action) {
		var b = Theme.Button(text);
		b.Click += (_, _) => action();
		return b;
	}

	// ── Server ─────────────────────────────────────────────────────

	private async Task StartServer() {
		_start.Enabled = false;
		SetState("准备中…", Theme.Orange);
		_connect.Font = Theme.Body;
		_connect.ForeColor = Theme.Muted;
		_connect.Text = "等待服务器加载…";
		_copy.Enabled = false;
		_connectHint.Text = "";
		try {
			await CheckUpdates(quiet: true);
			await Task.Run(() => _host.Prepare(AskDeadlockDir));
			await Task.Run(_host.Launch); // may wait a few seconds for a dying server to free the port
			_stop.Enabled = true;
			foreach (var c in _needsServer) c.Enabled = true;
			SetState("加载地图中…", Theme.Orange);
		} catch (Exception ex) {
			Log.Error(ex.Message);
			SetState("启动失败", Theme.Red);
			_start.Enabled = true;
			ResetConnect();
		}
	}

	private string? AskDeadlockDir() => (string?)Invoke(() => {
		using var dlg = new FolderBrowserDialog { Description = "选择 Deadlock 安装目录（包含 game 文件夹的那一层）", UseDescriptionForTitle = true };
		return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
	});

	private async Task StopServer() {
		_stop.Enabled = false;
		SetState("停止中…", Theme.Orange);
		await _host.Stop();
	}

	private void OnServerExited(int code) {
		Log.Warn($"服务器已退出（退出码 {code}）。如果不是你手动停止的，请往上翻日志看报错。");
		SetState("未启动", Theme.Faint);
		_start.Enabled = true;
		_stop.Enabled = false;
		_copy.Enabled = false;
		ResetConnect();
		foreach (var c in _needsServer) c.Enabled = false;
	}

	private void ShowConnect(string cmd) {
		_connect.Font = Theme.MonoLarge;
		_connect.ForeColor = Theme.Text;
		_connect.Text = cmd;
		_copy.Enabled = true;
		SetState("运行中", Theme.Green);
		var lines = new List<string> { $"你自己在这台电脑上玩：connect 127.0.0.1:{_host.Settings.Port}" };
		if (_host.Settings.Sdr) {
			lines.Add("Steam 中继地址每次开服都会变，重启后要把新命令发给朋友。");
		} else {
			lines.Add($"直连模式：外网朋友要用你的公网 IP，并在路由器把 UDP {_host.Settings.Port} 转发到这台电脑。");
		}
		_connectHint.Text = string.Join("\n", lines);
		Log.Ok($"服务器已就绪！朋友加入命令：{cmd}");
	}

	private void ResetConnect() {
		_connect.Font = Theme.Body;
		_connect.ForeColor = Theme.Muted;
		_connect.Text = "启动服务器后显示";
		_connectHint.Text = "";
	}

	private void CopyConnect() {
		Clipboard.SetText(_connect.Text);
		_status.Text = "已复制到剪贴板";
		_copy.Text = "已复制 ✓";
		var reset = new System.Windows.Forms.Timer { Interval = 1500 };
		reset.Tick += (_, _) => { _copy.Text = "复制命令"; reset.Dispose(); };
		reset.Start();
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
		_state.Dot = color;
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
		// Steam networking's STUN probes (port 3478) failing with "network unreachable": repeats
		// all the time where that route is blocked; players still connect through the relay.
		if (t.Contains("WSASendTo", StringComparison.OrdinalIgnoreCase)) return false;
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
