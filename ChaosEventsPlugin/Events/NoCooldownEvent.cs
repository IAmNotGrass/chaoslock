using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>Abilities come off cooldown the tick after they are used.</summary>
public sealed class NoCooldownEvent : ChaosEvent {
	public NoCooldownEvent(ChaosConfig config) : base(config) { }

	public override string Id => "no_cooldown";

	private static readonly EAbilitySlot[] _abilities = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	private static readonly EAbilitySlot[] _items = [EAbilitySlot.ActiveItem1, EAbilitySlot.ActiveItem2, EAbilitySlot.ActiveItem3, EAbilitySlot.ActiveItem4];

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) => FrameTick(pawns);

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			if (!pawn.IsAlive) continue;
			Reset(pawn, _abilities);
			if (Config.NoCooldownIncludeItems) Reset(pawn, _items);
		}
	}

	private static void Reset(CCitadelPlayerPawn pawn, EAbilitySlot[] slots) {
		foreach (var slot in slots)
			if (pawn.AbilityComponent.GetAbilityBySlot(slot) is { IsValid: true } a && (a.IsOnCooldown || a.RemainingCharges < a.MaxCharges))
				a.ResetCooldown();
	}

	// Cooldowns started during the event simply run out afterwards; nothing to undo.
	public override void End() { }
}
