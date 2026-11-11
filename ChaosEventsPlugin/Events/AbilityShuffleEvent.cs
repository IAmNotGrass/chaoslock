using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Pools every hero's abilities in the match, then hands each player three random
/// abilities and a random ultimate. Originals come back when the event ends.
/// </summary>
/// <remarks>
/// Upgrade bits (ability points spent) follow the slot: a player who had their 2nd ability
/// at level 3 gets their shuffled 2nd ability at level 3, and points spent during the event
/// carry back to the original (with <see cref="ChaosConfig.ShuffleKeepUpgrades"/>).
/// Players who join mid-event keep their own kit.
/// </remarks>
public sealed class AbilityShuffleEvent : ChaosEvent {
	public AbilityShuffleEvent(ChaosConfig config) : base(config) { }

	public override string Id => "ability_shuffle";

	private static readonly Random _rng = new();
	private const int UltSlot = Kits.UltSlot;

	private sealed class Kit {
		public string?[] Original = new string?[4];
		public int[] OriginalBits = new int[4];
		public Stacks.Snapshot?[] OriginalStacks = new Stacks.Snapshot?[4];
		public readonly string?[] Assigned = new string?[4];
		public bool Swapped;
	}

	private readonly Dictionary<int, Kit> _kits = new();

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();

		// 1. The pools: the real kits of the heroes in the match (never a passing form such as
		//    Solomon's ..._trigger), minus excluded heroes, plus configured extras.
		var heroes = pawns.Select(HeroName).OfType<string>().Distinct()
			.Where(h => HeroKits.All.ContainsKey(h) && !Config.KitSwapExcludedHeroes.Contains(h)).ToList();
		var normals = heroes.SelectMany(h => HeroKits.All[h].Abilities.Take(UltSlot))
			.Concat(Config.ShuffleExtraAbilities)
			.Where(n => n.Length > 0 && !Kits.ExcludedAbility(n, Config)).Distinct().ToList();
		var ults = heroes.Select(h => HeroKits.All[h].Abilities[UltSlot])
			.Concat(Config.ShuffleExtraUltimates)
			.Where(n => n.Length > 0 && !Kits.ExcludedAbility(n, Config)).Distinct().ToList();

		// 2. Deal: prefer abilities the player didn't own, never the same one twice in a kit.
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || Kits.Excluded(pawn, Config)) continue;
			var kit = new Kit();
			var own = HeroName(pawn) is { } hero && HeroKits.All.TryGetValue(hero, out var k) ? k.Abilities.ToHashSet() : [];
			var hand = new HashSet<string>();
			for (int i = 0; i < 4; i++) {
				var pool = i == UltSlot ? ults : normals;
				kit.Assigned[i] = Pick(pool, n => !own.Contains(n) && !hand.Contains(n)) ?? Pick(pool, n => !hand.Contains(n));
				if (kit.Assigned[i] is { } picked) hand.Add(picked);
			}
			_kits[slot] = kit;
		}

		// 3. Swap. Anyone mid-channel or with a piece out is retried in Tick.
		Tick(pawns);
	}

	private static string? Pick(List<string> pool, Func<string, bool> filter) {
		var options = pool.Where(filter).ToList();
		return options.Count == 0 ? null : options[_rng.Next(options.Count)];
	}

	private static string? HeroName(CCitadelPlayerPawn pawn) {
		try {
			return pawn.HeroID.ToHeroName();
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || !_kits.TryGetValue(slot, out var kit) || kit.Swapped) continue;
			if (Kits.Busy(pawn)) continue;
			(kit.Original, kit.OriginalBits, kit.OriginalStacks) = Kits.Snapshot(pawn);
			// Only slots they have (an empty one stays empty).
			var target = new string?[4];
			for (int i = 0; i < 4; i++) target[i] = kit.Original[i] == null ? null : kit.Assigned[i];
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
			var bits = Config.ShuffleKeepUpgrades ? Kits.CurrentBits(pawn, kit.OriginalBits) : kit.OriginalBits;
			Kits.Replace(pawn, kit.Original, bits, Id, kit.OriginalStacks);
		}
		_kits.Clear();
	}
}
