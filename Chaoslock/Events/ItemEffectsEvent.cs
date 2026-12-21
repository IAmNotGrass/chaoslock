using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// A custom mode's items (<see cref="ChaosConfig.ItemEffects"/>), for a team or both, all match:
/// the item itself handed out once per player (normal, enhanced or corrupted; imbue items go into
/// an ability the way legendary_item picks one), which can't be sold and is taken back at the end;
/// and/or the buff of its active use kept on, with the mode's values, re-applied after respawning
/// (the buff modifier without handing out the item).
/// </summary>
/// <remarks>
/// A handed-out item's passive stats can be the mode's own: its intrinsic modifier (the values it
/// takes from the item) is taken off and added again with those values. What the item's own code
/// works out from its data (procs, cooldowns) stays as the game has it.
/// </remarks>
public sealed class ItemEffectsEvent : PerPawnEffectEvent {
	public ItemEffectsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "item_effects";

	private readonly Dictionary<int, List<CBaseModifier>> _mods = new();
	// slot -> items handed out to that player this match; and every item tried (a full inventory
	// isn't retried every respawn)
	private readonly Dictionary<int, HashSet<string>> _given = new();
	private readonly HashSet<(int, string)> _tried = new();
	// (slot, item) -> the passive with the mode's stats we put on that player's item
	private readonly Dictionary<(int, string), CBaseModifier> _passives = new();
	// the game's passives we took off: a removal shows a moment later, so they're still listed until then
	private readonly HashSet<nint> _removed = new();
	private readonly HashSet<string> _warned = new();
	private readonly HashSet<int> _logged = new(); // teams whose first player got logged

	public override bool CanStart() => Config.ItemEffects.Count > 0;

	// An explicitly requested Shrink Ray already scales the camera on the client.
	internal bool NeedsSizeCamera(int team) => Config.ItemEffects.Any(e => (e.Team == 0 || e.Team == team)
		&& e.Modifier == "upgrade_colossus/modifier_colossus_active");

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_mods.Clear();
		_given.Clear();
		_tried.Clear();
		_passives.Clear();
		_removed.Clear();
		_logged.Clear();
		Console.WriteLine($"[Chaos] {Id}: {string.Join(", ", Config.ItemEffects.Select(e => $"{e.Item} (team {e.Team})"))}");
		base.Start(pawns);
	}

	protected override void Apply(CCitadelPlayerPawn pawn) {
		var mods = _mods[SlotOf(pawn)] = new();
		int before = pawn.GetMaxHealth();
		foreach (var e in Config.ItemEffects.DistinctBy(e => e.Item)) {
			if (e.Team != 0 && e.Team != pawn.TeamNum) continue;
			if (e.Give) Give(pawn, e);
			if (!e.Modifier.StartsWith(e.Item + "/")) continue;
			using var kv = new KeyValues3();
			kv.SetFloat("duration", EffectSeconds);
			var mod = pawn.AddModifier(e.Modifier, new Dictionary<string, float>(e.Values), kv, caster: pawn);
			if (mod != null) mods.Add(mod);
			else if (_warned.Add(e.Modifier)) Console.WriteLine($"[Chaos] {Id}: AddModifier(\"{e.Modifier}\") failed");
		}
		if (_logged.Add(pawn.TeamNum))
			Console.WriteLine($"[Chaos] {Id}: {mods.Count} effects and {_given.GetValueOrDefault(SlotOf(pawn))?.Count ?? 0} items ({string.Join(", ", _given.GetValueOrDefault(SlotOf(pawn)) ?? [])}) on {pawn.Controller?.PlayerName} (team {pawn.TeamNum}), max health {before} -> {pawn.GetMaxHealth()}");
	}

	/// <summary>The item, once per player per match (it stays through deaths); not if they own it already.</summary>
	private void Give(CCitadelPlayerPawn pawn, ItemEffect e) {
		int slot = SlotOf(pawn);
		if (pawn.AbilityComponent.FindAbilityByName(e.Item) != null || !_tried.Add((slot, e.Item))) return;
		var item = ItemInfo.CanBeImbued(e.Item)
			? LegendaryItemEvent.ImbueOrder(pawn, e.Item).Select(s => pawn.AddItem(e.Item, s, e.Enhanced, e.Corrupted)).FirstOrDefault(i => i != null)
			: pawn.AddItem(e.Item, e.Enhanced, e.Corrupted);
		if (item != null) {
			(_given.TryGetValue(slot, out var g) ? g : _given[slot] = new()).Add(e.Item);
			// Older presets could name a nested on-hit debuff instead of a holder passive.
			if (e.Stats.Count > 0 && e.Passive.StartsWith(e.Item + "/") &&
				DuplicateItemPassives.Intrinsics(item).Any(data => data.EntryName == e.Passive))
				KeepPassive(pawn, slot, e);
		}
		else if (_warned.Add("give " + e.Item))
			Console.WriteLine($"[Chaos] {Id}: could not give {e.Item} to {pawn.Controller?.PlayerName} (inventory full?)");
	}

	/// <summary>
	/// The item's passive with the mode's stats on, the game's own off. Checked every second as well:
	/// the game may put its own back (the item's intrinsic modifier).
	/// </summary>
	private void KeepPassive(CCitadelPlayerPawn pawn, int slot, ItemEffect e) {
		if (pawn.AbilityComponent.FindAbilityByName(e.Item) is not { IsValid: true } item || pawn.ModifierProp is not { } mp) return;
		uint source = item.EntityHandle;
		var ours = _passives.GetValueOrDefault((slot, e.Item));
		bool have = false;
		foreach (var m in mp.Modifiers.Where(m => ModifierAbility.Get(m.Handle) == source && m.SubclassVData?.Name == e.Passive).ToList()) {
			if (ours != null && m.Handle == ours.Handle) have = true;
			else if (_removed.Add(m.Handle)) {
				pawn.RemoveModifier(m);
				if (ours != null && _warned.Add("back " + e.Passive)) Console.WriteLine($"[Chaos] {Id}: the game put {e.Passive} back; replaced again");
			}
		}
		if (have) return;
		var mod = pawn.AddModifier(e.Passive, new Dictionary<string, float>(e.Stats), caster: pawn, ability: item);
		if (mod != null) _passives[(slot, e.Item)] = mod;
		else if (_warned.Add("passive " + e.Passive)) Console.WriteLine($"[Chaos] {Id}: AddModifier(\"{e.Passive}\") failed");
	}

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		base.Tick(pawns);
		foreach (var (slot, item) in _passives.Keys.ToList()) {
			var e = Config.ItemEffects.FirstOrDefault(x => x.Item == item);
			if (e != null && PawnOf(slot) is { IsValid: true } pawn) KeepPassive(pawn, slot, e);
		}
	}

	/// <summary>Items the mode handed out can't be sold, enhanced or corrupted by the player.</summary>
	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		if (command is not ("sellitem" or "enhanceitem" or "corruptitem") || args.Length < 2
			|| !_given.TryGetValue(player.Slot, out var given) || !given.Contains(args[1])) return HookResult.Continue;
		return HookResult.Stop;
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_mods.Remove(SlotOf(pawn), out var mods) || pawn.ModifierProp is not { } mp) return;
		foreach (var mod in mods)
			if (mp.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle) is { } live) pawn.RemoveModifier(live);
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_mods.Remove(slot);
		_given.Remove(slot);
		_tried.RemoveWhere(t => t.Item1 == slot);
		foreach (var k in _passives.Keys.Where(k => k.Item1 == slot).ToList()) _passives.Remove(k);
	}

	public override void End() {
		base.End();
		foreach (var (slot, items) in _given)
			if (PawnOf(slot) is { IsValid: true } pawn)
				foreach (var item in items) RemoveItemAndEffects(pawn, item);
		_mods.Clear();
		_given.Clear();
		_tried.Clear();
		_passives.Clear();
		_removed.Clear();
	}
}
