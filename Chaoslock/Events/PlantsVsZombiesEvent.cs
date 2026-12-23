using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Plants vs Zombies: one team (picked at random) gets Graves' Grasping Hands and Borrowed Decree,
/// the other McGinnis' Mini Turret and Spectral Wall. Those abilities' cooldowns are fixed:
/// <see cref="ChaosConfig.PvzZombieCooldownSeconds"/> (10 s) for zombies,
/// <see cref="ChaosConfig.PvzTurretCooldownSeconds"/> (0.5 s) for the plants' Mini Turret and
/// <see cref="ChaosConfig.PvzPlantCooldownSeconds"/> (2 s) for their wall. A cooldown something
/// else already made shorter (no_cooldown) is left alone. Originals, points and stacks come back
/// at the end. In a whole-match rule, TeamKits can supply different abilities and
/// cooldown caps. Timed events always use the original two sides.
/// </summary>
public sealed class PlantsVsZombiesEvent : ChaosEvent {
	public PlantsVsZombiesEvent(ChaosConfig config) : base(config) { }

	public override string Id => "plants_zombies";

	private static readonly Random _rng = new();

	// Slots 1-4: null leaves a slot alone.
	private static readonly string?[] Zombies = [null, "ability_necro_zombiewall", null, "ability_necro_gravestone"];
	private static readonly string?[] Plants = ["citadel_ability_shieldedsentry", null, "citadel_ability_fissure_wall", null];
	public static readonly string[] Heroes = ["hero_necro", "hero_forge"];

	private sealed record Side(string?[] Abilities, float[] Cooldowns, bool MaxLevel);
	private sealed record Kit(uint Pawn, Side Side, string?[] Original, int[] Bits, Stacks.Snapshot?[] Stacks);

	private Side[] _sides = [];
	private readonly Dictionary<int, Kit> _kits = new();
	// cooldown end we last set, per ability entity, so each cast is adjusted once
	private readonly Dictionary<uint, float> _shortened = new();
	private static readonly SchemaAccessor<float> _chargeStart = new("CCitadelBaseAbility"u8, "m_flChargeRechargeStart"u8);
	private static readonly SchemaAccessor<float> _chargeEnd = new("CCitadelBaseAbility"u8, "m_flChargeRechargeEnd"u8);
	// charge recharge end we last set, per ability entity (Mini Turret recharges by charge, not cooldown)
	private readonly Dictionary<uint, float> _recharged = new();
	private bool _swapped;
	private bool _hasCooldowns;
	private float _nextCheck;

	public override string? AnnounceDetail => _swapped ? "源祖方是僵尸，隐王方是植物" : "隐王方是僵尸，源祖方是植物";

	internal override bool FrameDue() => _hasCooldowns && GlobalVars.CurTime >= _nextCheck;
	public override bool WantsFrameTick => _hasCooldowns;

	public override bool CanStart() {
		var missing = Heroes.Where(h => !Chaoslock.PrecachedHeroes.Contains(h)).ToList();
		if (missing.Count == 0) return true;
		Console.WriteLine($"[Chaos] {Id}: {string.Join(", ", missing)} not precached on this map; skipped until the next map");
		return false;
	}

	private Side Resolve(TeamKit team) {
		var abilities = new string?[4];
		for (int i = 0; i < 4; i++) {
			var hero = team.Slots[i];
			if (string.IsNullOrEmpty(hero)) continue;
			// A config reload can reference heroes that were not loaded on this map.
			if (!HeroKits.All.TryGetValue(hero, out var kit) || Config.KitSwapExcludedHeroes.Contains(hero)
				|| !Chaoslock.PrecachedHeroes.Contains(hero)) {
				Console.WriteLine($"[Chaos] {Id}: {hero} unavailable, slot {i + 1} keeps its original ability");
				continue;
			}
			abilities[i] = kit.Abilities[i];
		}
		return new Side(abilities, team.Cooldowns, false);
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();
		_shortened.Clear();
		_recharged.Clear();
		if (WholeMatch && Config.TeamKits is [var first, var second]) {
			_sides = [Resolve(first), Resolve(second)];
			_swapped = false;
		} else {
			_sides = [
				new Side(Zombies, [0, Config.PvzZombieCooldownSeconds, 0, Config.PvzZombieCooldownSeconds], true),
				new Side(Plants, [Config.PvzTurretCooldownSeconds, 0, Config.PvzPlantCooldownSeconds, 0], true),
			];
			_swapped = _rng.Next(2) == 1;
		}
		if (_swapped) Array.Reverse(_sides);
		_hasCooldowns = _sides.Any(side => side.Cooldowns.Any(v => v > 0));
		_nextCheck = 0f;
		Tick(pawns);
	}

	private Side? TargetFor(CCitadelPlayerPawn pawn) => pawn.TeamNum switch {
		2 => _sides[0], 3 => _sides[1], _ => null,
	};

	// Late joiners use the assignment drawn at the start, even when the teams have been swapped.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || TargetFor(pawn) is not { } side) continue;
			if (_kits.TryGetValue(slot, out var previous)) {
				if (previous.Pawn == pawn.EntityHandle) {
					if (previous.Side == side || Kits.Busy(pawn)) continue;
					// A player moved to the other team. Undo the first kit before applying the next.
					Restore(pawn, previous);
				}
				_kits.Remove(slot);
			}
			if (side.Abilities.All(a => a == null) || Kits.Excluded(pawn, Config) || Kits.Busy(pawn)) continue;
			var (names, bits, stacks) = Kits.Snapshot(pawn);
			var apply = new string?[4];
			var eventBits = bits.ToArray();
			for (int i = 0; i < 4; i++) {
				if (names[i] == null || side.Abilities[i] == null) {
					names[i] = null; // Never restore an untouched slot, including its upgrade points.
					continue;
				}
				apply[i] = side.Abilities[i];
				if (side.MaxLevel) eventBits[i] = Kits.FullyUpgraded;
			}
			_kits[slot] = new Kit(pawn.EntityHandle, side, names, bits, stacks);
			Kits.Replace(pawn, apply, eventBits, Id);
		}
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + 0.1f;
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || TargetFor(pawn) is not { } side || Kits.Excluded(pawn, Config)) continue;
			bool applied = _kits.TryGetValue(slot, out var kit) && kit.Pawn == pawn.EntityHandle && kit.Side == side;
			for (int i = 0; i < 4; i++) {
				float cooldown = side.Cooldowns[i];
				// A cap on a retained slot requires no kit replacement or upgrade snapshot.
				if (cooldown <= 0 || (side.Abilities[i] != null && !applied)) continue;
				if (pawn.AbilityComponent.GetAbilityBySlot(Kits.Slots[i]) is not { IsValid: true } a
					|| (side.Abilities[i] != null && a.AbilityName != side.Abilities[i])) continue;
				Fix(a.EntityHandle, a.CooldownStart, a.CooldownEnd, cooldown, now, _shortened, v => a.CooldownEnd = v);
				Fix(a.EntityHandle, _chargeStart.Get(a.Handle), _chargeEnd.Get(a.Handle), cooldown, now, _recharged, v => _chargeEnd.Set(a.Handle, v));
			}
		}
	}

	/// <summary>
	/// Sets a running timer (cooldown or charge recharge) to end <paramref name="length"/> after it
	/// started, once per run. One already ending sooner is left alone: no_cooldown caps them too,
	/// and the two kept moving the same timer back and forth.
	/// </summary>
	private static void Fix(uint entity, float start, float end, float length, float now, Dictionary<uint, float> done, Action<float> set) {
		if (end <= now || end <= start) return;
		if (done.TryGetValue(entity, out var last) && Math.Abs(last - end) < 0.01f) return;
		float fixedEnd = start + length;
		if (fixedEnd < end) set(fixedEnd);
		done[entity] = Math.Min(fixedEnd, end);
	}

	public override void OnPlayerLeft(int slot) => _kits.Remove(slot);

	private void Restore(CCitadelPlayerPawn pawn, Kit kit) {
		var bits = kit.Side.MaxLevel ? kit.Bits : Kits.CurrentBits(pawn, kit.Bits);
		Kits.Replace(pawn, kit.Original, bits, Id, kit.Stacks);
	}

	public override void End() {
		foreach (var (slot, kit) in _kits) {
			var pawn = PawnOf(slot);
			if (pawn != null && pawn.IsValid && pawn.EntityHandle == kit.Pawn) Restore(pawn, kit);
		}
		_sides = [];
		_hasCooldowns = false;
		_kits.Clear();
		_shortened.Clear();
		_recharged.Clear();
	}
}
