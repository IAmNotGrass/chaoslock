using System.Runtime.InteropServices;

namespace ChaosServer;

/// <summary>Colours, fonts and styling for the dark look; every control goes through here.</summary>
static class Theme {
	public static readonly Color Window = Color.FromArgb(19, 20, 24);
	public static readonly Color Sidebar = Color.FromArgb(14, 15, 18);
	public static readonly Color Surface = Color.FromArgb(28, 30, 36);
	public static readonly Color Raised = Color.FromArgb(38, 41, 49);
	public static readonly Color Hover = Color.FromArgb(50, 54, 64);
	public static readonly Color Border = Color.FromArgb(48, 51, 60);
	public static readonly Color Text = Color.FromArgb(230, 232, 238);
	public static readonly Color Muted = Color.FromArgb(146, 152, 166);
	public static readonly Color Faint = Color.FromArgb(96, 101, 114);
	public static readonly Color Accent = Color.FromArgb(124, 92, 255);
	public static readonly Color AccentHover = Color.FromArgb(143, 116, 255);
	public static readonly Color Green = Color.FromArgb(63, 185, 80);
	public static readonly Color Orange = Color.FromArgb(219, 160, 50);
	public static readonly Color Red = Color.FromArgb(240, 90, 90);
	public static readonly Color LogBack = Color.FromArgb(14, 15, 18);

	public static readonly Font Body = new("Microsoft YaHei UI", 9.5f);
	public static readonly Font Small = new("Microsoft YaHei UI", 8.5f);
	public static readonly Font Bold = new("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
	public static readonly Font Heading = new("Microsoft YaHei UI", 12f, FontStyle.Bold);
	public static readonly Font Title = new("Microsoft YaHei UI", 15f, FontStyle.Bold);
	public static readonly Font Mono = new("Consolas", 9.5f);
	public static readonly Font MonoLarge = new("Consolas", 13f);
	// Windows 10/11 icon font; glyphs below are from it.
	public static readonly Font Icons = new("Segoe MDL2 Assets", 11f);

	public enum ButtonKind { Primary, Secondary, Danger, Ghost }

	public static T Style<T>(T b, ButtonKind kind = ButtonKind.Secondary) where T : ButtonBase {
		b.FlatStyle = FlatStyle.Flat;
		b.FlatAppearance.BorderSize = kind == ButtonKind.Ghost ? 1 : 0;
		b.FlatAppearance.BorderColor = Border;
		b.Cursor = Cursors.Hand;
		b.Font = Body;
		b.Padding = new Padding(10, 4, 10, 4);
		b.UseVisualStyleBackColor = false;
		(Color back, Color hover, Color fore) = kind switch {
			ButtonKind.Primary => (Accent, AccentHover, Color.White),
			ButtonKind.Danger => (Color.FromArgb(70, 36, 40), Color.FromArgb(96, 44, 50), Color.FromArgb(255, 170, 170)),
			ButtonKind.Ghost => (Window, Raised, Text),
			_ => (Raised, Hover, Text),
		};
		b.BackColor = back;
		b.ForeColor = fore;
		b.FlatAppearance.MouseOverBackColor = hover;
		b.FlatAppearance.MouseDownBackColor = hover;
		return b;
	}

	public static Button Button(string text, ButtonKind kind = ButtonKind.Secondary) =>
		Style(new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 8, 8) }, kind);

	public static void Input(Control c) {
		c.BackColor = Raised;
		c.ForeColor = Text;
		c.Font = Body;
		switch (c) {
			case TextBox t: t.BorderStyle = BorderStyle.FixedSingle; break;
			case NumericUpDown n: n.BorderStyle = BorderStyle.FixedSingle; break;
			case ComboBox cb: cb.FlatStyle = FlatStyle.Flat; break;
			case CheckBox ch: ch.FlatStyle = FlatStyle.Flat; ch.FlatAppearance.BorderColor = Faint; ch.FlatAppearance.CheckedBackColor = Accent; ch.BackColor = Color.Transparent; break;
			case RadioButton r: r.FlatStyle = FlatStyle.Flat; r.FlatAppearance.BorderColor = Faint; r.FlatAppearance.CheckedBackColor = Accent; r.BackColor = Color.Transparent; break;
		}
	}

	/// <summary>The colour actually behind a control: its first parent that isn't transparent.</summary>
	public static Color BackOf(Control c) {
		for (var p = c.Parent; p != null; p = p.Parent)
			if (p.BackColor.A == 255) return p.BackColor;
		return Window;
	}

	public static Label Label(string text, Font? font = null, Color? color = null) =>
		new() { Text = text, AutoSize = true, Font = font ?? Body, ForeColor = color ?? Text, BackColor = Color.Transparent };

	/// <summary>Muted text that wraps at <paramref name="width"/>.</summary>
	public static Label Hint(string text, int width = 760) =>
		new() { Text = text, AutoSize = true, MaximumSize = new Size(width, 0), Font = Small, ForeColor = Muted, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 10) };

	// ── Dark window chrome (Windows 10 1809+; ignored elsewhere) ─────────────

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

	[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
	private static extern int SetWindowTheme(nint hwnd, string? app, string? idList);

	public static void DarkTitleBar(Form f) {
		try {
			int on = 1;
			if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
			int caption = ColorTranslator.ToWin32(Sidebar);
			DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); // Windows 11 caption colour
		} catch (Exception) {
			// older Windows: keep the default title bar
		}
	}

	/// <summary>Dark scroll bars on a control that has them.</summary>
	public static void DarkScrollbars(Control c) {
		void Apply() {
			try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { }
		}
		if (c.IsHandleCreated) Apply();
		else c.HandleCreated += (_, _) => Apply();
	}
}

/// <summary>A rounded panel with a little padding: the building block of every page.</summary>
sealed class Card : Panel {
	public Card() {
		BackColor = Theme.Surface;
		Padding = new Padding(16, 14, 16, 12);
		Margin = new Padding(0, 0, 0, 12);
		DoubleBuffered = true;
	}

	protected override void OnPaintBackground(PaintEventArgs e) {
		e.Graphics.Clear(Theme.BackOf(this));
		e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
		using var path = Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 8);
		using var brush = new SolidBrush(BackColor);
		e.Graphics.FillPath(brush, path);
	}

	public static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r, int radius) {
		var p = new System.Drawing.Drawing2D.GraphicsPath();
		int d = radius * 2;
		p.AddArc(r.X, r.Y, d, d, 180, 90);
		p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
		p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		p.CloseFigure();
		return p;
	}

	public const string WrapTag = "wrap";

	/// <summary>Sizes a card to <paramref name="width"/> and lets its wrapping content use that width.</summary>
	public static void FitWidth(Control card, int width) {
		card.MinimumSize = new Size(width, 0);
		card.MaximumSize = new Size(width, 0);
		foreach (var c in Descendants(card))
			if (Equals(c.Tag, WrapTag)) c.MaximumSize = new Size(Math.Max(200, width - card.Padding.Horizontal - 4), 0);
			else if (c is Label { AutoSize: true } l && l.MaximumSize.Width > 0) l.MaximumSize = new Size(Math.Max(200, width - card.Padding.Horizontal - 4), 0);
	}

	private static IEnumerable<Control> Descendants(Control c) {
		foreach (Control child in c.Controls) {
			yield return child;
			foreach (var d in Descendants(child)) yield return d;
		}
	}

	/// <summary>A card with a heading and an optional hint, whose content flows left to right.</summary>
	public static Card Section(string title, string? hint, out FlowLayoutPanel content) {
		var card = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
		var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(card.Padding.Left, card.Padding.Top), BackColor = Color.Transparent, Margin = Padding.Empty };
		var heading = Theme.Label(title, Theme.Bold);
		heading.Margin = new Padding(0, 0, 0, hint == null ? 10 : 2);
		col.Controls.Add(heading);
		if (hint != null) col.Controls.Add(Theme.Hint(hint));
		content = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent, Margin = Padding.Empty, MaximumSize = new Size(900, 0), Tag = WrapTag };
		col.Controls.Add(content);
		card.Controls.Add(col);
		return card;
	}
}

/// <summary>A sidebar entry: icon, label, and an accent bar when selected.</summary>
sealed class NavButton : Control {
	private readonly string _icon;
	private bool _hover;
	[System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
	public bool Selected { get; set { field = value; Invalidate(); } }

	public NavButton(string icon, string text) {
		_icon = icon;
		Text = text;
		Height = 40;
		Dock = DockStyle.Top;
		Cursor = Cursors.Hand;
		DoubleBuffered = true;
		ForeColor = Theme.Text;
	}

	protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
	protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics;
		g.Clear(Selected ? Theme.Surface : _hover ? Color.FromArgb(22, 23, 28) : Theme.Sidebar);
		g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
		if (Selected) using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 8, 3, Height - 16);
		var fore = Selected ? Theme.Text : Theme.Muted;
		TextRenderer.DrawText(g, _icon, Theme.Icons, new Rectangle(18, 0, 24, Height), Selected ? Theme.Accent : fore, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
		TextRenderer.DrawText(g, Text, Selected ? Theme.Bold : Theme.Body, new Rectangle(50, 0, Width - 54, Height), fore, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
	}
}

/// <summary>An event button: the event's name, and its id in small print underneath.</summary>
sealed class EventTile : Control {
	private readonly string _id;
	private bool _hover, _down;

	public EventTile(string title, string id) {
		Text = title;
		_id = id;
		Size = new Size(168, 54);
		Margin = new Padding(0, 0, 8, 8);
		Cursor = Cursors.Hand;
		DoubleBuffered = true;
	}

	protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
	protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
	protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
	protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
	protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics;
		g.Clear(Theme.BackOf(this));
		g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
		var back = !Enabled ? Theme.Surface : _down ? Theme.Accent : _hover ? Theme.Hover : Theme.Raised;
		using (var path = Card.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 6))
		using (var brush = new SolidBrush(back))
		using (var pen = new Pen(Enabled ? back : Theme.Border)) {
			g.FillPath(brush, path);
			g.DrawPath(pen, path);
		}
		var title = Enabled ? Theme.Text : Theme.Faint;
		var id = Enabled ? (_down ? Color.FromArgb(220, 210, 255) : Theme.Muted) : Theme.Faint;
		TextRenderer.DrawText(g, Text, Theme.Body, new Rectangle(10, 8, Width - 16, 20), title, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
		TextRenderer.DrawText(g, _id, Theme.Small, new Rectangle(10, 29, Width - 16, 18), id, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
	}
}

/// <summary>A thin bar showing a share between 0 and 1.</summary>
sealed class ShareBar : Control {
	[System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
	public float Value { get; set { field = Math.Clamp(value, 0f, 1f); Invalidate(); } }

	public ShareBar() {
		Size = new Size(180, 8);
		DoubleBuffered = true;
	}

	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics;
		g.Clear(Theme.BackOf(this));
		g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
		using (var track = Card.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
		using (var brush = new SolidBrush(Theme.Raised))
			g.FillPath(brush, track);
		int w = (int)Math.Round((Width - 1) * Value);
		if (w < Height) return;
		using var fill = Card.Rounded(new Rectangle(0, 0, w, Height - 1), Height / 2);
		using var accent = new SolidBrush(Theme.Accent);
		g.FillPath(accent, fill);
	}
}

/// <summary>A coloured dot and a word: the server's state.</summary>
sealed class StatusBadge : Control {
	[System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
	public Color Dot { get; set { field = value; Invalidate(); } } = Theme.Faint;

	public StatusBadge() {
		Size = new Size(150, 30);
		DoubleBuffered = true;
		Font = Theme.Bold;
	}

	protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics;
		g.Clear(Theme.BackOf(this));
		g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
		var size = TextRenderer.MeasureText(Text, Font);
		var pill = new Rectangle(0, 2, Math.Min(Width - 1, size.Width + 34), Height - 5);
		using (var path = Card.Rounded(pill, pill.Height / 2))
		using (var brush = new SolidBrush(Color.FromArgb(40, Dot)))
			g.FillPath(brush, path);
		using (var dot = new SolidBrush(Dot)) g.FillEllipse(dot, 12, Height / 2 - 5, 9, 9);
		TextRenderer.DrawText(g, Text, Font, new Rectangle(28, 0, Width - 28, Height), Dot, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
	}
}
