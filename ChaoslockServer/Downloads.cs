using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ChaoslockServer;

/// <summary>Fetches the two things a Deadworks server needs besides the game: Deadworks and a .NET 10 runtime.</summary>
static class Downloads {
	private static readonly HttpClient Http = CreateClient();

	private static HttpClient CreateClient() {
		// Per-request limits below instead: a big download may take long, a stalled one must not.
		var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
		http.DefaultRequestHeaders.UserAgent.ParseAdd("deadlock-chaos-server/0.1");
		return http;
	}

	private const string DeadworksLatest = "https://api.github.com/repos/Deadworks-net/deadworks/releases/latest";
	private const string DotnetMetadata = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json";
	private const string Complete = ".complete";

	// Version checks happen on every start; with a copy already downloaded they mustn't hold it up.
	private static readonly TimeSpan MetadataTimeout = TimeSpan.FromSeconds(20);
	// A download with no bytes for this long is restarted (resuming where it stopped).
	private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
	private const int Attempts = 4;

	/// <summary>Release metadata; tried once when a copy is already installed, a few times when not.</summary>
	private static async Task<JsonNode> GetJson(string url, string label, string cacheDir) {
		int tries = Installed(cacheDir) == null ? 3 : 1;
		for (int i = 1; ; i++) {
			Log.Status($"获取 {label} 版本信息…");
			using var cts = new CancellationTokenSource(MetadataTimeout);
			try {
				return JsonNode.Parse(await Http.GetStringAsync(url, cts.Token))!;
			} catch (Exception ex) when (i < tries && ex is HttpRequestException or OperationCanceledException) {
				Log.Warn($"获取 {label} 版本信息失败，第 {i} 次重试");
			} catch (OperationCanceledException) when (cts.IsCancellationRequested) {
				throw new TimeoutException($"{MetadataTimeout.TotalSeconds:0} 秒内没有响应");
			}
		}
	}

	/// <summary>Latest Deadworks release extracted under <paramref name="cacheDir"/>; returns (tag, dir).</summary>
	public static async Task<(string Tag, string Dir)> EnsureDeadworks(string cacheDir) {
		string tag, url;
		try {
			var json = await GetJson(DeadworksLatest, "Deadworks", cacheDir);
			tag = (string)json["tag_name"]!;
			url = json["assets"]!.AsArray()
				.Select(a => (string)a!["browser_download_url"]!)
				.First(u => u.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
		} catch (Exception ex) {
			var installed = Installed(cacheDir);
			if (installed == null) throw new Exception($"无法获取 Deadworks 最新版本: {ex.Message}");
			Log.Warn($"无法检查 Deadworks 更新（{ex.Message}），使用已下载的 {Path.GetFileName(installed)}");
			return (Path.GetFileName(installed), installed);
		}

		var dir = Path.Combine(cacheDir, tag);
		if (!File.Exists(Path.Combine(dir, Complete))) {
			var zip = await Download(url, Path.Combine(cacheDir, $"{tag}.zip"), $"Deadworks {tag}");
			Extract(zip, dir);
			File.Delete(zip);
		}
		return (tag, dir);
	}

	/// <summary>Newest .NET 10 runtime extracted under <paramref name="cacheDir"/>; returns its folder (for DOTNET_ROOT).</summary>
	public static async Task<string> EnsureDotnet(string cacheDir) {
		string version, url, sha512;
		try {
			var meta = await GetJson(DotnetMetadata, ".NET", cacheDir);
			version = (string)meta["latest-runtime"]!;
			var file = meta["releases"]!.AsArray()
				.Select(r => r!["runtime"])
				.First(r => r != null && (string)r["version"]! == version)!["files"]!.AsArray()
				.First(f => (string)f!["name"]! == "dotnet-runtime-win-x64.zip")!;
			url = (string)file["url"]!;
			sha512 = (string)file["hash"]!;
		} catch (Exception ex) {
			var installed = Installed(cacheDir);
			if (installed == null) throw new Exception($"无法获取 .NET 运行时信息: {ex.Message}");
			Log.Warn($"无法检查 .NET 更新（{ex.Message}），使用已下载的 {Path.GetFileName(installed)}");
			return installed;
		}

		var dir = Path.Combine(cacheDir, version);
		if (!File.Exists(Path.Combine(dir, Complete))) {
			var zip = await Download(url, Path.Combine(cacheDir, $"dotnet-{version}.zip"), $".NET 运行时 {version}");
			await using (var s = File.OpenRead(zip)) {
				var actual = Convert.ToHexString(await SHA512.HashDataAsync(s));
				if (!actual.Equals(sha512, StringComparison.OrdinalIgnoreCase)) {
					File.Delete(zip);
					throw new Exception(".NET 运行时下载校验失败，请重试");
				}
			}
			Extract(zip, dir);
			File.Delete(zip);
		}
		return dir;
	}

	/// <summary>Most recently completed install in a cache folder, for offline starts.</summary>
	private static string? Installed(string cacheDir) =>
		Directory.Exists(cacheDir)
			? Directory.GetDirectories(cacheDir)
				.Where(d => File.Exists(Path.Combine(d, Complete)))
				.OrderByDescending(Directory.GetLastWriteTimeUtc)
				.FirstOrDefault()
			: null;

	private static void Extract(string zip, string dir) {
		if (Directory.Exists(dir)) Directory.Delete(dir, true);
		ZipFile.ExtractToDirectory(zip, dir);
		File.WriteAllText(Path.Combine(dir, Complete), DateTime.UtcNow.ToString("O"));
	}

	private static async Task<string> Download(string url, string dest, string label) {
		Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
		var part = dest + ".part";
		for (int attempt = 1; ; attempt++) {
			try {
				await DownloadOnce(url, part, label);
				File.Move(part, dest, true);
				Log.Status($"下载 {label}: 完成");
				return dest;
			} catch (Exception ex) when (attempt < Attempts && ex is HttpRequestException or IOException or TimeoutException) {
				Log.Warn($"下载 {label} 中断（{ex.Message}），{attempt}/{Attempts - 1} 次重试，从断点继续");
				await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
			}
		}
	}

	/// <summary>Appends to <paramref name="part"/>, resuming with a Range request when the server allows it.</summary>
	private static async Task DownloadOnce(string url, string part, string label) {
		long have = File.Exists(part) ? new FileInfo(part).Length : 0;
		using var req = new HttpRequestMessage(HttpMethod.Get, url);
		if (have > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);

		using var connect = new CancellationTokenSource(StallTimeout);
		HttpResponseMessage resp;
		try {
			resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connect.Token);
		} catch (OperationCanceledException) when (connect.IsCancellationRequested) {
			throw new TimeoutException($"连接 {StallTimeout.TotalSeconds:0} 秒没有响应");
		}
		using (resp) {
			if (resp.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) {
				// Stale partial file (e.g. a newer build at the same URL): start over.
				File.Delete(part);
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
						throw new TimeoutException($"{StallTimeout.TotalSeconds:0} 秒没有收到数据");
					}
				}
				if (n == 0) break;
				await dst.WriteAsync(buf.AsMemory(0, n));
				done += n;
				if (DateTime.UtcNow - last > TimeSpan.FromMilliseconds(200)) {
					last = DateTime.UtcNow;
					Log.Status(total > 0 ? $"下载 {label}: {Log.Size(done)} / {Log.Size(total)}" : $"下载 {label}: {Log.Size(done)}");
				}
			}
			if (total > 0 && done < total) throw new IOException($"只收到 {Log.Size(done)} / {Log.Size(total)}");
		}
	}
}
