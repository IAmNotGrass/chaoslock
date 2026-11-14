namespace ChaoslockServer;

enum LogKind { Info, Step, Ok, Warn, Error, Server }

/// <summary>Everything the host does is reported here; the window subscribes.</summary>
static class Log {
	public static event Action<string, LogKind>? Line;
	/// <summary>Short status for long operations (downloads, file sync). Replaces the previous one.</summary>
	public static event Action<string>? Progress;

	public static void Info(string text) => Line?.Invoke(text, LogKind.Info);
	public static void Step(string text) => Line?.Invoke(text, LogKind.Step);
	public static void Ok(string text) => Line?.Invoke(text, LogKind.Ok);
	public static void Warn(string text) => Line?.Invoke(text, LogKind.Warn);
	public static void Error(string text) => Line?.Invoke(text, LogKind.Error);
	public static void Server(string text) => Line?.Invoke(text, LogKind.Server);
	public static void Status(string text) => Progress?.Invoke(text);

	public static string Size(long bytes) => bytes switch {
		>= 1L << 30 => $"{bytes / (double)(1L << 30):F1} GB",
		>= 1L << 20 => $"{bytes / (double)(1L << 20):F1} MB",
		_ => $"{bytes / 1024.0:F0} KB",
	};
}
