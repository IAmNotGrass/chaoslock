using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ChaosServer;

/// <summary>Fetches the two things a Deadworks server needs besides the game: Deadworks and a .NET 10 runtime.</summary>
static class Downloads {
	private static readonly HttpClient Http = CreateClient();

	private static HttpClient CreateClient() {
		var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
		http.DefaultRequestHeaders.UserAgent.ParseAdd("deadlock-chaos-server/0.1");
		return http;
	}

	private const string DeadworksLatest = "https://api.github.com/repos/Deadworks-net/deadworks/releases/latest";
	private const string DotnetMetadata = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json";
	private const string Complete = ".complete";

	/// <summary>Latest Deadworks release extracted under <paramref name="cacheDir"/>; returns (tag, dir).</summary>
	public static async Task<(string Tag, string Dir)> EnsureDeadworks(string cacheDir) {
		string tag, url;
		try {
			var json = JsonNode.Parse(await Http.GetStringAsync(DeadworksLatest))!;
			tag = (string)json["tag_name"]!;
			url = json["assets"]!.AsArray()
				.Select(a => (string)a!["browser_download_url"]!)
				.First(u => u.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
		} catch (Exception ex) {
			var installed = Installed(cacheDir);
			if (installed == null) throw new Exception($"无法获取 Deadworks 最新版本: {ex.Message}");
			Ui.Warn($"无法检查 Deadworks 更新（{ex.Message}），使用已下载的 {Path.GetFileName(installed)}");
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
			var meta = JsonNode.Parse(await Http.GetStringAsync(DotnetMetadata))!;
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
			Ui.Warn($"无法检查 .NET 更新（{ex.Message}），使用已下载的 {Path.GetFileName(installed)}");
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
		using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
		resp.EnsureSuccessStatusCode();
		long total = resp.Content.Headers.ContentLength ?? 0;
		await using var src = await resp.Content.ReadAsStreamAsync();
		await using (var dst = File.Create(dest)) {
			var buf = new byte[1 << 16];
			long done = 0;
			int n;
			var last = DateTime.MinValue;
			while ((n = await src.ReadAsync(buf)) > 0) {
				await dst.WriteAsync(buf.AsMemory(0, n));
				done += n;
				if (DateTime.UtcNow - last > TimeSpan.FromMilliseconds(200)) {
					last = DateTime.UtcNow;
					Ui.Progress(total > 0 ? $"下载 {label}: {Ui.Size(done)} / {Ui.Size(total)}" : $"下载 {label}: {Ui.Size(done)}");
				}
			}
		}
		Ui.Progress($"下载 {label}: 完成");
		Ui.EndProgress();
		return dest;
	}
}
