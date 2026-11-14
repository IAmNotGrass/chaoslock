using Microsoft.Win32;

namespace ChaoslockServer;

static class Steam {
	public const string DeadlockAppId = "1422450";

	public static string? SteamPath() {
		var path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
			?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
		return path != null && Directory.Exists(path) ? Path.GetFullPath(path) : null;
	}

	/// <summary>The Deadlock install folder (the one holding <c>game\</c>), or null.</summary>
	public static string? FindDeadlock() {
		var steam = SteamPath();
		if (steam == null) return null;

		var libraries = new List<string> { steam };
		var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
		if (File.Exists(vdf)) {
			var root = VdfNode.Parse(File.ReadAllText(vdf))["libraryfolders"];
			if (root != null)
				foreach (var lib in root.Children.Values)
					if (lib.Value("path") is { } p) libraries.Add(p.Replace(@"\\", @"\"));
		}

		foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase)) {
			var steamapps = Path.Combine(lib, "steamapps");
			var installDir = "Deadlock";
			var acf = Path.Combine(steamapps, $"appmanifest_{DeadlockAppId}.acf");
			if (File.Exists(acf) && VdfNode.Parse(File.ReadAllText(acf))["AppState"]?.Value("installdir") is { } d)
				installDir = d;
			var dir = Path.Combine(steamapps, "common", installDir);
			if (IsDeadlockDir(dir)) return dir;
		}
		return null;
	}

	public static bool IsDeadlockDir(string dir) =>
		File.Exists(Path.Combine(dir, "game", "citadel", "gameinfo.gi")) &&
		Directory.Exists(Path.Combine(dir, "game", "bin", "win64"));

	/// <summary>The account last signed in to Steam on this PC: (SteamID64, persona name).</summary>
	public static (string SteamId64, string Name)? LastUser() {
		var steam = SteamPath();
		if (steam == null) return null;
		var file = Path.Combine(steam, "config", "loginusers.vdf");
		if (!File.Exists(file)) return null;
		var users = VdfNode.Parse(File.ReadAllText(file))["users"];
		if (users == null) return null;
		var pick = users.Children.FirstOrDefault(u => u.Value.Value("MostRecent") == "1");
		if (pick.Key == null) pick = users.Children.FirstOrDefault();
		return pick.Key == null ? null : (pick.Key, pick.Value.Value("PersonaName") ?? "host");
	}
}
