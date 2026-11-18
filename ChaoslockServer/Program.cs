using System.Diagnostics;

namespace ChaoslockServer;

static class Program {
	private const string WebView2Download = "https://developer.microsoft.com/microsoft-edge/webview2/";

	[STAThread]
	static void Main(string[] args) {
		if (Rename.RelaunchUnderNewName(args)) return;
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		Application.ThreadException += (_, e) => Log.Error($"内部错误：{e.Exception.Message}");
		if (!WebWindow.RuntimeAvailable()) {
			ExplainWebView2("这台电脑缺少界面组件 WebView2。");
			return;
		}
		Application.Run(new WebWindow());
	}

	/// <summary>The window can't show without WebView2: says so and offers Microsoft's download page.</summary>
	public static void ExplainWebView2(string problem) {
		var answer = MessageBox.Show($"{problem}\n\nWindows 11 自带它，Windows 10 装了 Edge 一般也有。点「确定」打开微软的下载页，安装「Evergreen Bootstrapper」后重新打开 Chaoslock。",
			"Chaoslock", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
		if (answer == DialogResult.OK) Process.Start(new ProcessStartInfo(WebView2Download) { UseShellExecute = true });
	}
}
