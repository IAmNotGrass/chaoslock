using SkiaSharp;
using ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

namespace ChaoslockServer;

/// <summary>
/// Pictures from the player's own Deadlock install (item icons, hero portraits) for the UI, read
/// out of game/citadel/pak01_dir.vpk and turned into PNG when the page asks for them
/// (game-image/&lt;path in the pak&gt;). Nothing of the game ships with Chaoslock.
/// </summary>
sealed class GameImages : IDisposable {
	private readonly Func<string?> _deadlockDir;
	private readonly Dictionary<string, byte[]?> _cache = new(StringComparer.Ordinal);
	private Package? _pak;
	private string? _pakPath;
	private DateTime _lastUse;
	private readonly System.Threading.Timer _closer;

	public GameImages(Func<string?> deadlockDir) {
		_deadlockDir = deadlockDir;
		// The pak stays open only while pictures are being asked for, so Steam can update the game.
		_closer = new System.Threading.Timer(_ => { lock (_cache) if (DateTime.UtcNow - _lastUse > TimeSpan.FromSeconds(20)) Close(); }, null, 10_000, 10_000);
	}

	/// <summary>A PNG for <paramref name="path"/>, or null when there's no such picture (or no game).</summary>
	public byte[]? Png(string path) {
		// Only the UI's pictures, nothing else from the game files.
		if (!path.StartsWith("panorama/images/", StringComparison.Ordinal) || !path.EndsWith(".vtex_c", StringComparison.Ordinal) || path.Contains("..", StringComparison.Ordinal))
			return null;
		lock (_cache) {
			if (_cache.TryGetValue(path, out var cached)) return cached;
			_lastUse = DateTime.UtcNow;
			byte[]? png = null;
			try {
				// No game found (yet): don't remember that, the folder may be set later.
				if (Open() is not { } pak) return null;
				if (pak.FindEntry(path) is { } entry) {
					pak.ReadEntry(entry, out byte[] data);
					using var resource = new Resource();
					resource.Read(new MemoryStream(data));
					using var bitmap = ((Texture)resource.DataBlock!).GenerateBitmap();
					using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
					png = encoded.ToArray();
				}
			} catch (Exception ex) {
				Log.Warn($"读取游戏图片 {path} 失败：{ex.Message}");
			}
			_cache[path] = png;
			return png;
		}
	}

	private Package? Open() {
		var dir = _deadlockDir();
		if (dir == null) return null;
		var path = Path.Combine(dir, "game", "citadel", "pak01_dir.vpk");
		if (_pak != null && _pakPath == path) return _pak;
		Close();
		if (!File.Exists(path)) return null;
		_pak = new Package();
		_pak.Read(path);
		_pakPath = path;
		return _pak;
	}

	private void Close() {
		_pak?.Dispose();
		_pak = null;
		_pakPath = null;
	}

	public void Dispose() {
		_closer.Dispose();
		lock (_cache) Close();
	}
}
