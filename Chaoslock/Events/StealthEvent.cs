using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock.Events;

/// <summary>
/// Shadow Strike supplies its normal stats and hidden-melee effects. The event
/// supplies the same invisibility without requiring the player to spend stamina.
/// </summary>
public sealed class StealthEvent : ChaosEvent {
	public StealthEvent(ChaosConfig config) : base(config) { }
	public override string Id => "stealth";

	private const string Item = "upgrade_shadow_strike";
	private const string Invis = Item + "/modifier_shadow_strike_invis";
	private const InputButton RevealButtons = InputButton.Attack | InputButton.AllAbilities | InputButton.AllItems;
	private readonly Dictionary<int, float> _revealUntil = new();
	private readonly Dictionary<int, float> _retryAt = new();
	private readonly Dictionary<int, uint> _loaned = new();
	private readonly Dictionary<int, CBaseModifier> _applied = new();
	private float _nextCheck;
	private string? _modifierName;
	private bool _loggedFailure;
	private bool _granting, _loggedBlocked, _loggedCorrection;
	private static readonly SchemaAccessor<float> Created = new("CBaseModifier"u8, "m_flCreationTime"u8);
	private static readonly SchemaAccessor<float> Duration = new("CBaseModifier"u8, "m_flDuration"u8);

	// The item tries to reapply its short invisibility after stamina use.
	// Only the event may create this specific modifier while the duel runs.
	internal bool BlockItemProc(AddModifierEvent args) {
		if (_granting || args.ModifierVData?.Name != (_modifierName ?? Invis)) return false;
		if (!_loggedBlocked) Console.WriteLine("[Chaos] stealth: blocked native Shadow Strike invisibility");
		_loggedBlocked = true;
		return true;
	}

	internal override bool FrameDue() => GlobalVars.CurTime >= _nextCheck;
	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_nextCheck = 0;
		_modifierName = null;
		_loggedFailure = _loggedBlocked = _loggedCorrection = false;
		FrameTick(pawns);
	}

	private CCitadelBaseAbility? EnsureItem(CCitadelPlayerPawn pawn, int slot, float now) {
		if (pawn.AbilityComponent.FindAbilityByName(Item) is { IsValid: true } owned) return owned;
		// A full backpack may have a free slot later. Do not evict existing items.
		if (now < _retryAt.GetValueOrDefault(slot)) return null;
		var item = pawn.AddItem(Item);
		if (item == null) {
			if (!_retryAt.ContainsKey(slot))
				Console.WriteLine($"[Chaos] stealth: cannot give Shadow Strike to slot {slot}; will retry");
			_retryAt[slot] = now + 2;
			return null;
		}
		_retryAt.Remove(slot);
		_loaned[slot] = item.EntityHandle;
		return item;
	}

	private static string ModifierName(CCitadelBaseAbility item) {
		if (item.SubclassVData is not { } data) return Invis;
		var name = SchemaObject.At<Schema.CCitadel_Item_ShadowStrikeVData>(data.Handle).m_ShadowStrikeInvisModifier?.EntryName;
		return name?.StartsWith(Item + "/", StringComparison.Ordinal) == true ? name : Invis;
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + 0.1f;
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			if (!pawn.IsAlive) {
				_applied.Remove(slot);
				_revealUntil.Remove(slot);
				continue;
			}
			var item = EnsureItem(pawn, slot, now);
			if (item == null || pawn.ModifierProp is not { } mp) continue;
			_modifierName ??= ModifierName(item);
			// Spending stamina can also trigger the item's own invisibility.
			// Do not stack it, or let it skip the mode's reveal window.
			var invis = mp.Modifiers.FirstOrDefault(m => ModifierAbility.Get(m.Handle) == item.EntityHandle
				&& m.SubclassVData?.Name == _modifierName);
			if (now < _revealUntil.GetValueOrDefault(slot)) {
				if (invis != null) pawn.RemoveModifier(invis);
				_applied.Remove(slot);
				continue;
			}
			if (invis != null) {
				// Some item refreshes mutate the existing instance without adding a new one.
				// Only correct a real drift; never restart a matching HUD countdown.
				if (Deadline.HasValue) {
					float total = EventClock.TotalDuration(Created.Get(invis.Handle), now, EffectSeconds);
					if (Math.Abs(Duration.Get(invis.Handle) - total) > 0.25f) {
						Duration.Set(invis.Handle, total);
						_applied[slot] = invis;
						if (!_loggedCorrection) Console.WriteLine($"[Chaos] stealth: restored event timer, {EffectSeconds:F2}s left");
						_loggedCorrection = true;
					}
				}
				continue;
			}
			_applied.Remove(slot);
			if (now < _retryAt.GetValueOrDefault(slot)) continue;
			using var kv = new KeyValues3();
			kv.SetFloat("duration", EffectSeconds);
			CBaseModifier? mod;
			_granting = true;
			try {
				mod = pawn.AddModifier(_modifierName, kv, caster: pawn, ability: item);
			} finally {
				_granting = false;
			}
			if (mod != null) {
				_applied[slot] = mod;
			} else {
				_retryAt[slot] = now + 2;
				if (!_loggedFailure) Console.WriteLine($"[Chaos] stealth: failed to apply {_modifierName}");
				_loggedFailure = true;
			}
		}
	}

	public override void OnAbilityAttempt(AbilityAttemptEvent args) {
		if ((args.HeldButtons & RevealButtons) != 0) Reveal(PawnOf(args.PlayerSlot));
	}

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		// Shadow Strike's own damage-over-time ticks are not new attacks.
		if (args.Info.Ability?.DesignerName == Item || args.Info.Inflictor?.DesignerName == Item)
			return HookResult.Continue;
		if (args.Info.Attacker?.As<CCitadelPlayerPawn>() is { } attacker)
			Reveal(attacker, melee: args.Info.CitadelDamageType == ECitadelDamageType.Melee);
		return HookResult.Continue;
	}

	private void Reveal(CCitadelPlayerPawn? pawn, bool melee = false) {
		if (pawn == null) return;
		int slot = SlotOf(pawn);
		if (slot < 0) return;
		_revealUntil[slot] = GlobalVars.CurTime + Config.StealthRevealSeconds;
		// Allow the item's own melee hit to resolve before removing invisibility on the next check.
		if (!melee) RemoveApplied(pawn, slot);
	}

	private void RemoveApplied(CCitadelPlayerPawn pawn, int slot) {
		if (_applied.Remove(slot, out var ours) && pawn.ModifierProp?.Modifiers.FirstOrDefault(
				m => m.Handle == ours.Handle && m.SubclassVData?.Name == _modifierName) is { } live)
			pawn.RemoveModifier(live);
	}

	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		if (command is "sellitem" or "enhanceitem" or "corruptitem" && args.ElementAtOrDefault(1) == Item
			&& _loaned.TryGetValue(player.Slot, out var source)
			&& player.GetHeroPawn()?.AbilityComponent.FindAbilityByName(Item)?.EntityHandle == source)
			return HookResult.Stop;
		return HookResult.Continue;
	}

	public override void OnPlayerLeft(int slot) {
		_revealUntil.Remove(slot);
		_retryAt.Remove(slot);
		_applied.Remove(slot);
		_loaned.Remove(slot);
	}

	public override void End() {
		foreach (var slot in _applied.Keys.ToList())
			if (PawnOf(slot) is { IsValid: true } pawn) RemoveApplied(pawn, slot);
		foreach (var (slot, source) in _loaned)
			if (PawnOf(slot) is { IsValid: true } pawn && pawn.AbilityComponent.FindAbilityByName(Item)?.EntityHandle == source)
				RemoveItemAndEffects(pawn, Item);
		_applied.Clear();
		_loaned.Clear();
		_revealUntil.Clear();
		_retryAt.Clear();
	}
}
