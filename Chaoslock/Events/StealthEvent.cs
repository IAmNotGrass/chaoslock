using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Everyone gets Shadow Weave for the event and walks around under its invisibility. Shooting,
/// casting, using an item or landing a hit drops it; it comes back
/// <see cref="ChaosConfig.StealthRevealSeconds"/> later.
/// </summary>
/// <remarks>
/// An item's own modifiers are only known to the game once that item exists (applying Veil
/// Walker's invisibility to players who didn't own it failed with "VData not found"), so each
/// player is handed the item first. The invisibility is then applied with the item as its
/// source, a few times a second, whenever it's missing. If the game still won't take it, the
/// item itself is cast instead. Checked every 0.1 s of game time. Players who already owned
/// Shadow Weave keep theirs.
///
/// The item's ambush bonus (<see cref="ChaosConfig.StealthAmbush"/>) and, on items handed out,
/// its passive stats (<see cref="ChaosConfig.StealthItemPassives"/>) can be left out: those
/// modifiers are taken off whenever they show up.
/// </remarks>
public sealed class StealthEvent : ChaosEvent {
	public StealthEvent(ChaosConfig config) : base(config) { }

	public override string Id => "stealth";

	private const string Item = "upgrade_cloaking_device_active"; // Shadow Weave
	private const string Modifier = Item + "/modifier_invis";
	private const string Ambush = Item + "/modifier_cloaking_device_active_ambush";
	private const string Passive = Item + "/modifier_intrinsic_base";
	private const InputButton RevealButtons = InputButton.Attack | InputButton.AllAbilities | InputButton.AllItems;
	private const float CheckInterval = 0.1f; // seconds of game time, whatever the tick rate

	private readonly Dictionary<int, float> _revealUntil = new(); // slot -> visible until (game time)
	private readonly Dictionary<int, CBaseModifier> _invis = new(); // slot -> the invisibility we gave
	private readonly HashSet<int> _gaveItem = new();                // slots we handed Shadow Weave to
	private readonly HashSet<int> _handled = new();                 // slots that have the item one way or another
	private readonly HashSet<int> _broken = new();                  // slots where nothing worked; left alone
	private readonly HashSet<string> _leftOut = new();               // effects taken off, logged once per event
	private bool _castFallback;
	private float _nextCheck;

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_revealUntil.Clear();
		_invis.Clear();
		_gaveItem.Clear();
		_handled.Clear();
		_broken.Clear();
		_leftOut.Clear();
		_castFallback = false;
		_nextCheck = 0f;
		FrameTick(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + CheckInterval;
		Refresh(pawns);
	}

	private void Refresh(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || _broken.Contains(slot)) continue;

			var item = EnsureItem(pawn, slot);
			if (item == null) continue;
			DropLeftOut(pawn, slot, item);
			if (!pawn.IsAlive) {
				_invis.Remove(slot);
				continue;
			}
			if (now < _revealUntil.GetValueOrDefault(slot) || IsInvisible(pawn, slot)) continue;

			if (!_castFallback) {
				using var kv = new KeyValues3();
				kv.SetFloat("duration", EffectSeconds);
				var mod = pawn.AddModifier(Modifier, kv, caster: pawn, ability: item);
				if (mod != null) {
					_invis[slot] = mod;
					continue;
				}
				_castFallback = true;
				Console.WriteLine($"[Chaos] stealth: AddModifier(\"{Modifier}\") failed even with the item; casting Shadow Weave instead");
			}
			item.ResetCooldown();
			pawn.ExecuteAbility(item);
		}
	}

	/// <summary>The player's Shadow Weave, handing one over the first time. Null if they can't have one.</summary>
	private CCitadelBaseAbility? EnsureItem(CCitadelPlayerPawn pawn, int slot) {
		var owned = pawn.AbilityComponent.FindAbilityByName(Item);
		if (owned != null || _handled.Contains(slot)) return owned;
		_handled.Add(slot);
		var given = pawn.AddItem(Item);
		if (given == null) {
			_broken.Add(slot);
			Console.WriteLine($"[Chaos] stealth: could not give Shadow Weave to {pawn.Controller?.PlayerName} (inventory full?)");
			return null;
		}
		_gaveItem.Add(slot);
		return given;
	}

	/// <summary>The item's effects the mode leaves out: its ambush, and the passives of an item we handed over.</summary>
	private void DropLeftOut(CCitadelPlayerPawn pawn, int slot, CCitadelBaseAbility item) {
		bool passives = !Config.StealthItemPassives && _gaveItem.Contains(slot);
		if ((Config.StealthAmbush && !passives) || pawn.ModifierProp is not { } mp) return;
		uint source = item.EntityHandle;
		foreach (var mod in mp.Modifiers.Where(m => ModifierAbility.Get(m.Handle) == source).ToList()) {
			var name = mod.SubclassVData?.Name;
			if ((name == Ambush && !Config.StealthAmbush) || (name == Passive && passives)) {
				pawn.RemoveModifier(mod);
				if (_leftOut.Add(name)) Console.WriteLine($"[Chaos] stealth: left out {name}");
			}
		}
	}

	/// <summary>Whether our invisibility (or, in cast mode, the item's) is on the pawn right now.</summary>
	private bool IsInvisible(CCitadelPlayerPawn pawn, int slot) {
		if (_castFallback) return pawn.ModifierProp?.HasModifier(Modifier) ?? false;
		return Live(pawn, slot) != null;
	}

	private CBaseModifier? Live(CCitadelPlayerPawn pawn, int slot) {
		if (!_invis.TryGetValue(slot, out var mod)) return null;
		var live = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle);
		if (live == null) _invis.Remove(slot);
		return live;
	}

	public override void OnAbilityAttempt(AbilityAttemptEvent args) {
		if ((args.HeldButtons & RevealButtons) != 0)
			Reveal(PawnOf(args.PlayerSlot));
	}

	// Covers melee and anything else that doesn't come through a held button.
	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		if (args.Info.Attacker?.As<CCitadelPlayerPawn>() is { } attacker)
			Reveal(attacker);
		return HookResult.Continue;
	}

	private void Reveal(CCitadelPlayerPawn? pawn) {
		if (pawn == null) return;
		int slot = SlotOf(pawn);
		if (slot < 0) return;
		_revealUntil[slot] = GlobalVars.CurTime + Config.StealthRevealSeconds;
		if (Live(pawn, slot) is { } mod) {
			pawn.RemoveModifier(mod);
			_invis.Remove(slot);
		}
	}

	public override void OnPlayerLeft(int slot) {
		_revealUntil.Remove(slot);
		_invis.Remove(slot);
		_gaveItem.Remove(slot);
		_handled.Remove(slot);
		_broken.Remove(slot);
	}

	public override void End() {
		foreach (var slot in _invis.Keys.ToList())
			if (PawnOf(slot) is { } pawn && Live(pawn, slot) is { } mod)
				pawn.RemoveModifier(mod);
		foreach (var slot in _gaveItem)
			if (PawnOf(slot) is { } pawn) RemoveItemAndEffects(pawn, Item);
		_invis.Clear();
		_revealUntil.Clear();
		_gaveItem.Clear();
		_handled.Clear();
		_broken.Clear();
	}
}
