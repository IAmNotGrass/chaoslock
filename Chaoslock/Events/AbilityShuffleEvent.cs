using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Pools every hero's abilities in the match by slot, then hands each player a random ability 1
/// from the heroes' ability 1s, ability 2 from their ability 2s, and so on (the ultimate from the
/// ultimates). Originals come back when the event ends.
/// </summary>
/// <remarks>
/// Upgrades come with the ability (<see cref="ChaosConfig.ShuffleDonorUpgrades"/>): a dealt
/// ability is upgraded the way the player whose hero owns it had upgraded it when the event
/// started, while whether the slot is unlocked stays the receiver's own. Abilities nobody in
/// the match owns (configured extras) take the receiver's upgrades for that slot. With the
/// option off, upgrades follow the slot. Upgrades bought during the event go onto the
/// original ability at the end (<see cref="ChaosConfig.ShuffleKeepUpgrades"/>).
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
		// the upgrade bits each slot was given, to tell what was bought during the event
		public int[] Given = new int[4];
		public bool Swapped;
	}

	private readonly Dictionary<int, Kit> _kits = new();
	// ability name -> how its owner had upgraded it when the event started
	private readonly Dictionary<string, int> _donorBits = new();

	// Optional abilities from hand-written configs can belong to heroes nobody selected.
	internal static string? ExtraOwner(string ability) {
		foreach (var (hero, kit) in HeroKits.All)
			if (kit.Abilities.Contains(ability)) return hero;
		return null;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();
		_donorBits.Clear();
		// 0. Everyone's upgrades, before anyone's kit changes.
		foreach (var pawn in pawns) {
			var (names, bits, _) = Kits.Snapshot(pawn);
			for (int i = 0; i < 4; i++)
				if (names[i] is { } name) _donorBits.TryAdd(name, bits[i]);
		}

		// 1. The pools: the real kits of the heroes in the match (never a passing form such as
		//    Solomon's ..._trigger), minus excluded heroes, plus configured extras.
		var heroes = pawns.Select(HeroName).OfType<string>().Distinct()
			.Where(h => HeroKits.All.ContainsKey(h) && !Config.KitSwapExcludedHeroes.Contains(h)).ToList();
		// One pool per slot: ability 1 only ever gets another hero's ability 1, and so on.
		// Extra abilities (no hero slot of their own) can turn up in any of slots 1-3.
		var pools = new List<string>[4];
		for (int i = 0; i < 4; i++) {
			var extras = i == UltSlot ? Config.ShuffleExtraUltimates : Config.ShuffleExtraAbilities;
			// Reloading config cannot add resources to a live map.
			var safe = extras.Where(n => ExtraOwner(n) is not string owner || heroes.Contains(owner) || Chaoslock.PrecachedHeroes.Contains(owner));
			pools[i] = heroes.Select(h => HeroKits.All[h].Abilities[i]).Concat(safe)
				.Where(n => n.Length > 0 && !Kits.ExcludedAbility(n, Config)).Distinct().ToList();
		}

		// 2. Deal: prefer abilities the player didn't own, never the same one twice in a kit.
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || Kits.Excluded(pawn, Config)) continue;
			var kit = new Kit();
			var own = HeroName(pawn) is { } hero && HeroKits.All.TryGetValue(hero, out var k) ? k.Abilities.ToHashSet() : [];
			var hand = new HashSet<string>();
			for (int i = 0; i < 4; i++) {
				var pool = pools[i];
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
			for (int i = 0; i < 4; i++) {
				target[i] = kit.Original[i] == null ? null : kit.Assigned[i];
				int own = kit.OriginalBits[i];
				// The donor's upgrades (bits 1-3) when they're at least as many as the receiver's own
				// in this slot (an owner who never upgraded it, a bot, would hand out level 0), and
				// always the receiver's own unlock (bit 0).
				int Upgrades(int bits) => System.Numerics.BitOperations.PopCount((uint)(bits & ~1));
				kit.Given[i] = Config.ShuffleDonorUpgrades && target[i] is { } name && _donorBits.TryGetValue(name, out var donor) && Upgrades(donor) >= Upgrades(own)
					? (donor & ~1) | (own & 1)
					: own;
			}
			Kits.Replace(pawn, target, kit.Given, Id);
			kit.Swapped = true;
		}
	}

	public override void OnPlayerLeft(int slot) => _kits.Remove(slot);

	public override void End() {
		foreach (var (slot, kit) in _kits) {
			if (!kit.Swapped) continue;
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			// Own upgrades back, plus whatever was bought during the event (bits not given at the start).
			var bits = kit.OriginalBits.ToArray();
			if (Config.ShuffleKeepUpgrades) {
				var now = Kits.CurrentBits(pawn, kit.Given);
				for (int i = 0; i < 4; i++) bits[i] |= now[i] & ~kit.Given[i];
			}
			Kits.Replace(pawn, kit.Original, bits, Id, kit.OriginalStacks);
		}
		_kits.Clear();
	}
}
