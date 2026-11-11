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
	private static readonly EAbilitySlot[] _slots = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	private const int UltSlot = 3;

	private sealed class Kit {
		public readonly string?[] Original = new string?[4];
		public readonly int[] OriginalBits = new int[4];
		public readonly string?[] Assigned = new string?[4];
		public bool Swapped;
	}

	private readonly Dictionary<int, Kit> _kits = new();

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();

		// 1. Snapshot everyone's kit.
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			var kit = new Kit();
			for (int i = 0; i < 4; i++) {
				var ability = pawn.AbilityComponent.GetAbilityBySlot(_slots[i]);
				if (ability == null || !ability.IsValid) continue;
				kit.Original[i] = ability.AbilityName;
				kit.OriginalBits[i] = ability.UpgradeBits;
			}
			_kits[slot] = kit;
		}

		// 2. Build the pools.
		var normals = _kits.Values.SelectMany(k => k.Original.Take(UltSlot))
			.Concat(Config.ShuffleExtraAbilities)
			.OfType<string>().Where(n => n.Length > 0).Distinct().ToList();
		var ults = _kits.Values.Select(k => k.Original[UltSlot])
			.Concat(Config.ShuffleExtraUltimates)
			.OfType<string>().Where(n => n.Length > 0).Distinct().ToList();

		// 3. Deal: prefer abilities the player didn't own, never the same one twice in a kit.
		foreach (var kit in _kits.Values) {
			var own = kit.Original.ToHashSet();
			var hand = new HashSet<string>();
			for (int i = 0; i < 4; i++) {
				if (kit.Original[i] == null) continue;
				var pool = i == UltSlot ? ults : normals;
				kit.Assigned[i] = Pick(pool, n => !own.Contains(n) && !hand.Contains(n))
					?? Pick(pool, n => !hand.Contains(n))
					?? kit.Original[i];
				hand.Add(kit.Assigned[i]!);
			}
		}

		// 4. Swap. Pawns mid-channel are retried in Tick so we don't yank an ultimate out
		//    from under its owner.
		Tick(pawns);
	}

	private static string? Pick(List<string> pool, Func<string, bool> filter) {
		var options = pool.Where(filter).ToList();
		return options.Count == 0 ? null : options[_rng.Next(options.Count)];
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || !_kits.TryGetValue(slot, out var kit) || kit.Swapped) continue;
			if (IsChanneling(pawn)) continue;
			ReplaceKit(pawn, kit.Assigned, kit.OriginalBits);
			kit.Swapped = true;
		}
	}

	public override void OnPlayerLeft(int slot) => _kits.Remove(slot);

	public override void End() {
		foreach (var (slot, kit) in _kits) {
			if (!kit.Swapped) continue;
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;

			var bits = kit.OriginalBits;
			if (Config.ShuffleKeepUpgrades) {
				bits = new int[4];
				for (int i = 0; i < 4; i++)
					bits[i] = pawn.AbilityComponent.GetAbilityBySlot(_slots[i])?.UpgradeBits ?? kit.OriginalBits[i];
			}
			ReplaceKit(pawn, kit.Original, bits);
		}
		_kits.Clear();
	}

	private static bool IsChanneling(CCitadelPlayerPawn pawn) =>
		_slots.Any(s => pawn.AbilityComponent.GetAbilityBySlot(s) is { IsValid: true, IsChanneling: true });

	private static void ReplaceKit(CCitadelPlayerPawn pawn, string?[] names, int[] bits) {
		for (int i = 0; i < 4; i++) {
			var name = names[i];
			if (name == null) continue;

			var current = pawn.AbilityComponent.GetAbilityBySlot(_slots[i]);
			if (current != null && current.IsValid) {
				if (current.AbilityName == name) {
					current.UpgradeBits = bits[i];
					continue;
				}
				pawn.RemoveAbility(current);
			}

			if (pawn.AddAbility(name, (ushort)_slots[i]) == null) {
				Console.WriteLine($"[Chaos] ability_shuffle: AddAbility(\"{name}\", {_slots[i]}) failed on {pawn.Controller?.PlayerName}");
				continue;
			}
			var added = pawn.AbilityComponent.GetAbilityBySlot(_slots[i]);
			if (added != null && added.IsValid)
				added.UpgradeBits = bits[i];
		}
	}
}
