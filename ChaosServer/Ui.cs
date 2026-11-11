namespace ChaosServer;

static class Ui {
	public static void Title(string text) {
		Console.ForegroundColor = ConsoleColor.Magenta;
		Console.WriteLine(text);
		Console.ResetColor();
	}

	public static void Step(string text) {
		Console.ForegroundColor = ConsoleColor.Cyan;
		Console.WriteLine($"\n▶ {text}");
		Console.ResetColor();
	}

	public static void Info(string text) => Console.WriteLine($"  {text}");

	public static void Ok(string text) {
		Console.ForegroundColor = ConsoleColor.Green;
		Console.WriteLine($"  ✔ {text}");
		Console.ResetColor();
	}

	public static void Warn(string text) {
		Console.ForegroundColor = ConsoleColor.Yellow;
		Console.WriteLine($"  ! {text}");
		Console.ResetColor();
	}

	public static void Error(string text) {
		Console.ForegroundColor = ConsoleColor.Red;
		Console.WriteLine($"\n✘ {text}");
		Console.ResetColor();
	}

	public static void Highlight(string text) {
		Console.ForegroundColor = ConsoleColor.Black;
		Console.BackgroundColor = ConsoleColor.Yellow;
		Console.Write($" {text} ");
		Console.ResetColor();
		Console.WriteLine();
	}

	/// <summary>Prompt with a default that Enter accepts.</summary>
	public static string Ask(string question, string @default) {
		Console.Write($"  {question}" + (@default.Length > 0 ? $" [{@default}]" : "") + ": ");
		var line = Console.ReadLine()?.Trim();
		return string.IsNullOrEmpty(line) ? @default : line;
	}

	/// <summary>Single-line progress that rewrites itself.</summary>
	public static void Progress(string text) {
		var width = Math.Max(20, Console.WindowWidth - 1);
		var line = $"  {text}";
		Console.Write("\r" + (line.Length > width ? line[..width] : line.PadRight(width)));
	}

	public static void EndProgress() => Console.WriteLine();

	public static string Size(long bytes) => bytes switch {
		>= 1L << 30 => $"{bytes / (double)(1L << 30):F1} GB",
		>= 1L << 20 => $"{bytes / (double)(1L << 20):F1} MB",
		_ => $"{bytes / 1024.0:F0} KB",
	};
}
