namespace Chaoslock;

// Steam identities survive changelevel. Never treat a reused player slot as a ready player.
internal sealed class ReadyCheck {
	private readonly HashSet<ulong> _ready = [];
	public float? StartAt { get; private set; }
	public bool IsReady(ulong id) => _ready.Contains(id);
	public void Ready(ulong id) { if (id != 0) _ready.Add(id); }
	public void Leave(ulong id) { _ready.Remove(id); StartAt = null; }
	public void Reset() {
		_ready.Clear();
		_views.Clear();
		_revision = 0;
		StartAt = null;
		_lastPicks = [];
		CurrentSubtitle = null;
	}

	// A connection blocks launch immediately, but belongs in the displayed roster
	// only once a hero has been selected. Players are supplied in slot order.
	private (ulong Id, int Hero)[] _lastPicks = [];
	public string? CurrentSubtitle { get; private set; }
	public enum Change { None, First, Replace }

	// Update the roster immediately, but keep the selecting player's first
	// display clear of the client's level-up and power-increase animations.
	private readonly record struct View(int Hero, uint Pawn, bool Alive, float After, long Sent, float Expires);
	private readonly Dictionary<ulong, View> _views = new();
	public const float NoticeDuration = 3600f;
	private long _revision;
	public void Disconnect(ulong id) {
		Leave(id);
		_views.Remove(id);
	}

	// A view belongs to a live pawn on a fully connected client. Neither a
	// reconnect nor a new life necessarily changes the Steam ID or hero.
	public void ResetView(ulong id) => _views.Remove(id);

	public Change Delivery(ulong id, int hero, float now, uint pawn = 0, bool alive = true, bool leveled = false) {
		if (id == 0 || hero <= 0 || _revision == 0) return Change.None;
		_views.TryGetValue(id, out var view);
		if (!alive && CurrentSubtitle != null) {
			_views[id] = view with { Alive = false };
			return Change.None;
		}
		bool newHero = view.Hero != hero;
		if (newHero || view.Pawn != pawn || (!view.Alive && alive) || leveled) {
			// A dead player's HUD can be cleared even when respawning on the same pawn.
			float after = newHero || leveled ? now + 7f : Math.Max(view.After, now + 1f);
			view = new View(hero, pawn, alive, after, 0, 0);
			_views[id] = view;
		}
		if (CurrentSubtitle != null && now < view.After) return Change.None;
		if (view.Sent == _revision && now < view.Expires) return Change.None;
		_views[id] = view with { Sent = _revision, Expires = now + NoticeDuration };
		return view.Sent == 0 ? Change.First : Change.Replace;
	}

	public Change UpdateSubtitle(IEnumerable<(ulong Id, string Name, int Hero)> players) {
		var selected = players.Where(p => p.Id != 0 && p.Hero > 0).ToArray();
		var picks = selected.Select(p => (p.Id, p.Hero)).ToArray();
		bool hadPlayers = _lastPicks.Length > 0;
		if (picks.Length == 0) {
			_lastPicks = [];
			CurrentSubtitle = null;
			return Change.None;
		}

		string? text = null;
		if (!StartAt.HasValue) {
			var names = selected.Where(p => !IsReady(p.Id)).Select(p => System.Net.WebUtility.HtmlEncode(
				string.Join(" ", p.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))).ToArray();
			string status = names.Length == 0 ? "等待其他玩家选角" : $"未准备　{string.Join("、", names)}";
			text = $"等待阶段　聊天输入 .r 准备<br>{status}";
		}
		if (CurrentSubtitle == text && _lastPicks.SequenceEqual(picks)) return Change.None;
		_lastPicks = picks;
		CurrentSubtitle = text;
		_revision++;
		return hadPlayers ? Change.Replace : Change.First;
	}

	public bool Update(float now, IReadOnlyCollection<ulong> players, bool blocked) {
		if (blocked || players.Count == 0 || !players.All(IsReady)) {
			StartAt = null;
			return false;
		}
		StartAt ??= now + 3;
		return now >= StartAt;
	}

	public static string Command(string text) => text.Trim().ToLowerInvariant().Replace('。', '.').Replace('．', '.') switch {
		".r" or ".ready" or ".准备" => "ready",
		".unready" or ".取消" => "cancel",
		".list" => "roster",
		".黄" or ".amber" => "amber",
		".蓝" or ".sapphire" => "sapphire",
		_ => "",
	};
}
