using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone walks around under Veil Walker's invisibility. Shooting, casting, using an item or
/// landing a hit drops it; it comes back <see cref="ChaosConfig.StealthRevealSeconds"/> later.
/// </summary>
/// <remarks>
/// Uses the item's own invisibility modifier (with the item's values), checked a few times a
/// second: anyone alive without it, and not in their post-attack reveal window, gets it again.
/// Setting the invisible state bits directly didn't work: the engine couldn't network them.
/// </remarks>
public sealed class StealthEvent : ChaosEvent {
	public StealthEvent(ChaosConfig config) : base(config) { }

	public override string Id => "stealth";

	private const string Modifier = "upgrade_veil_walker/modifier_invis";
	private const InputButton RevealButtons = InputButton.Attack | InputButton.AllAbilities | InputButton.AllItems;
	private const int CheckEveryTicks = 6; // ~0.1 s

	// slot -> game time until which the player stays visible
	private readonly Dictionary<int, float> _revealUntil = new();
	// slot -> the invisibility we gave them
	private readonly Dictionary<int, CBaseModifier> _invis = new();
	private int _tick;
	private bool _warned;

	public override bool WantsFrameTick => true;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_revealUntil.Clear();
		_invis.Clear();
		_tick = 0;
		Refresh(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (++_tick % CheckEveryTicks == 0) Refresh(pawns);
	}

	private void Refresh(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || !pawn.IsAlive) {
				_invis.Remove(slot);
				continue;
			}
			if (now < _revealUntil.GetValueOrDefault(slot) || Live(pawn, slot) != null) continue;

			using var kv = new KeyValues3();
			kv.SetFloat("duration", Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f);
			var mod = pawn.AddModifier(Modifier, kv, caster: pawn);
			if (mod != null) _invis[slot] = mod;
			else if (!_warned) {
				_warned = true;
				Console.WriteLine($"[Chaos] stealth: AddModifier(\"{Modifier}\") failed");
			}
		}
	}

	/// <summary>Our modifier if the pawn still carries it (death and attacks remove it).</summary>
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
	}

	public override void End() {
		foreach (var slot in _invis.Keys.ToList())
			if (PawnOf(slot) is { } pawn && Live(pawn, slot) is { } mod)
				pawn.RemoveModifier(mod);
		_invis.Clear();
		_revealUntil.Clear();
	}
}
