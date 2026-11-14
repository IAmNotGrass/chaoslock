using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ChaoslockServer;

/// <summary>
/// Updates from the host's own update server (Settings.UpdateUrl): a folder with latest.json,
/// the plugin dll and Chaoslock.exe, published by tools/publish-update.sh.
/// </summary>
/// <remarks>
/// latest.json: { "version": "0.9.16", "plugin": { "file": "...dll", "sha256": "..." },
///                "app": { "file": "Chaoslock.exe", "sha256": "..." } }
/// A new plugin goes to a cache under AppDir (used for every server start from then on) and,
/// while the server runs, straight into its plugins folder, which Deadworks watches and
/// hot-reloads. A new exe replaces this one on disk (a running exe can be renamed, not
/// overwritten) and takes effect on the next start.
/// </remarks>
static class Updater {
	// No overall limit: the 52 MB exe takes minutes on a slow link (a 30 s limit cut every attempt
	// short). The manifest gets a short limit; downloads restart when no data comes for a while.
	private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
	private static readonly TimeSpan ManifestTimeout = TimeSpan.FromSeconds(20);
	private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
	private const int Attempts = 4;

	public sealed record FileEntry(string File, string Sha256);
	public sealed record Manifest(string Version, FileEntry? Plugin, FileEntry? App);

	private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

	public static string CacheDir => Path.Combine(ServerHost.AppDir, "updates");
	public static string CachedPlugin => Path.Combine(CacheDir, "Chaoslock.dll");
	private static string CachedPluginVersion => Path.Combine(CacheDir, "plugin.version");

	/// <summary>This exe's version, e.g. 0.9.16 (the plugin inside it is the same release).</summary>
	public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

	private static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Chaoslock.exe");
	private static string OldExe => Path.ChangeExtension(ExePath, ".old.exe");

	/// <summary>The exe replaced by the last update, still on disk while it ran; gone once this one starts.</summary>
	public static void CleanUpOldExe() {
		try { if (File.Exists(OldExe)) File.Delete(OldExe); } catch (Exception) { /* still locked: next time */ }
		// The cache from before the rename (ChaosEventsPlugin.dll): the next check fetches Chaoslock.dll.
		try { File.Delete(Path.Combine(CacheDir, "ChaosEventsPlugin.dll")); } catch (Exception) { }
	}

	private static Uri Base(string url) => new(url.EndsWith('/') ? url : url + "/");

	public static async Task<Manifest> FetchManifest(string url) {
		using var cts = new CancellationTokenSource(ManifestTimeout);
		string json;
		try {
			json = await Http.GetStringAsync(new Uri(Base(url), "latest.json"), cts.Token);
		} catch (OperationCanceledException) when (cts.IsCancellationRequested) {
			throw new TimeoutException("更新服务器 20 秒内没有响应");
		}
		return JsonSerializer.Deserialize<Manifest>(json, Json) ?? throw new InvalidDataException("latest.json 是空的");
	}

	private static string Sha256Of(string file) {
		using var s = File.OpenRead(file);
		return Convert.ToHexString(SHA256.HashData(s));
	}

	/// <summary>
	/// Downloads <paramref name="entry"/> to <paramref name="dest"/>, checking its hash. The
	/// partial file is named after the hash and kept when every attempt fails, so the next check
	/// carries on from there instead of starting over.
	/// </summary>
	private static async Task Download(string url, FileEntry entry, string dest) {
		var part = $"{dest}.{entry.Sha256[..Math.Min(12, entry.Sha256.Length)]}.download";
		var uri = new Uri(Base(url), entry.File);
		for (int attempt = 1; ; attempt++) {
			try {
				await DownloadOnce(uri, part, entry.File);
				break;
			} catch (Exception ex) when (attempt < Attempts && ex is HttpRequestException or IOException or TimeoutException) {
				Log.Status($"下载 {entry.File} 中断（{ex.Message}），{attempt}/{Attempts - 1} 次重试");
				await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
			}
		}
		if (!Sha256Of(part).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase)) {
			File.Delete(part);
			throw new InvalidDataException($"{entry.File} 校验失败（下载不完整或文件被改过）");
		}
		File.Move(part, dest, true);
		Log.Status($"下载 {entry.File}：完成");
	}

	/// <summary>Appends to <paramref name="part"/>, resuming with a Range request when the server allows it.</summary>
	private static async Task DownloadOnce(Uri uri, string part, string label) {
		long have = File.Exists(part) ? new FileInfo(part).Length : 0;
		using var req = new HttpRequestMessage(HttpMethod.Get, uri);
		if (have > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
		HttpResponseMessage resp;
		using (var connect = new CancellationTokenSource(StallTimeout)) {
			try {
				resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connect.Token);
			} catch (OperationCanceledException) when (connect.IsCancellationRequested) {
				throw new TimeoutException("连接没有响应");
			}
		}
		using (resp) {
			if (resp.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) {
				File.Delete(part); // already complete or stale; start over
				throw new IOException("断点无效，重新下载");
			}
			resp.EnsureSuccessStatusCode();
			bool resumed = have > 0 && resp.StatusCode == System.Net.HttpStatusCode.PartialContent;
			if (!resumed) have = 0;
			long total = (resp.Content.Headers.ContentLength ?? -1) is var len and >= 0 ? len + have : 0;
			await using var src = await resp.Content.ReadAsStreamAsync();
			await using var dst = new FileStream(part, resumed ? FileMode.Append : FileMode.Create);
			var buf = new byte[1 << 16];
			long done = have;
			var last = DateTime.MinValue;
			while (true) {
				int n;
				using (var stall = new CancellationTokenSource(StallTimeout)) {
					try {
						n = await src.ReadAsync(buf, stall.Token);
					} catch (OperationCanceledException) when (stall.IsCancellationRequested) {
						throw new TimeoutException("30 秒没有收到数据");
					}
				}
				if (n == 0) break;
				await dst.WriteAsync(buf.AsMemory(0, n));
				done += n;
				if (DateTime.UtcNow - last > TimeSpan.FromMilliseconds(300)) {
					last = DateTime.UtcNow;
					Log.Status(total > 0 ? $"下载更新 {label}：{Log.Size(done)} / {Log.Size(total)}" : $"下载更新 {label}：{Log.Size(done)}");
				}
			}
			if (total > 0 && done < total) throw new IOException($"只收到 {Log.Size(done)} / {Log.Size(total)}");
		}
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
