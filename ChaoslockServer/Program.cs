namespace ChaoslockServer;

static class Program {
	[STAThread]
	static void Main(string[] args) {
		if (Rename.RelaunchUnderNewName(args)) return;
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		Application.ThreadException += (_, e) => Log.Error($"内部错误：{e.Exception.Message}");
		var form = new MainForm();
		// Development aid for an outside screenshot tool: --page <n> <folder> opens on page n, writes
		// <n>.ready into the folder once it's up, and exits a few seconds later.
		if (args.Length == 3 && args[0] == "--page" && int.TryParse(args[1], out int page))
			form.Shown += async (_, _) => { await form.ShowPageFor(page, TimeSpan.FromSeconds(4), args[2]); form.Close(); };
		Application.Run(form);
	}
}
