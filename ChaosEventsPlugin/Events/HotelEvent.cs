using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone is checked into The Doorman's hotel for the whole event, and checked back in
/// whenever they get out.
/// </summary>
/// <remarks>
/// The hotel state needs a real Hotel Guest ability as its source (applying a hero's modifier
/// without its ability crashed the server for Silver's form). Each player gets one as a hidden
/// extra ability (slot None), so their own ultimate stays; a Doorman uses his own. Should the
/// game refuse the hidden ability, the event falls back to swapping ultimates for it, as it did
/// before. Guests can't check anyone else in from inside the hotel anyway, so the swapped
/// ultimate never did much. Late-checkout damage and stun are zeroed so leaving is harmless.
/// </remarks>
public sealed class HotelEvent : UltSwapEvent {
	public HotelEvent(ChaosConfig config) : base(config, "hotel", "ability_doorman_hotel", "hero_doorman") { }

	private const string Victim = "ability_doorman_hotel/hotel";
	private const float CheckInterval = 0.5f;

	private readonly Dictionary<int, CBaseModifier> _stay = new();
	// Slots given a hidden Hotel Guest, taken away at the end.
	private readonly HashSet<int> _hidden = new();
	private float _nextCheck;
	private bool _warned, _swapUltimates;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_stay.Clear();
		_hidden.Clear();
		_nextCheck = 0f;
		_swapUltimates = Config.HotelSwapUltimate;
		base.Start(pawns);
	}

	// The base class swaps ultimates; only wanted when configured, or after the fallback.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (_swapUltimates) base.Tick(pawns);
	}

	private static CCitadelBaseAbility? HiddenSource(CCitadelPlayerPawn pawn) =>
		pawn.AbilityComponent.Abilities.FirstOrDefault(a => a.IsValid && a.AbilityName == "ability_doorman_hotel" && a.AbilitySlot != EAbilitySlot.Signature4);

	private CCitadelBaseAbility? Source(CCitadelPlayerPawn pawn, int slot) {
		if (Borrowed(pawn) is { } borrowed) return borrowed;
		if (IsHero(pawn, Hero)) return pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4);
		if (_swapUltimates) return null; // the swap happens on the next Tick
		if (HiddenSource(pawn) is { } hidden) return hidden;
		if (pawn.AddAbility(Ultimate, (ushort)EAbilitySlot.None) != null && HiddenSource(pawn) is { } added) {
			_hidden.Add(slot);
			return added;
		}
		Console.WriteLine($"[Chaos] hotel: hidden {Ultimate} refused for {pawn.Controller?.PlayerName}; swapping ultimates instead");
		_swapUltimates = true;
		return null;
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
			var source = Source(pawn, slot);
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
		_hidden.Remove(slot);
	}

	public override void End() {
		// Check everyone out first, then take the hidden sources away; swapped ultimates go
		// back in base.End.
		foreach (var (slot, mod) in _stay)
			if (PawnOf(slot) is { } pawn && pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle) is { } live)
				pawn.RemoveModifier(live);
		_stay.Clear();
		foreach (var slot in _hidden)
			if (PawnOf(slot) is { IsValid: true } pawn && HiddenSource(pawn) is { } hidden) {
				EndForm(pawn, hidden);
				pawn.RemoveAbility(hidden);
			}
		_hidden.Clear();
		base.End();
	}
}
