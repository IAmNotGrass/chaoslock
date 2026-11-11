using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>Everyone shrinks until the next event.</summary>
public sealed class ShrinkEvent : PerPawnEffectEvent {
	public ShrinkEvent(ChaosConfig config) : base(config) { }

	public override string Id => "shrink";

	protected override void Apply(CCitadelPlayerPawn pawn) => pawn.SetScale(Config.ShrinkScale);

	protected override void Remove(CCitadelPlayerPawn pawn) => pawn.SetScale(1f);
}
