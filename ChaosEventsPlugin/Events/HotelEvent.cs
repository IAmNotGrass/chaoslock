using System.Numerics;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone is checked into The Doorman's hotel for the whole event, and checked back in
/// whenever they get out. At the end everyone goes back to where they were checked in.
/// </summary>
/// <remarks>
/// Hotel Guest itself does two things to its victim: the hotel state
/// (<c>modifier_doorman_hotel_victim</c>) and a teleport to the map's <c>doorman_victim_start</c>
/// (the hotel; a prefab entity, so its runtime name has a prefix). The state alone changes nothing
/// visible beyond the sound, so the plugin does both.
///
/// The state needs a real Hotel Guest as its source (applying a hero's modifier without its
/// ability crashed the server for Silver's form). Each player gets one as a hidden extra ability
/// (slot None) and keeps their own ultimate; a guest is checked in by an enemy's, with that enemy
/// as the caster, like a real Doorman cast. Should the game refuse the hidden ability, the event
/// falls back to swapping ultimates for it (<see cref="ChaosConfig.HotelSwapUltimate"/> forces
/// that). Late-checkout damage and stun are zeroed.
///
/// The game's own checkout relies on what a real cast sets up (an imposter left behind and so
/// on), so the plugin checks guests out itself: touching the hotel's exit trigger
/// (…doorman_victim_exit) sends them back to where they were checked in, and they stay out for
/// <see cref="ChaosConfig.HotelRecheckSeconds"/> before being checked in again. Anyone who falls
/// out of the hotel is put back at its start.
/// </remarks>
public sealed class HotelEvent : UltSwapEvent {
	public HotelEvent(ChaosConfig config) : base(config, "hotel", "ability_doorman_hotel", "hero_doorman") { }

	private const string Victim = "ability_doorman_hotel/hotel";
	private const string HotelTarget = "doorman_victim_start";
	private const string ExitTarget = "doorman_victim_exit";
	private const string CastFx = "ability_doorman_hotel/teleport_fx";
	private const string Freeze = "ability_doorman_hotel/freeze";
	private const string PreTeleport = "ability_doorman_hotel/pre_teleport";
	// Like the real cast: the guest is frozen and the screen goes black, then they're in the hotel.
	private const float TeleportDelay = 1.0f;
	// The build-up effect shows first; the screen starts going black this much later.
	private const float BlackAfter = 0.35f;
	// slot -> when a guest who was just checked in arrives at the hotel
	private readonly Dictionary<int, float> _arriving = new();
	// slot -> the cast's teleport_fx (the knocking loop), ended at checkout
	private readonly Dictionary<int, CBaseModifier> _fx = new();
	private const float FallBelow = 400f;
	private const float CheckInterval = 0.5f;

	private readonly Dictionary<int, CBaseModifier> _stay = new();
	// slot -> where they were when first checked in (back there at the end); dropped on death
	private readonly Dictionary<int, (Vector3 Pos, Vector3 View)> _home = new();
	// Slots given a hidden Hotel Guest, taken away at the end.
	private readonly HashSet<int> _hidden = new();
	// slot -> until when a guest who checked out stays out
	private readonly Dictionary<int, float> _outUntil = new();
	private CBaseEntity? _hotel;
	private float _nextCheck;
	private bool _warnedMod, _warnedHotel, _logged, _swapUltimates, _loggedCheckout;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_stay.Clear();
		_home.Clear();
		_hidden.Clear();
		_outUntil.Clear();
		_arriving.Clear();
		_fx.Clear();
		_nextCheck = 0f;
		_logged = false;
		_loggedCheckout = false;
		_swapUltimates = Config.HotelSwapUltimate;
		// A prefab entity: its runtime name carries an instance prefix (the game itself looks it up
		// as "*doorman_victim_start"), so match the end of the name.
		_hotel = Entities.FirstByName(HotelTarget)
			?? Entities.All.FirstOrDefault(e => e.Name.EndsWith(HotelTarget, StringComparison.Ordinal));
		if (_hotel == null && !_warnedHotel) {
			_warnedHotel = true;
			Console.WriteLine($"[Chaos] hotel: the map has no \"{HotelTarget}\"; players get the hotel state without being moved");
		}
		base.Start(pawns);
	}

	// The base class swaps ultimates; only wanted when configured, or after the fallback.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (_swapUltimates) base.Tick(pawns);
	}

	private static CCitadelBaseAbility? HiddenSource(CCitadelPlayerPawn pawn) =>
		pawn.AbilityComponent.Abilities.FirstOrDefault(a => a.IsValid && a.AbilityName == "ability_doorman_hotel" && a.AbilitySlot != EAbilitySlot.Signature4);

	/// <summary>The Hotel Guest this pawn owns: borrowed, a Doorman's own, or a hidden one made now.</summary>
	private CCitadelBaseAbility? OwnHotel(CCitadelPlayerPawn pawn) {
		if (Borrowed(pawn) is { } borrowed) return borrowed;
		if (IsHero(pawn, Hero)) return pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4);
		if (_swapUltimates) return null; // the swap happens on the next Tick
		if (HiddenSource(pawn) is { } hidden) return hidden;
		if (pawn.AddAbility(Ultimate, (ushort)EAbilitySlot.None) != null && HiddenSource(pawn) is { } added) {
			_hidden.Add(SlotOf(pawn));
			return added;
		}
		Console.WriteLine($"[Chaos] hotel: hidden {Ultimate} refused for {pawn.Controller?.PlayerName}; swapping ultimates instead");
		_swapUltimates = true;
		return null;
	}

	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		base.FrameTick(pawns);
		float now = GlobalVars.CurTime;
		Arrive(now);
		if (now < _nextCheck) return;
		_nextCheck = now + CheckInterval;

		// Everyone's Hotel Guest first, so enemies can be the ones checking people in.
		var owners = new List<(CCitadelPlayerPawn Pawn, CCitadelBaseAbility Hotel)>();
		foreach (var pawn in pawns)
			if (OwnHotel(pawn) is { IsValid: true } hotel) owners.Add((pawn, hotel));

		int next = 0;
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (!pawn.IsAlive) {
				_home.Remove(slot); // respawning puts them back in base anyway
				continue;
			}
			if (InHotel(pawn, slot)) {
				if (!_arriving.ContainsKey(slot) && _hotel is { IsValid: true } h && pawn.Position.Z < h.Position.Z - FallBelow)
					pawn.TeleportWithView(h.Position, h.Rotation);
				continue;
			}
			if (_outUntil.TryGetValue(slot, out var until) && now < until) continue;

			var enemies = owners.Where(o => o.Pawn.TeamNum != pawn.TeamNum).ToList();
			var (caster, source) = enemies.Count > 0 ? enemies[next++ % enemies.Count]
				: owners.FirstOrDefault(o => o.Pawn.Handle == pawn.Handle);
			if (source == null) continue;

			using var kv = new KeyValues3();
			kv.SetFloat("duration", Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f);
			var mod = pawn.AddModifier(Victim,
				new Dictionary<string, float> { ["LateCheckoutDamage"] = 0f, ["LateCheckoutStun"] = 0f },
				kv, caster: caster, ability: source);
			if (mod == null) {
				if (!_warnedMod) {
					_warnedMod = true;
					Console.WriteLine($"[Chaos] hotel: AddModifier(\"{Victim}\") failed");
				}
				continue;
			}
			_stay[slot] = mod;
			// The cast as a Doorman's: teleport effect, frozen in place, screen to black; the move
			// to the hotel follows TeleportDelay later (Arrive).
			// teleport_fx carries the knocking/key loop, so it lasts the whole stay (CheckOut ends it).
			float stay = Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f;
			foreach (var (name, seconds) in new[] { (CastFx, stay), (Freeze, TeleportDelay + 0.3f), (PreTeleport, TeleportDelay) }) {
				using var fx = new KeyValues3();
				fx.SetFloat("duration", seconds);
				if (pawn.AddModifier(name, fx, caster: caster, ability: source) is { } added && name == CastFx) _fx[slot] = added;
			}
			Fade(slot, fadeOut: true);
			if (!_home.ContainsKey(slot)) _home[slot] = (pawn.Position, pawn.CameraAngles);
			_arriving[slot] = now + TeleportDelay;
			if (!_logged) {
				_logged = true;
				Console.WriteLine($"[Chaos] hotel: checked in {pawn.Controller?.PlayerName} by {caster.Controller?.PlayerName}" +
					(_hotel != null ? $", moved to {_hotel.Position}" : ""));
			}
		}
	}

	/// <summary>Guests whose delay is up are moved into the hotel and the screen comes back.</summary>
	private void Arrive(float now) {
		if (_arriving.Count == 0) return;
		foreach (var (slot, at) in _arriving.ToList()) {
			if (now < at) continue;
			_arriving.Remove(slot);
			if (PawnOf(slot) is not { IsValid: true, IsAlive: true } pawn || !InHotel(pawn, slot)) continue;
			if (_hotel is { IsValid: true } hotel) pawn.TeleportWithView(hotel.Position, hotel.Rotation);
			Fade(slot, fadeOut: false);
		}
	}

	/// <summary>
	/// The game's own screen states (CCitadelUserMsg_PostProcessingAnim, postprocessing/gamestate/*.vpost):
	/// black for the transfer, then the hotel guest's look while inside; cleared at checkout.
	/// The generic UM_Fade went unanswered by Deadlock's client.
	/// </summary>
	private static void Fade(int slot, bool fadeOut) {
		if (PawnOf(slot) is not { IsValid: true } pawn) return;
		var msg = fadeOut
			? new CCitadelUserMsg_PostProcessingAnim { EntindexOwner = pawn.EntityIndex, State = PostProcessingGameStates.PostProcStateBlack, Delay = BlackAfter, FadeInTime = 0.3f, HoldTime = TeleportDelay - BlackAfter, FadeOutTime = 0.4f, Scale = 1f }
			: new CCitadelUserMsg_PostProcessingAnim { EntindexOwner = pawn.EntityIndex, State = PostProcessingGameStates.PostProcStateDoormanHotelVictim, FadeInTime = 0.4f, HoldTime = 600f, FadeOutTime = 0.5f, Scale = 1f };
		NetMessages.Send(msg, RecipientFilter.Single(slot));
	}

	/// <summary>Back to the normal screen.</summary>
	private static void ClearScreen(CCitadelPlayerPawn pawn, int slot) =>
		NetMessages.Send(new CCitadelUserMsg_PostProcessingAnim { EntindexOwner = pawn.EntityIndex, ClearAllStates = true }, RecipientFilter.Single(slot));

	/// <summary>A guest walking into the hotel's exit: back to where they were checked in, out for a while.</summary>
	public override void OnStartTouch(EntityTouchEvent args) {
		var (trigger, other) = args.Entity.DesignerName == "citadel_trigger_hotel_exit" ? (args.Entity, args.Other)
			: args.Other.DesignerName == "citadel_trigger_hotel_exit" ? (args.Other, args.Entity) : (null, null);
		if (trigger == null || other?.As<CCitadelPlayerPawn>() is not { } pawn) return;
		if (!trigger.Name.EndsWith(ExitTarget, StringComparison.Ordinal)) return;
		int slot = SlotOf(pawn);
		if (!InHotel(pawn, slot)) return;
		CheckOut(pawn, slot);
		_outUntil[slot] = GlobalVars.CurTime + Config.HotelRecheckSeconds;
		if (!_loggedCheckout) {
			_loggedCheckout = true;
			Console.WriteLine($"[Chaos] hotel: {pawn.Controller?.PlayerName} checked out");
		}
	}

	private void CheckOut(CCitadelPlayerPawn pawn, int slot) {
		if (_stay.Remove(slot, out var mod) && pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == mod.Handle) is { } live)
			pawn.RemoveModifier(live);
		if (_fx.Remove(slot, out var fx) && pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.Handle == fx.Handle) is { } liveFx)
			pawn.RemoveModifier(liveFx);
		if (_home.Remove(slot, out var home) && pawn.IsAlive)
			pawn.TeleportWithView(home.Pos, home.View);
		ClearScreen(pawn, slot);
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
		_home.Remove(slot);
		_hidden.Remove(slot);
		_outUntil.Remove(slot);
		_arriving.Remove(slot);
		_fx.Remove(slot);
	}

	public override void End() {
		// Check everyone out and send them back, then take the hidden sources away; swapped
		// ultimates go back in base.End.
		// Only those still inside go back; anyone out on a checkout stays where they are.
		foreach (var slot in _stay.Keys.ToList())
			if (PawnOf(slot) is { IsValid: true } pawn) CheckOut(pawn, slot);
		_stay.Clear();
		_home.Clear();
		_outUntil.Clear();
		_arriving.Clear();
		foreach (var slot in _hidden)
			if (PawnOf(slot) is { IsValid: true } pawn && HiddenSource(pawn) is { } hidden) {
				EndForm(pawn, hidden);
				pawn.RemoveAbility(hidden);
			}
		_hidden.Clear();
		_hotel = null;
		base.End();
	}
}
