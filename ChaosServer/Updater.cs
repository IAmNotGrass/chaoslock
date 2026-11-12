using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ChaosServer;

/// <summary>
/// Updates from the host's own update server (Settings.UpdateUrl): a folder with latest.json,
/// the plugin dll and ChaosServer.exe, published by tools/publish-update.sh.
/// </summary>
/// <remarks>
/// latest.json: { "version": "0.9.16", "plugin": { "file": "...dll", "sha256": "..." },
///                "app": { "file": "ChaosServer.exe", "sha256": "..." } }
/// A new plugin goes to a cache under AppDir (used for every server start from then on) and,
/// while the server runs, straight into its plugins folder, which Deadworks watches and
/// hot-reloads. A new exe replaces this one on disk (a running exe can be renamed, not
/// overwritten) and takes effect on the next start.
/// </remarks>
static class Updater {
	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

	public sealed record FileEntry(string File, string Sha256);
	public sealed record Manifest(string Version, FileEntry? Plugin, FileEntry? App);

	private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

	public static string CacheDir => Path.Combine(ServerHost.AppDir, "updates");
	public static string CachedPlugin => Path.Combine(CacheDir, "ChaosEventsPlugin.dll");
	private static string CachedPluginVersion => Path.Combine(CacheDir, "plugin.version");

	/// <summary>This exe's version, e.g. 0.9.16 (the plugin inside it is the same release).</summary>
	public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

	private static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ChaosServer.exe");
	private static string OldExe => Path.ChangeExtension(ExePath, ".old.exe");

	/// <summary>The exe replaced by the last update, still on disk while it ran; gone once this one starts.</summary>
	public static void CleanUpOldExe() {
		try { if (File.Exists(OldExe)) File.Delete(OldExe); } catch (Exception) { /* still locked: next time */ }
	}

	private static Uri Base(string url) => new(url.EndsWith('/') ? url : url + "/");

	public static async Task<Manifest> FetchManifest(string url) {
		var json = await Http.GetStringAsync(new Uri(Base(url), "latest.json"));
		return JsonSerializer.Deserialize<Manifest>(json, Json) ?? throw new InvalidDataException("latest.json 是空的");
	}

	private static string Sha256Of(string file) {
		using var s = File.OpenRead(file);
		return Convert.ToHexString(SHA256.HashData(s));
	}

	/// <summary>Downloads <paramref name="entry"/> to <paramref name="dest"/> through a temp file, checking its hash.</summary>
	private static async Task Download(string url, FileEntry entry, string dest) {
		var tmp = dest + ".download";
		using (var resp = await Http.GetAsync(new Uri(Base(url), entry.File), HttpCompletionOption.ResponseHeadersRead)) {
			resp.EnsureSuccessStatusCode();
			await using var src = await resp.Content.ReadAsStreamAsync();
			await using var dst = File.Create(tmp);
			await src.CopyToAsync(dst);
		}
		if (!Sha256Of(tmp).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase)) {
			File.Delete(tmp);
			throw new InvalidDataException($"{entry.File} 校验失败（下载不完整或文件被改过）");
		}
		File.Move(tmp, dest, true);
	}

	/// <summary>The plugin version a server started now gets: the cached update's, else this exe's.</summary>
	public static string PluginVersion =>
		PluginToInstall() != null && File.Exists(CachedPluginVersion) ? File.ReadAllText(CachedPluginVersion).Trim() : Current.ToString(3);

	/// <summary>The plugin to install: the cached update when it's at least as new as the one in this exe, else null.</summary>
	public static string? PluginToInstall() {
		if (!File.Exists(CachedPlugin) || !File.Exists(CachedPluginVersion)) return null;
		return Version.TryParse(File.ReadAllText(CachedPluginVersion).Trim(), out var v) && v >= Current ? CachedPlugin : null;
	}

	/// <summary>Fetches the manifest's plugin into the cache if it differs from the cached one; true when it did.</summary>
	public static async Task<bool> UpdatePluginCache(string url, Manifest m) {
		if (m.Plugin == null) return false;
		if (File.Exists(CachedPlugin) && Sha256Of(CachedPlugin).Equals(m.Plugin.Sha256, StringComparison.OrdinalIgnoreCase)) {
			File.WriteAllText(CachedPluginVersion, m.Version);
			return false;
		}
		Directory.CreateDirectory(CacheDir);
		await Download(url, m.Plugin, CachedPlugin);
		File.WriteAllText(CachedPluginVersion, m.Version);
		return true;
	}

	/// <summary>Puts the cached plugin into <paramref name="pluginDir"/> if it differs; true when it did.</summary>
	public static bool DeployCachedPlugin(string pluginDir) {
		if (PluginToInstall() is not { } cached) return false;
		var target = Path.Combine(pluginDir, Path.GetFileName(cached));
		if (File.Exists(target) && Sha256Of(target) == Sha256Of(cached)) return false;
		Directory.CreateDirectory(pluginDir);
		File.Copy(cached, target, true);
		return true;
	}

	/// <summary>Replaces this exe with a newer one from the manifest; true when the next start will run it.</summary>
	public static async Task<bool> UpdateApp(string url, Manifest m) {
		if (m.App == null || !Version.TryParse(m.Version, out var v) || v <= Current) return false;
		if (File.Exists(OldExe)) return true; // already swapped, waiting for a restart
		var fresh = ExePath + ".new";
		await Download(url, m.App, fresh);
		File.Move(ExePath, OldExe, true);
		File.Move(fresh, ExePath, true);
		return true;
	}

	public static void Restart() => Process.Start(new ProcessStartInfo(ExePath) { UseShellExecute = true });
}
