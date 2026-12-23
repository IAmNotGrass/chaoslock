using System.Numerics;
using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>Scale each team directly, with the mode's configured stat bonuses kept separate.</summary>
public sealed class GiantsVsTinyEvent : ChaosEvent {
	public GiantsVsTinyEvent(ChaosConfig config) : base(config) { }
	public override string Id => "giants_tiny";

	// The stock Colossus active spawns its own aura, shield particle and status FX
	// even when both slow values are zero. These hidden modifiers provide the same
	// armor and melee properties without casting the item or editing shared VData.
	private const string Armor = "upgrade_ability_power_shard/modifier_intrinsic_base";
	private const string Melee = "citadel_ability_healing_slash/healing_slash_buff_modifier";
	private const string Passive = "upgrade_colossus/modifier_colossus_intrinsic";
	// This is the leaf's full runtime name. Applying it does not instantiate its parents.
	private const string Slow = "upgrade_colossus/modifier_colossus_active/modifier_colossus_active_aura/modifier_slow_base";
	private const string MoveSpeed = "upgrade_cardio_calibrator/modifier_intrinsic_base";
	private const string FireRate = "upgrade_rapid_rounds/modifier_intrinsic_base";
	private static readonly SchemaAccessor<int> Serial = new("CBaseModifier"u8, "m_nSerialNumber"u8);
	private sealed class Applied(uint entity, int team) {
		public readonly uint Entity = entity;
		public readonly int Team = team;
		public float? OriginalScale;
		public readonly List<(nint Handle, int Serial)> Mods = [];
	}

	private readonly Dictionary<int, Applied> _applied = new();
	private readonly HashSet<string> _warned = new();
	private int _giantTeam;
	private float _nextSlow;
	public override string? AnnounceDetail => _giantTeam == 2 ? "隐王方变成巨人，源祖方变成小人" : "源祖方变成巨人，隐王方变成小人";

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_giantTeam = Random.Shared.Next(2) + 2;
		_nextSlow = 0;
		Tick(pawns);
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			if (_applied.TryGetValue(slot, out var old)) {
				if (pawn.IsAlive && old.Entity == pawn.EntityHandle && old.Team == pawn.TeamNum) continue;
				Remove(slot);
			}
			if (!pawn.IsAlive || pawn.TeamNum is not (2 or 3)) continue;
			var state = _applied[slot] = new Applied(pawn.EntityHandle, pawn.TeamNum);
			Apply(pawn, state);
		}
	}

	private void Apply(CCitadelPlayerPawn pawn, Applied state) {
		float duration = EffectSeconds;
		using var kv = new KeyValues3();
		kv.SetFloat("duration", duration);
		void Add(string name, Dictionary<string, float> values) {
			var mod = pawn.AddModifier(name, values, kv, caster: pawn);
			if (mod == null) {
				if (_warned.Add(name)) Console.WriteLine($"[Chaos] {Id}: AddModifier({name}) failed");
				return;
			}
			state.Mods.Add((mod.Handle, Serial.Get(mod.Handle)));
		}

		state.OriginalScale = pawn.BodyComponent?.SceneNode?.Scale ?? 1f;
		if (state.Team == _giantTeam) {
			var v = Config.GiantValues;
			pawn.SetScale(state.OriginalScale.Value * Math.Clamp(v.GetValueOrDefault("ModelScaleGrowth", 1.4f), 1f, 3f));
			Add(Armor, new() {
				["BulletResist"] = v.GetValueOrDefault("BuffBulletResist"),
				["TechResist"] = v.GetValueOrDefault("BuffTechResist"),
			});
			Add(Melee, new() { ["BuffMeleeDamage"] = v.GetValueOrDefault("BonusMeleeDamagePercent") });
			float hp = v.GetValueOrDefault("BonusBaseHealth"), damage = v.GetValueOrDefault("BaseAttackDamagePercent");
			if (hp > 0 || damage > 0)
				Add(Passive, new() { ["BonusBaseHealth"] = hp, ["BaseAttackDamagePercent"] = damage });
		} else {
			var v = Config.TinyValues;
			pawn.SetScale(state.OriginalScale.Value * Math.Clamp(v.GetValueOrDefault("ModelScaleGrowth", 0.35f), 0.1f, 1f));
			float speed = v.GetValueOrDefault("BonusMoveSpeed"), rate = v.GetValueOrDefault("BonusFireRate");
			if (speed != 0) Add(MoveSpeed, new() {
				["BonusMoveSpeed"] = speed, ["OutOfCombatHealthRegen"] = 0, ["SlowResistancePercent"] = 0
			});
			if (rate != 0) Add(FireRate, new() { ["BonusFireRate"] = rate });
		}
		Console.WriteLine($"[Chaos] {Id}: slot={SlotOf(pawn)} giant={state.Team == _giantTeam} duration={duration:F2}s mods={state.Mods.Count}");
	}

	// Hosts can opt into proximity slows. Apply the hidden debuff directly,
	// without creating the visible aura. Multiple giants never stack the slow.
	internal override bool FrameDue() => WantsFrameTick && GlobalVars.CurTime >= _nextSlow;
	public override bool WantsFrameTick => Config.GiantValues.GetValueOrDefault("SlowPercent") != 0
		|| Config.GiantValues.GetValueOrDefault("GroundDashReductionPercent") != 0;

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (GlobalVars.CurTime < _nextSlow) return;
		_nextSlow = GlobalVars.CurTime + 0.25f;
		var giants = pawns.Where(p => p.IsAlive && p.TeamNum == _giantTeam).ToArray();
		if (giants.Length == 0) return;
		const float radius = 14f * 39.37f;
		var values = new Dictionary<string, float> {
			["SlowPercent"] = Config.GiantValues.GetValueOrDefault("SlowPercent"),
			["GroundDashReductionPercent"] = Config.GiantValues.GetValueOrDefault("GroundDashReductionPercent")
		};
		using var kv = new KeyValues3();
		kv.SetFloat("duration", Math.Min(0.3f, EffectSeconds));
		foreach (var target in pawns.Cast<CBaseEntity>().Concat(Entities.ByDesignerName("npc_trooper")).Concat(Entities.ByDesignerName("npc_trooper_neutral"))) {
			if (!target.IsValid || !target.IsAlive || target.TeamNum == _giantTeam) continue;
			var caster = giants.FirstOrDefault(p => Vector3.DistanceSquared(p.Position, target.Position) <= radius * radius);
			if (caster != null) target.AddModifier(Slow, values, kv, caster: caster);
		}
	}

	private void Remove(int slot) {
		if (!_applied.Remove(slot, out var state) || CBaseEntity.FromHandle(state.Entity) is not { IsValid: true } pawn) return;
		if (state.OriginalScale is float scale) pawn.SetScale(scale);
		// Never use an expired pointer or remove a different modifier reusing it.
		foreach (var mod in pawn.ModifierProp?.Modifiers.ToArray() ?? [])
			if (state.Mods.Any(m => m.Handle == mod.Handle && m.Serial == Serial.Get(mod.Handle)))
				pawn.RemoveModifier(mod);
	}

	public override void OnPlayerLeft(int slot) => Remove(slot);

	public override void End() {
		foreach (int slot in _applied.Keys.ToArray()) Remove(slot);
	}
}
