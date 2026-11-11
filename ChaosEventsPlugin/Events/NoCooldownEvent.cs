using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Unlimited power: abilities are back almost instantly, and the buffs they put on you and your
/// team don't run out (<see cref="InfiniteDurationEvent"/>) until the event ends.
/// </summary>
/// <remarks>
/// Cooldowns use the game's own cap, <c>citadel_ability_cooldown_max</c> (the switch behind fast
/// cooldowns in custom lobbies): every cooldown and recharge is capped at
/// <see cref="ChaosConfig.NoCooldownCapSeconds"/>. It is flagged as a cheat; if it turns out to need
/// sv_cheats, <see cref="ChaosConfig.NoCooldownMode"/> "reset" resets cooldowns from the plugin instead.
/// </remarks>
public sealed class NoCooldownEvent : ChaosEvent {
	public NoCooldownEvent(ChaosConfig config) : base(config) => _durations = new InfiniteDurationEvent(config);

	public override string Id => "no_cooldown";

	private const string CapConVar = "citadel_ability_cooldown_max";
	// Buffs last seconds; looking for new ones every few ticks is plenty.
	private const int DurationScanEveryTicks = 4;

	private static readonly EAbilitySlot[] _abilities = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	private static readonly EAbilitySlot[] _items = [EAbilitySlot.ActiveItem1, EAbilitySlot.ActiveItem2, EAbilitySlot.ActiveItem3, EAbilitySlot.ActiveItem4];

	private readonly InfiniteDurationEvent _durations;
	private float? _previousCap;
	private int _tick;

	private bool ResetMode => Config.NoCooldownMode.Equals("reset", StringComparison.OrdinalIgnoreCase);

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_tick = 0;
		if (!ResetMode) {
			if (ConVar.Find(CapConVar) is { } cap) {
				_previousCap = cap.GetFloat();
				cap.SetFloat(Config.NoCooldownCapSeconds);
			} else {
				Console.WriteLine($"[Chaos] no_cooldown: {CapConVar} not found, resetting cooldowns from the plugin instead");
			}
		}
		_durations.Start(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (++_tick % DurationScanEveryTicks == 0)
			_durations.FrameTick(pawns);
		if (_previousCap != null) return; // the game's cap is doing the work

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

	// Cooldowns started during the event run out on their own afterwards; stretched buffs get
	// their original durations back.
	public override void End() {
		if (_previousCap is { } prev) ConVar.Find(CapConVar)?.SetFloat(prev);
		_previousCap = null;
		_durations.End();
	}
}
