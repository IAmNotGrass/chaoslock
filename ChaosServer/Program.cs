namespace ChaosServer;

static class Program {
	[STAThread]
	static void Main() {
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		Application.ThreadException += (_, e) => Log.Error($"内部错误：{e.Exception.Message}");
		Application.Run(new MainForm());
	}
}
