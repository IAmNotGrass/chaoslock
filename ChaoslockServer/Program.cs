namespace ChaoslockServer;

static class Program {
	[STAThread]
	static void Main(string[] args) {
		if (Rename.RelaunchUnderNewName(args)) return;
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		Application.ThreadException += (_, e) => Log.Error($"内部错误：{e.Exception.Message}");
		// Development aid for an outside screenshot tool: --page <n> <folder> opens the classic
		// window on page n, writes <n>.ready into the folder once it's up, and exits a few seconds later.
		bool screenshot = args.Length == 3 && args[0] == "--page" && int.TryParse(args[1], out _);
		// The web UI needs the WebView2 runtime (part of Windows 11, and of Windows 10 with Edge);
		// without it, or with --classic, or if it fails to start, the classic window opens instead.
		if (!screenshot && !args.Contains("--classic") && WebWindow.RuntimeAvailable()) {
			var web = new WebWindow();
			Application.Run(web);
			if (!web.FailedToStart) return;
		}
		var form = new MainForm();
		if (screenshot) {
			int page = int.Parse(args[1]);
			form.Shown += async (_, _) => { await form.ShowPageFor(page, TimeSpan.FromSeconds(4), args[2]); form.Close(); };
		}
		Application.Run(form);
	}
}
