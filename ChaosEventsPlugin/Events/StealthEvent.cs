using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone is invisible to enemies. Shooting, casting, using an item or landing a hit reveals
/// you for <see cref="ChaosConfig.StealthRevealSeconds"/>, then you fade out again.
/// </summary>
public sealed class StealthEvent : ChaosEvent {
	public StealthEvent(ChaosConfig config) : base(config) { }

	public override string Id => "stealth";

	private const InputButton RevealButtons = InputButton.Attack | InputButton.AllAbilities | InputButton.AllItems;

	// slot -> game time until which the player stays visible
	private readonly Dictionary<int, float> _revealUntil = new();

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_revealUntil.Clear();
		FrameTick(pawns);
	}

	// The state is re-asserted every tick, the same way the game's own cloak modifiers hold it.
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			if (pawn.ModifierProp is not { } mp) continue;
			bool hidden = pawn.IsAlive && now >= _revealUntil.GetValueOrDefault(SlotOf(pawn));
			mp.SetModifierState(EModifierState.InvisibleToEnemy, hidden);
			mp.SetModifierState(EModifierState.InvisibleOnMinimap, hidden);
		}
	}

	public override void OnAbilityAttempt(AbilityAttemptEvent args) {
		if ((args.HeldButtons & RevealButtons) != 0)
			Reveal(args.PlayerSlot);
	}

	// Covers melee and anything else that doesn't come through a held button.
	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		if (args.Info.Attacker?.As<CCitadelPlayerPawn>() is { } attacker)
			Reveal(SlotOf(attacker));
		return HookResult.Continue;
	}

	private void Reveal(int slot) {
		if (slot >= 0) _revealUntil[slot] = GlobalVars.CurTime + Config.StealthRevealSeconds;
	}

	public override void OnPlayerLeft(int slot) => _revealUntil.Remove(slot);

	public override void End() {
		foreach (var pawn in Players.GetAllPawns()) {
			if (pawn.ModifierProp is not { } mp) continue;
			mp.SetModifierState(EModifierState.InvisibleToEnemy, false);
			mp.SetModifierState(EModifierState.InvisibleOnMinimap, false);
		}
		_revealUntil.Clear();
	}
}
