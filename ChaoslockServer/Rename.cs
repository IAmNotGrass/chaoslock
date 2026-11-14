using System.Diagnostics;

namespace ChaoslockServer;

/// <summary>
/// Moves an install from before the rename to Chaoslock (ChaosServer.exe, ChaosEventsPlugin.dll,
/// DeadlockChaos folders) over to the new names, keeping settings, the server folder and the
/// plugin's config. Every step is skipped when there's nothing old left.
/// </summary>
static class Rename {
	private const string OldExeName = "ChaosServer.exe";
	private const string ExeName = "Chaoslock.exe";
	private const string OldFolder = "DeadlockChaos";
	private const string Folder = "Chaoslock";
	private const string OldPlugin = "ChaosEventsPlugin";
	// Left next to the new config once the old one was taken over, so a stale copy written later
	// (by an older app still running) can't replace the settings again.
	private const string ConfigMarker = "migrated-from-ChaosEventsPlugin";

	/// <summary>
	/// Run first thing. An auto-update put the new program in the old exe's place
	/// (ChaosServer.exe): it copies itself to Chaoslock.exe, starts that and returns true, and
	/// the copy deletes the old file once this process has gone.
	/// </summary>
	public static bool RelaunchUnderNewName(string[] args) {
		if (args.Length == 2 && args[0] == "--replace") {
			DeleteWhenFree(args[1]);
			DeleteWhenFree(Path.ChangeExtension(args[1], ".old.exe")); // the update's leftover
			return false;
		}
		if (Environment.ProcessPath is not { } self || !Path.GetFileName(self).Equals(OldExeName, StringComparison.OrdinalIgnoreCase))
			return false;
		var target = Path.Combine(Path.GetDirectoryName(self)!, ExeName);
		try {
			File.Copy(self, target, true);
			Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, ArgumentList = { "--replace", self } });
			return true;
		} catch (Exception) {
			return false; // keep running under the old name rather than not at all
		}
	}

	private static void DeleteWhenFree(string file) {
		_ = Task.Run(async () => {
			for (int i = 0; i < 40 && File.Exists(file); i++) {
				try { File.Delete(file); } catch (Exception) { await Task.Delay(250); }
			}
		});
	}

	/// <summary>
	/// <paramref name="parent"/>\Chaoslock, moving <paramref name="parent"/>\DeadlockChaos there
	/// first if only the old one exists. If it can't be moved (something holds a file in it), the
	/// old folder keeps being used.
	/// </summary>
	public static string DataFolder(string parent) {
		var now = Path.Combine(parent, Folder);
		var old = Path.Combine(parent, OldFolder);
		if (Directory.Exists(now) || !Directory.Exists(old)) return now;
		try {
			Directory.Move(old, now);
			return now;
		} catch (Exception) {
			return old;
		}
	}

	/// <summary>Drops the old plugin from the plugins folder and takes over its config.</summary>
	public static void ServerFiles(string pluginDir, string configsDir) {
		foreach (var ext in new[] { ".dll", ".pdb" }) {
			try { File.Delete(Path.Combine(pluginDir, OldPlugin + ext)); } catch (Exception) { }
		}
		var oldDir = Path.Combine(configsDir, OldPlugin);
		var oldConfig = Path.Combine(oldDir, $"{OldPlugin}.jsonc");
		var newDir = Path.Combine(configsDir, Folder);
		try {
			if (File.Exists(oldConfig) && !File.Exists(Path.Combine(newDir, ConfigMarker))) {
				Directory.CreateDirectory(newDir);
				File.Copy(oldConfig, Path.Combine(newDir, $"{Folder}.jsonc"), true);
				File.WriteAllText(Path.Combine(newDir, ConfigMarker), "");
				Log.Ok("已把旧插件的设置搬到 Chaoslock");
			}
			if (Directory.Exists(oldDir)) Directory.Delete(oldDir, true);
		} catch (Exception ex) {
			Log.Warn($"搬旧插件设置时出错：{ex.Message}");
		}
	}
}
