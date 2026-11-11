using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Unlimited power: abilities come off cooldown the tick after they are used, and the buffs they
/// put on you and your team don't run out (<see cref="InfiniteDurationEvent"/>) until the event ends.
/// </summary>
public sealed class NoCooldownEvent : ChaosEvent {
	public NoCooldownEvent(ChaosConfig config) : base(config) => _durations = new InfiniteDurationEvent(config);

	private readonly InfiniteDurationEvent _durations;

	public override string Id => "no_cooldown";

	private static readonly EAbilitySlot[] _abilities = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	private static readonly EAbilitySlot[] _items = [EAbilitySlot.ActiveItem1, EAbilitySlot.ActiveItem2, EAbilitySlot.ActiveItem3, EAbilitySlot.ActiveItem4];

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_durations.Start(pawns);
		FrameTick(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_durations.FrameTick(pawns);
		foreach (var pawn in pawns) {
			if (!pawn.IsAlive) continue;
			Reset(pawn, _abilities);
			if (Config.NoCooldownIncludeItems) Reset(pawn, _items);
		}
	}

	// Unconditional: whether an ability counts as "on cooldown" (or short of charges) isn't
	// reliably readable from its fields, and resetting a ready ability is harmless.
	private static void Reset(CCitadelPlayerPawn pawn, EAbilitySlot[] slots) {
		foreach (var slot in slots)
			if (pawn.AbilityComponent.GetAbilityBySlot(slot) is { IsValid: true } a)
				a.ResetCooldown();
	}

	public override void OnPlayerLeft(int slot) => _durations.OnPlayerLeft(slot);

	// Cooldowns started during the event simply run out afterwards; stretched buffs get their
	// original durations back.
	public override void End() => _durations.End();
}
