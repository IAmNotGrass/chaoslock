using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone is checked into The Doorman's hotel for the whole event, and checked back in
/// whenever they get out.
/// </summary>
/// <remarks>
/// The hotel state (<c>modifier_doorman_hotel_victim</c>) is applied with a real Hotel Guest
/// ability as its source: everyone's ultimate is swapped for it (which also lets them check
/// others in), since applying a hero's modifier without its ability crashed the server for
/// Silver's form. Late-checkout damage and stun are zeroed so leaving at the end is harmless.
/// </remarks>
public sealed class HotelEvent : UltSwapEvent {
	public HotelEvent(ChaosConfig config) : base(config, "hotel", "ability_doorman_hotel", "hero_doorman") { }

	private const string Victim = "ability_doorman_hotel/hotel";
	private const float CheckInterval = 0.5f;

	private readonly Dictionary<int, CBaseModifier> _stay = new();
	private float _nextCheck;
	private bool _warned;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_stay.Clear();
		_nextCheck = 0f;
		base.Start(pawns);
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		base.FrameTick(pawns);
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + CheckInterval;

		foreach (var pawn in pawns) {
			if (!pawn.IsAlive) continue;
			int slot = SlotOf(pawn);
			if (InHotel(pawn, slot)) continue;
			// Source: the swapped-in Hotel Guest, or a Doorman's own.
			var source = Borrowed(pawn)
				?? (IsHero(pawn, Hero) ? pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) : null);
			if (source == null || !source.IsValid) continue;

			using var kv = new KeyValues3();
			kv.SetFloat("duration", Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f);
			var mod = pawn.AddModifier(Victim,
				new Dictionary<string, float> { ["LateCheckoutDamage"] = 0f, ["LateCheckoutStun"] = 0f },
				kv, caster: pawn, ability: source);
			if (mod != null) _stay[slot] = mod;
			else if (!_warned) {
				_warned = true;
				Console.WriteLine($"[Chaos] hotel: AddModifier(\"{Victim}\") failed");
			}
		}
	}

	private bool InHotel(CCitadelPlayerPawn pawn, int slot) {
		if (!_stay.TryGetValue(slot, out var mod)) return false;
		if (pawn.ModifierProp?.Modifiers.Any(m => m.Handle == mod.Handle) == true) return true;
		_stay.Remove(slot);
		return false;
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_stay.Remove(slot);
	}

	public override void End() {
		// Swapped players lose the stay with their borrowed ultimate (base.End); a Doorman's
		// own stay is removed here.
		foreach (var (slot, mod) in _stay)
			if (PawnOf(slot) is { } pawn && pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle) is { } live)
				pawn.RemoveModifier(live);
		_stay.Clear();
		base.End();
	}
}
