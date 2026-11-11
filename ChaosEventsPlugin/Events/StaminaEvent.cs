using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>Stamina refills from empty to full in <see cref="ChaosConfig.StaminaRefillSeconds"/>.</summary>
public sealed class StaminaEvent : ChaosEvent {
	public StaminaEvent(ChaosConfig config) : base(config) { }

	public override string Id => "rapid_stamina";

	private float _lastTime;

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) => _lastTime = GlobalVars.CurTime;

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		float dt = Math.Clamp(now - _lastTime, 0f, 0.5f);
		_lastTime = now;
		if (dt <= 0f) return;

		foreach (var pawn in pawns) {
			if (!pawn.IsAlive) continue;
			var stamina = pawn.AbilityComponent.ResourceStamina;
			float max = stamina.MaxValue, current = stamina.CurrentValue;
			if (max <= 0f || current >= max) continue;
			pawn.SetStamina(Math.Min(max, current + max * dt / Config.StaminaRefillSeconds));
		}
	}

	// The game's own regen takes over again from wherever stamina is.
	public override void End() { }
}
