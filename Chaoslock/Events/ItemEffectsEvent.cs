using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// A custom mode's item effects (<see cref="ChaosConfig.ItemEffects"/>): each chosen item's active
/// buff on its team for the whole match, with the mode's values, re-applied after respawning.
/// The same way giants_tiny gives Colossus and Shrink Ray: the buff modifier, no item.
/// </summary>
public sealed class ItemEffectsEvent : PerPawnEffectEvent {
	public ItemEffectsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "item_effects";

	private readonly Dictionary<int, List<CBaseModifier>> _mods = new();
	private readonly HashSet<string> _warned = new();
	private readonly HashSet<int> _logged = new(); // teams whose first player got logged

	public override bool CanStart() => Config.ItemEffects.Count > 0;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_mods.Clear();
		_logged.Clear();
		Console.WriteLine($"[Chaos] {Id}: {string.Join(", ", Config.ItemEffects.Select(e => $"{e.Item} (team {e.Team})"))}");
		base.Start(pawns);
	}

	protected override void Apply(CCitadelPlayerPawn pawn) {
		var mods = _mods[SlotOf(pawn)] = new();
		int before = pawn.GetMaxHealth();
		foreach (var e in Config.ItemEffects.DistinctBy(e => e.Item)) {
			if ((e.Team != 0 && e.Team != pawn.TeamNum) || !e.Modifier.StartsWith(e.Item + "/")) continue;
			using var kv = new KeyValues3();
			kv.SetFloat("duration", EffectSeconds);
			var mod = pawn.AddModifier(e.Modifier, new Dictionary<string, float>(e.Values), kv, caster: pawn);
			if (mod != null) mods.Add(mod);
			else if (_warned.Add(e.Modifier)) Console.WriteLine($"[Chaos] {Id}: AddModifier(\"{e.Modifier}\") failed");
		}
		if (_logged.Add(pawn.TeamNum))
			Console.WriteLine($"[Chaos] {Id}: {mods.Count} effects on {pawn.Controller?.PlayerName} (team {pawn.TeamNum}), max health {before} -> {pawn.GetMaxHealth()}");
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_mods.Remove(SlotOf(pawn), out var mods) || pawn.ModifierProp is not { } mp) return;
		foreach (var mod in mods)
			if (mp.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle) is { } live) pawn.RemoveModifier(live);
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
