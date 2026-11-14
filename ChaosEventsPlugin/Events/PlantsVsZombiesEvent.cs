using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Plants vs Zombies: one team (picked at random) gets Graves' Grasping Hands and Borrowed Decree,
/// the other McGinnis' Mini Turret and Spectral Wall. Those abilities' cooldowns are fixed:
/// <see cref="ChaosConfig.PvzZombieCooldownSeconds"/> (10 s) for zombies,
/// <see cref="ChaosConfig.PvzTurretCooldownSeconds"/> (0.5 s) for the plants' Mini Turret and
/// <see cref="ChaosConfig.PvzPlantCooldownSeconds"/> (2 s) for their wall. A cooldown something
/// else already made shorter (no_cooldown) is left alone. Originals, points and stacks come back
/// at the end.
/// </summary>
public sealed class PlantsVsZombiesEvent : ChaosEvent {
	public PlantsVsZombiesEvent(ChaosConfig config) : base(config) { }

	public override string Id => "plants_zombies";

	private static readonly Random _rng = new();

	// Slots 1-4: null leaves a slot alone.
	private static readonly string?[] Zombies = [null, "ability_necro_zombiewall", null, "ability_necro_gravestone"];
	private static readonly string?[] Plants = ["citadel_ability_shieldedsentry", null, "citadel_ability_fissure_wall", null];
	public static readonly string[] Heroes = ["hero_necro", "hero_forge"];

	private sealed class Kit {
		public required string?[] Original;
		public required int[] Bits;
		public required Stacks.Snapshot?[] Stacks;
	}

	private readonly Dictionary<int, Kit> _kits = new();
	// cooldown end we last set, per ability entity, so each cast is adjusted once
	private readonly Dictionary<uint, float> _shortened = new();
	private static readonly SchemaAccessor<float> _chargeStart = new("CCitadelBaseAbility"u8, "m_flChargeRechargeStart"u8);
	private static readonly SchemaAccessor<float> _chargeEnd = new("CCitadelBaseAbility"u8, "m_flChargeRechargeEnd"u8);
	// charge recharge end we last set, per ability entity (Mini Turret recharges by charge, not cooldown)
	private readonly Dictionary<uint, float> _recharged = new();
	private int _zombieTeam;
	private float _nextCheck;

	public override string? AnnounceDetail => _zombieTeam == 2 ? "琥珀队是僵尸，蓝宝石队是植物" : "蓝宝石队是僵尸，琥珀队是植物";

	public override bool WantsFrameTick => true;

	public override bool CanStart() {
		var missing = Heroes.Where(h => !ChaosEventsPlugin.PrecachedHeroes.Contains(h)).ToList();
		if (missing.Count == 0) return true;
		Console.WriteLine($"[Chaos] {Id}: {string.Join(", ", missing)} not precached on this map; skipped until the next map");
		return false;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_kits.Clear();
		_shortened.Clear();
		_recharged.Clear();
		_zombieTeam = _rng.Next(2) == 0 ? 2 : 3;
		_nextCheck = 0f;
		Tick(pawns);
	}

	private string?[]? TargetFor(CCitadelPlayerPawn pawn) =>
		pawn.TeamNum == _zombieTeam ? Zombies : pawn.TeamNum is 2 or 3 ? Plants : null;

	// Late joiners are converted on the next tick; busy players (channeling, piece out) wait.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || _kits.ContainsKey(slot) || Kits.Excluded(pawn, Config) || Kits.Busy(pawn)) continue;
			if (TargetFor(pawn) is not { } target) continue;
			var (names, bits, stacks) = Kits.Snapshot(pawn);
			// Only the slots this side changes, and only ones the player has.
			var apply = new string?[4];
			for (int i = 0; i < 4; i++) apply[i] = names[i] == null ? null : target[i];
			_kits[slot] = new Kit { Original = names, Bits = bits, Stacks = stacks };
			// The handed-out abilities come fully upgraded for the event.
			var eventBits = bits.ToArray();
			for (int i = 0; i < 4; i++) if (apply[i] != null) eventBits[i] = Kits.FullyUpgraded;
			Kits.Replace(pawn, apply, eventBits, Id);
		}
	}

	/// <summary>Sets each fresh cooldown of the handed-out abilities to the side's fixed length, once per cast.</summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + 0.1f;
		foreach (var pawn in pawns) {
			if (!_kits.ContainsKey(SlotOf(pawn)) || TargetFor(pawn) is not { } target) continue;
			for (int i = 0; i < 4; i++) {
				if (target[i] == null || pawn.AbilityComponent.GetAbilityBySlot(Kits.Slots[i]) is not { IsValid: true } a) continue;
				float cooldown = target == Zombies ? Config.PvzZombieCooldownSeconds
					: i == 0 ? Config.PvzTurretCooldownSeconds : Config.PvzPlantCooldownSeconds;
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

	public override void End() {
		foreach (var (slot, kit) in _kits) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			// Only put back the slots this event changed.
			var target = TargetFor(pawn) ?? new string?[4];
			var names = new string?[4];
			for (int i = 0; i < 4; i++) names[i] = target[i] == null ? null : kit.Original[i];
			// Back at the level they had before (the event's abilities were maxed, nothing to carry over).
			Kits.Replace(pawn, names, kit.Bits, Id, kit.Stacks);
		}
		_kits.Clear();
		_shortened.Clear();
		_recharged.Clear();
	}
}
