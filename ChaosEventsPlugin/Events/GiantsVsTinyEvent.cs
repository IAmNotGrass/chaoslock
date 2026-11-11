using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Giants vs tiny: one team (picked at random) gets an enhanced Colossus, the other an enhanced
/// Shrink Ray, for the whole event. Re-applied after respawning.
/// </summary>
/// <remarks>
/// The items' own modifiers, with their values overridden from config (the enhanced numbers by
/// default) so the two sides can be balanced. Values are taken from the Deadworks database.
/// </remarks>
public sealed class GiantsVsTinyEvent : PerPawnEffectEvent {
	public GiantsVsTinyEvent(ChaosConfig config) : base(config) { }

	public override string Id => "giants_tiny";

	private static readonly Random _rng = new();
	private const string Giant = "upgrade_colossus/modifier_colossus_active";
	private const string Tiny = "upgrade_shrink_ray/modifier_shrink_ray";

	private readonly Dictionary<int, CBaseModifier> _mods = new();
	private int _giantTeam;
	private readonly HashSet<string> _warned = new();

	public override string? AnnounceDetail => _giantTeam == 2 ? "琥珀队变成巨人，蓝宝石队变成小人" : "蓝宝石队变成巨人，琥珀队变成小人";

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_mods.Clear();
		_giantTeam = _rng.Next(2) == 0 ? 2 : 3;
		base.Start(pawns);
	}

	protected override void Apply(CCitadelPlayerPawn pawn) {
		if (pawn.TeamNum is not (2 or 3)) return;
		bool giant = pawn.TeamNum == _giantTeam;
		var name = giant ? Giant : Tiny;
		var values = new Dictionary<string, float>(giant ? Config.GiantValues : Config.TinyValues);
		float duration = Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f;
		values["AbilityDuration"] = duration;
		if (!giant) values["ShrinkDuration"] = duration;
		using var kv = new KeyValues3();
		kv.SetFloat("duration", duration);
		var mod = pawn.AddModifier(name, values, kv, caster: pawn);
		if (mod != null) _mods[SlotOf(pawn)] = mod;
		else if (_warned.Add(name)) Console.WriteLine($"[Chaos] {Id}: AddModifier(\"{name}\") failed");
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_mods.Remove(SlotOf(pawn), out var mod)) return;
		var live = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle);
		if (live != null) pawn.RemoveModifier(live);
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_mods.Remove(slot);
	}

	public override void End() {
		base.End();
		_mods.Clear();
	}
}
