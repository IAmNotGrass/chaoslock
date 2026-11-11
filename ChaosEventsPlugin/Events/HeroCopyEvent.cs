using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone plays with one hero's four abilities for the event, possibly a hero nobody picked.
/// Points spent stay with the slot, both ways, like the ability shuffle.
/// </summary>
/// <remarks>
/// A hero nobody plays only works if its resources were precached for the map, so the candidates
/// are the heroes in the match plus a few picked at random and precached at map start
/// (<see cref="ChaosConfig.HeroCopyPrecacheCount"/>).
/// </remarks>
public sealed class HeroCopyEvent : ChaosEvent {
	public HeroCopyEvent(ChaosConfig config) : base(config) { }

	public override string Id => "hero_copy";

	private static readonly Random _rng = new();

	private sealed class Kit {
		public required string?[] Original;
		public required int[] OriginalBits;
		public required Stacks.Snapshot?[] OriginalStacks;
		public bool Swapped;
	}

	private readonly Dictionary<int, Kit> _kits = new();
	private string? _hero;
	private string[] _abilities = [];

	public override string? AnnounceDetail => _hero == null ? null : HeroDisplay(_hero);

	public override bool CanStart() => Candidates(Players.GetAllPawns().ToList()).Count > 0;

	private List<string> Candidates(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		var inMatch = pawns.Select(HeroName).OfType<string>();
		return ChaosEventsPlugin.PrecachedHeroes.Concat(inMatch).Distinct()
			.Where(h => HeroKits.All.ContainsKey(h) && !Config.KitSwapExcludedHeroes.Contains(h)).ToList();
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();
		var candidates = Candidates(pawns);
		_hero = candidates[_rng.Next(candidates.Count)];
		_abilities = HeroKits.All[_hero].Abilities;
		Console.WriteLine($"[Chaos] hero_copy: everyone plays {_hero} ({string.Join(", ", _abilities)})");
		Tick(pawns);
	}

	// Late joiners get the kit too; anyone mid-channel is retried on the next tick.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || HeroName(pawn) == _hero || Kits.Excluded(pawn, Config)) continue;
			if (_kits.TryGetValue(slot, out var done) && done.Swapped) continue;
			if (Kits.Busy(pawn)) continue;
			var (names, bits, stacks) = Kits.Snapshot(pawn);
			var kit = _kits[slot] = new Kit { Original = names, OriginalBits = bits, OriginalStacks = stacks };
			// Only the slots they have; the ultimate stays locked if they hadn't unlocked theirs.
			var target = new string?[4];
			for (int i = 0; i < 4; i++) target[i] = kit.Original[i] == null ? null : _abilities[i];
			Kits.Replace(pawn, target, kit.OriginalBits, Id);
			kit.Swapped = true;
		}
	}

	public override void OnPlayerLeft(int slot) => _kits.Remove(slot);

	public override void End() {
		foreach (var (slot, kit) in _kits) {
			if (!kit.Swapped) continue;
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			Kits.Replace(pawn, kit.Original, Kits.CurrentBits(pawn, kit.OriginalBits), Id, kit.OriginalStacks);
		}
		_kits.Clear();
		_hero = null;
	}

	private static string? HeroName(CCitadelPlayerPawn pawn) {
		try {
			return pawn.HeroID.ToHeroName();
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	private static string HeroDisplay(string hero) => HeroKits.All.TryGetValue(hero, out var kit) ? kit.Name : hero;
}
