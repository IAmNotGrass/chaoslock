using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Unlimited power: every cooldown is a fixed 0.1 s, and the buffs abilities put on you and your
/// team don't run out (<see cref="InfiniteDurationEvent"/>) until the event ends.
/// </summary>
/// <remarks>
/// Cooldowns use the game's own cap, <c>citadel_ability_cooldown_max</c> (the switch behind fast
/// cooldowns in custom lobbies), restored when the event ends.
/// </remarks>
public sealed class NoCooldownEvent : ChaosEvent {
	public NoCooldownEvent(ChaosConfig config) : base(config) => _durations = new InfiniteDurationEvent(config);

	public override string Id => "no_cooldown";

	private const string CapConVar = "citadel_ability_cooldown_max";
	private const float CooldownSeconds = 0.1f;
	// Buffs last seconds; looking for new ones every few ticks is plenty.
	private const int DurationScanEveryTicks = 4;

	private readonly InfiniteDurationEvent _durations;
	private float? _previousCap;
	private int _tick;

	public override bool WantsFrameTick => true;

	public override bool CanStart() {
		if (ConVar.Find(CapConVar) != null) return true;
		Console.WriteLine($"[Chaos] no_cooldown: {CapConVar} not found");
		return false;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_tick = 0;
		if (ConVar.Find(CapConVar) is { } cap) {
			_previousCap = cap.GetFloat();
			cap.SetFloat(CooldownSeconds);
		}
		_durations.Start(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (++_tick % DurationScanEveryTicks == 0)
			_durations.FrameTick(pawns);
	}

	public override void OnPlayerLeft(int slot) => _durations.OnPlayerLeft(slot);

	// Cooldowns started during the event run out on their own afterwards; stretched buffs get
	// their original durations back.
	public override void End() {
		if (_previousCap is { } prev) ConVar.Find(CapConVar)?.SetFloat(prev);
		_previousCap = null;
		_durations.End();
	}
}
