using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ChaosServer;

/// <summary>
/// The "事件设置" page: switch events on and off, set their weights and the main timings, written
/// to the plugin's config file. Saving while the server runs makes the plugin reload it at once.
/// </summary>
sealed class EventSettingsPage : Panel {
	private readonly ServerHost _host;
	private readonly (string Id, string Title)[] _events;
	private readonly Func<string, Task> _run;

	private readonly List<(string Id, CheckBox On, NumericUpDown Weight, ShareBar Bar, Label Chance)> _rows = new();
	private readonly NumericUpDown _interval = Number(10, 1800), _first = Number(1, 1800), _bonus = Number(10, 1800), _warmup = Number(0, 600);
	private readonly NumericUpDown _boost = new() { Minimum = 1, Maximum = 10, DecimalPlaces = 1, Increment = 0.5m, Width = 90 };
	private readonly Label _status = Theme.Label("", Theme.Small, Theme.Muted);
	private string? _file;

	private static readonly JsonSerializerOptions Write = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
	private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	public EventSettingsPage(ServerHost host, (string Id, string Title)[] events, Func<string, Task> run) {
		_host = host;
		_events = events;
		_run = run;
		BackColor = Theme.Window;
		Theme.Input(_boost);

		var scroll = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Window, Padding = new Padding(0, 0, 6, 0) };
		Theme.DarkScrollbars(scroll);

		// Timings
		var timing = Card.Section("时间", null, out var timingFlow);
		var fields = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, BackColor = Theme.Surface, Margin = Padding.Empty };
		void Field(string label, NumericUpDown n) {
			Theme.Input(n);
			var l = Theme.Label(label, Theme.Body, Theme.Muted);
			l.Anchor = AnchorStyles.Left;
			l.Margin = new Padding(0, 6, 10, 6);
			n.Margin = new Padding(0, 3, 32, 3);
			fields.Controls.Add(l);
			fields.Controls.Add(n);
		}
		Field("定时事件间隔（秒）", _interval);
		Field("开局后第一个事件（秒）", _first);
		Field("额外事件时长（秒）", _bonus);
		Field("热身时长（秒）", _warmup);
		Field("未出现事件加成（倍）", _boost);
		timingFlow.Controls.Add(fields);
		scroll.Controls.Add(timing);

		// Event pool
		var pool = Card.Section("事件池", "权重越高越容易被抽到，不勾选或权重为 0 就不会出现。右侧是按当前权重算的基础概率；实际抽取时，本局还没出现过的事件权重会再乘以「未出现事件加成」，出现过的会逐次降低，所以一局下来大部分事件都能轮到。", out var poolFlow);
		var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, BackColor = Theme.Surface, Margin = Padding.Empty };
		grid.Controls.Add(Header("事件"));
		grid.Controls.Add(Header("权重"));
		grid.Controls.Add(Header("基础概率"));
		grid.Controls.Add(Header(""));
		foreach (var (id, title) in _events) {
			var on = new CheckBox { Text = title, AutoSize = true, Margin = new Padding(0, 7, 24, 3) };
			Theme.Input(on);
			new ToolTip().SetToolTip(on, id);
			var weight = new NumericUpDown { Minimum = 0, Maximum = 100, Width = 70, Margin = new Padding(0, 4, 20, 4) };
			Theme.Input(weight);
			var bar = new ShareBar { Margin = new Padding(0, 13, 12, 0) };
			var chance = Theme.Label("", Theme.Small, Theme.Muted);
			chance.Margin = new Padding(0, 8, 0, 0);
			on.CheckedChanged += (_, _) => UpdateChances();
			weight.ValueChanged += (_, _) => UpdateChances();
			grid.Controls.AddRange([on, weight, bar, chance]);
			_rows.Add((id, on, weight, bar, chance));
		}
		poolFlow.Controls.Add(grid);
		scroll.Controls.Add(pool);
		scroll.Resize += (_, _) => {
			int width = scroll.ClientSize.Width - scroll.Padding.Horizontal - 2;
			scroll.SuspendLayout();
			foreach (Control c in scroll.Controls) Card.FitWidth(c, width);
			scroll.ResumeLayout();
		};

		// Actions, always in view
		var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, BackColor = Theme.Window, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
		var save = Theme.Button("保存", Theme.ButtonKind.Primary);
		var reload = Theme.Button("重新读取");
		var defaults = Theme.Button("全部恢复默认权重");
		save.Click += async (_, _) => await Save();
		reload.Click += (_, _) => Load();
		defaults.Click += (_, _) => {
			foreach (var r in _rows) {
				r.On.Checked = true;
				r.Weight.Value = 10;
			}
		};
		_status.Margin = new Padding(8, 7, 0, 0);
		actions.Controls.AddRange([save, reload, defaults, _status]);

		Controls.Add(scroll);
		Controls.Add(actions);
		VisibleChanged += (_, _) => { if (Visible && _file == null) Load(); };
	}

	private static NumericUpDown Number(int min, int max) => new() { Minimum = min, Maximum = max, Width = 90 };
	private static Label Header(string text) {
		var l = Theme.Label(text, Theme.Small, Theme.Faint);
		l.Margin = new Padding(0, 0, 12, 6);
		return l;
	}

	private void UpdateChances() {
		decimal total = _rows.Where(r => r.On.Checked).Sum(r => r.Weight.Value);
		foreach (var r in _rows) {
			bool on = r.On.Checked && r.Weight.Value > 0 && total > 0;
			r.Bar.Value = on ? (float)(r.Weight.Value / total) : 0f;
			r.Chance.Text = on ? $"{r.Weight.Value / total * 100:F1}%" : "不会出现";
			r.Chance.ForeColor = on ? Theme.Muted : Theme.Faint;
		}
	}

	private void Load() {
		try {
			_file = _host.LocatePluginConfig();
			if (_file == null) {
				_status.Text = "找不到 Deadlock，先在「服务器设置」填 Deadlock 目录或启动一次服务器";
				return;
			}
			var root = JsonNode.Parse(File.ReadAllText(_file), documentOptions: Read)!.AsObject();
			var events = root["Events"] as JsonObject ?? new JsonObject();
			// Show what the plugin's migrations will make of an older file: version 3 turns
			// all_flex_slots on (it shipped switched off), version 4 moves the 120 s default to 90 s.
			int version = (int?)root["ConfigVersion"] ?? 0;
			bool flexMigrates = version < 3;
			foreach (var r in _rows) {
				var e = events[r.Id] as JsonObject;
				r.On.Checked = (r.Id == "all_flex_slots" && flexMigrates) || ((bool?)e?["Enabled"] ?? true);
				r.Weight.Value = Math.Clamp((int?)e?["Weight"] ?? 10, 0, 100);
			}
			int interval = (int?)root["IntervalSeconds"] ?? 90;
			if (version is >= 2 and < 4 && interval == 120) interval = 90;
			_interval.Value = Clamp(_interval, interval);
			_first.Value = Clamp(_first, (int?)root["FirstEventDelaySeconds"] ?? 120);
			_bonus.Value = Clamp(_bonus, (int?)root["BonusDurationSeconds"] ?? 180);
			_warmup.Value = Clamp(_warmup, (int?)root["WarmupSeconds"] ?? 45);
			_boost.Value = (decimal)Math.Clamp((double?)root["UnseenEventBoost"] ?? 3.0, 1, 10);
			UpdateChances();
			_status.Text = $"已读取 {_file}";
		} catch (Exception ex) {
			_status.Text = $"读取失败：{ex.Message}";
		}
	}

	private static decimal Clamp(NumericUpDown n, int v) => Math.Clamp(v, n.Minimum, n.Maximum);

	private async Task Save() {
		if (_file == null) {
			Load();
			if (_file == null) return;
		}
		try {
			// Edit the file in place so settings this page doesn't show are kept.
			var root = JsonNode.Parse(File.ReadAllText(_file), documentOptions: Read)!.AsObject();
			var events = root["Events"] as JsonObject ?? (JsonObject)(root["Events"] = new JsonObject());
			foreach (var r in _rows) {
				if (events[r.Id] is not JsonObject e) events[r.Id] = e = new JsonObject();
				e["Enabled"] = r.On.Checked;
				e["Weight"] = (int)r.Weight.Value;
			}
			root["IntervalSeconds"] = (int)_interval.Value;
			root["FirstEventDelaySeconds"] = (int)_first.Value;
			root["BonusDurationSeconds"] = (int)_bonus.Value;
			root["WarmupSeconds"] = (int)_warmup.Value;
			root["UnseenEventBoost"] = (double)_boost.Value;
			// What's saved here is the user's choice, so the plugin mustn't migrate over it.
			if ((int?)root["ConfigVersion"] is 2 or 3) root["ConfigVersion"] = 4;
			File.WriteAllText(_file, "// Configuration for Chaos Events\n" + root.ToJsonString(Write) + "\n");

			if (_host.Running) {
				await _run("dw_reloadconfig ChaosEventsPlugin");
				_status.Text = "已保存，插件已重新加载（正在进行的事件不受影响）";
			} else {
				_status.Text = "已保存，下次启动服务器生效";
			}
			Log.Ok("事件设置已保存");
		} catch (Exception ex) {
			_status.Text = $"保存失败：{ex.Message}";
		}
	}
}
