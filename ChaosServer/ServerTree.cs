using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace ChaosServer;

/// <summary>
/// The server's own copy of the game, built next to (never inside) the player's Deadlock install.
/// </summary>
/// <remarks>
/// Big read-only files (vpk, dll, exe) are NTFS hardlinks to the client's files: same disk
/// blocks, no extra space, and the server never writes to them. Everything else is copied, so
/// nothing the server writes (configs, logs) can reach the client's files. Deadworks, the
/// plugin and an edited gameinfo.gi only ever exist in this tree. The client install is
/// only ever read.
/// </remarks>
sealed class ServerTree {
	private readonly string _client; // folder holding game\
	private readonly string _root;   // folder holding game\ for the server
	private readonly string _stateFile;

	public ServerTree(string clientDir, string treeDir) {
		_client = clientDir;
		_root = treeDir;
		_stateFile = Path.Combine(treeDir, ".chaos-tree.json");
	}

	public string Win64 => Path.Combine(_root, "game", "bin", "win64");
	public string Configs => Path.Combine(Win64, "configs");
	public string CitadelCfg => Path.Combine(_root, "game", "citadel", "cfg");

	private static readonly string[] LinkExtensions = [".vpk", ".dll", ".exe"];

	// Never mirrored from the client: player mods, and anything Deadworks or we provide.
	private static readonly string[] ExcludedPrefixes = [
		@"game\citadel\addons\",
		@"game\bin\win64\managed\",
		@"game\bin\win64\configs\",
		@"game\bin\win64\deadworks.exe",
		@"game\citadel\gameinfo.gi",
	];

	public bool UsedCopyFallback { get; private set; }

	/// <summary>Mirror the client's game files. Fast when nothing changed since last time.</summary>
	public void Sync(ISet<string> overlay) {
		var previous = LoadState("game");
		var current = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var src = Path.Combine(_client, "game");
		int seen = 0, linked = 0, copied = 0;

		var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
		foreach (var file in Directory.EnumerateFiles(src, "*", options)) {
			var rel = Path.Combine("game", Path.GetRelativePath(src, file));
			if (ExcludedPrefixes.Any(p => rel.StartsWith(p, StringComparison.OrdinalIgnoreCase)) || overlay.Contains(rel))
				continue;
			current.Add(rel);
			if (++seen % 200 == 0) Ui.Progress($"检查游戏文件 {seen} 个（新链接 {linked}，复制 {copied}）");

			var target = Path.Combine(_root, rel);
			var s = new FileInfo(file);
			var t = new FileInfo(target);
			if (t.Exists && t.Length == s.Length && t.LastWriteTimeUtc == s.LastWriteTimeUtc) continue;

			if (t.Exists) t.Delete();
			Directory.CreateDirectory(t.DirectoryName!);
			if (LinkExtensions.Contains(s.Extension.ToLowerInvariant()) && TryHardLink(target, file)) {
				linked++;
			} else {
				File.Copy(file, target, true);
				File.SetLastWriteTimeUtc(target, s.LastWriteTimeUtc);
				copied++;
			}
		}
		Ui.Progress($"检查游戏文件 {seen} 个（新链接 {linked}，复制 {copied}）");
		Ui.EndProgress();

		// Files Steam removed in an update.
		foreach (var gone in previous.Except(current, StringComparer.OrdinalIgnoreCase))
			TryDelete(Path.Combine(_root, gone));
		SaveState("game", current);
	}

	/// <summary>Copy a Deadworks release over the tree, removing files an older release had.</summary>
	public void ApplyRelease(string releaseDir) {
		var previous = LoadState("release");
		var current = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var file in Directory.EnumerateFiles(releaseDir, "*", SearchOption.AllDirectories)) {
			var rel = Path.GetRelativePath(releaseDir, file);
			if (!rel.StartsWith(@"game\", StringComparison.OrdinalIgnoreCase)) continue;
			current.Add(rel);
			var target = Path.Combine(_root, rel);
			Directory.CreateDirectory(Path.GetDirectoryName(target)!);
			File.Copy(file, target, true);
		}
		foreach (var gone in previous.Except(current, StringComparer.OrdinalIgnoreCase))
			TryDelete(Path.Combine(_root, gone));
		SaveState("release", current);
	}

	public static HashSet<string> ReleaseFiles(string releaseDir) =>
		Directory.EnumerateFiles(releaseDir, "*", SearchOption.AllDirectories)
			.Select(f => Path.GetRelativePath(releaseDir, f))
			.Where(r => r.StartsWith(@"game\", StringComparison.OrdinalIgnoreCase))
			.ToHashSet(StringComparer.OrdinalIgnoreCase);

	public string ClientGameInfo => Path.Combine(_client, "game", "citadel", "gameinfo.gi");
	public string GameInfo => Path.Combine(_root, "game", "citadel", "gameinfo.gi");

	private HashSet<string> LoadState(string key) {
		try {
			if (File.Exists(_stateFile) && JsonNode.Parse(File.ReadAllText(_stateFile))?[key] is JsonArray arr)
				return arr.Select(n => (string)n!).ToHashSet(StringComparer.OrdinalIgnoreCase);
		} catch {
			// A damaged state file only costs a slower sync.
		}
		return new(StringComparer.OrdinalIgnoreCase);
	}

	private void SaveState(string key, HashSet<string> files) {
		JsonObject state;
		try {
			state = File.Exists(_stateFile) ? JsonNode.Parse(File.ReadAllText(_stateFile)) as JsonObject ?? new() : new();
		} catch {
			state = new();
		}
		state[key] = new JsonArray(files.Order(StringComparer.OrdinalIgnoreCase).Select(f => (JsonNode)f!).ToArray());
		Directory.CreateDirectory(_root);
		File.WriteAllText(_stateFile, state.ToJsonString());
	}

	private static void TryDelete(string path) {
		try { File.Delete(path); } catch { /* in use or already gone */ }
	}

	private bool TryHardLink(string link, string existing) {
		if (CreateHardLink(LongPath(link), LongPath(existing), IntPtr.Zero)) return true;
		int err = Marshal.GetLastWin32Error();
		if (!UsedCopyFallback) Ui.Warn($"无法创建硬链接（{new Win32Exception(err).Message}），改为复制文件，会占用额外磁盘空间");
		UsedCopyFallback = true;
		return false;
	}

	private static string LongPath(string p) => p.Length >= 240 && !p.StartsWith(@"\\?\") ? @"\\?\" + Path.GetFullPath(p) : p;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
}
