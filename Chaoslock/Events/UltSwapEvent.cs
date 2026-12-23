using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// Everyone's ultimate becomes another hero's for the event; originals (and the points in them)
/// come back at the end. The hero it comes from keeps their own.
/// </summary>
/// <remarks>
/// That hero's resources must be precached for the map (see the plugin's OnPrecacheResources),
/// or the game crashes the moment the borrowed ability loads an effect nobody else uses. A plugin
/// loaded mid-map missed precaching, so the event stays off until the next map.
///
/// With <see cref="ChaosConfig.ForceUltimates"/> (and <c>forcible</c>), the ultimate is cast for
/// the player whenever it isn't running, cooldown reset first, so they spend the event in it.
///
/// With <c>sustain</c>, a form (Silver's transformation, the goo ball) lasts the whole event once
/// it's on: the timed effects it put on the player are stretched to beyond the event's end, and
/// should it end anyway its cooldown is reset, so it can come straight back (the werewolf
/// re-transforms by itself once ready, the goo ball can be cast again).
/// </remarks>
public class UltSwapEvent : ChaosEvent {
	public UltSwapEvent(ChaosConfig config, string id, string ultimate, string hero, bool keepCharged = false, bool forcible = false, bool sustain = false, bool maxLevel = false) : base(config) {
		_id = id;
		Ultimate = ultimate;
		Hero = hero;
		_keepCharged = keepCharged;
		_forcible = forcible;
		_sustain = sustain;
		_maxLevel = maxLevel;
	}

	private readonly string _id;
	private readonly bool _keepCharged, _forcible, _sustain, _maxLevel;
	private static readonly SchemaAccessor<float> _modifierCreated = new("CBaseModifier"u8, "m_flCreationTime"u8);
	// Modifiers already stretched, so each is done once.
	private static readonly SchemaAccessor<int> ModifierSerial = new("CBaseModifier"u8, "m_nSerialNumber"u8);
	private readonly HashSet<(nint Handle, int Serial)> _stretched = new();
	protected readonly string Ultimate, Hero;

	public override string Id => _id;

	private static readonly SchemaAccessor<float> _modifierDuration = new("CBaseModifier"u8, "m_flDuration"u8);
	private const float ForceCheckInterval = 0.1f;
	// After a forced cast, leave the ability alone this long: some ultimates need a moment to
	// report they're running, and pressing a toggle (the goo ball) again turns it off.
	private const float CastGraceSeconds = 1.5f;

	private static readonly SchemaAccessor<bool> _isTransformed = new("CCitadel_Werewolf_Transformation"u8, "m_bIsTransformed"u8);
	private static readonly SchemaAccessor<bool> _isTransformingBack = new("CCitadel_Werewolf_Transformation"u8, "m_bIsTransformingBack"u8);
	// The form ends this ability's duration after it started, not on a modifier's timer.
	private static readonly SchemaAccessor<float> _werewolfStart = new("CCitadel_Werewolf_Transformation"u8, "m_flWerewolfStartTime"u8);
	private static readonly SchemaAccessor<bool> _isRolling = new("CCitadel_Ability_GooBowlingBall"u8, "m_bIsRolling"u8);
	private static readonly SchemaAccessor<int> _rollingState = new("CCitadel_Ability_GooBowlingBall"u8, "m_eRollingState"u8);

	// slot -> the ultimate they had (name, upgrade bits, stacks)
	private readonly Dictionary<int, (string Name, int Bits, Stacks.Snapshot Stacks)> _original = new();
	// slots handled (swapped, or skipped because they're that hero / had no ultimate)
	private readonly HashSet<int> _done = new();
	// slot -> ability resource before the swap, given back at the end
	private readonly Dictionary<int, float> _resource = new();
	// slot -> match time the borrowed ultimate last stopped running (for the forced-cast gap)
	private readonly Dictionary<int, float> _idleSince = new();
	// slot -> match time of the last forced cast
	private readonly Dictionary<int, float> _castAt = new();
	private float _nextForce;
	private bool _loggedResource, _loggedCastFail;

	private bool Forcing => _forcible && Config.ForceUltimates;

	internal override bool FrameDue() => (Forcing || _sustain) && GlobalVars.CurTime >= _nextForce;
	public override bool WantsFrameTick => true;

	public override bool CanStart() {
		if (Chaoslock.PrecachedHeroes.Contains(Hero)) return true;
		Console.WriteLine($"[Chaos] {Id}: {Hero}'s resources weren't precached on this map (plugin loaded mid-map?); skipped until the next map");
		return false;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_original.Clear();
		_done.Clear();
		_resource.Clear();
		_idleSince.Clear();
		_castAt.Clear();
		_stretched.Clear();
		_loggedResource = false;
		_nextForce = 0f;
		Tick(pawns);
	}

	/// <summary>The borrowed ultimate of a swapped player, or null.</summary>
	protected CCitadelBaseAbility? Borrowed(CCitadelPlayerPawn pawn) =>
		_original.ContainsKey(SlotOf(pawn)) && pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } a && a.AbilityName == Ultimate ? a : null;

	protected IEnumerable<int> SwappedSlots => _original.Keys;

	/// <summary>Called right after a player gets the borrowed ultimate.</summary>
	protected virtual void OnSwapped(CCitadelPlayerPawn pawn, CCitadelBaseAbility ultimate) { }

	// Late joiners get it on the next tick; anyone mid-channel is retried then too.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			if (_original.ContainsKey(slot)) {
				if (_keepCharged) KeepCharged(pawn);
				continue;
			}
			if (_done.Contains(slot)) continue;
			if (IsHero(pawn, Hero) || Kits.Excluded(pawn, Config)) {
				_done.Add(slot);
				continue;
			}
			var ult = pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4);
			if (ult == null || !ult.IsValid) {
				_done.Add(slot);
				continue;
			}
			if (Kits.Busy(pawn)) continue;

			var original = (ult.AbilityName, ult.UpgradeBits, Stacks.Capture(pawn, ult));
			pawn.RemoveAbility(ult);
			if (pawn.AddAbility(Ultimate, (ushort)EAbilitySlot.Signature4) == null) {
				Console.WriteLine($"[Chaos] {Id}: AddAbility({Ultimate}) failed on {pawn.Controller?.PlayerName}; giving their ultimate back");
				Restore(pawn, original.AbilityName, original.UpgradeBits, original.Item3);
				_done.Add(slot);
				continue;
			}
			_original[slot] = original;
			if (Ultimate != "ability_werewolf_transformation") Kits.GrantDependents(pawn, Ultimate, Id);
			_resource[slot] = pawn.AbilityComponent.ResourceAbility.CurrentValue;
			_done.Add(slot);
			if (pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } borrowed) {
				// Unlocked even if they hadn't put a point into their ultimate yet; maxLevel gives every upgrade.
				borrowed.UpgradeBits = _maxLevel ? Kits.FullyUpgraded : original.UpgradeBits | 1;
				OnSwapped(pawn, borrowed);
			}
			if (_keepCharged) KeepCharged(pawn);
		}
	}

	/// <summary>Forced ultimates: cast it again for anyone it isn't running for, after a short gap.</summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		if (!Forcing && !_sustain) return;
		float now = GlobalVars.CurTime;
		if (now < _nextForce) return;
		_nextForce = now + ForceCheckInterval;

		foreach (var pawn in pawns) {
			if (!pawn.IsAlive || Borrowed(pawn) is not { } ult) continue;
			int slot = SlotOf(pawn);
			if (_castAt.TryGetValue(slot, out var castAt) && now - castAt < CastGraceSeconds) continue;
			if (IsRunning(pawn, ult)) {
				_idleSince.Remove(slot);
				if (_sustain) Stretch(pawn, ult, now);
				continue;
			}
			if (!Forcing) {
				// Sustained only: the form ended, so make it available again at once. Cancelling a
				// stretched goo ball left its cooldown NaN (the HUD showed -2147483648), which
				// IsOnCooldown can't see, so check for that too.
				float end = ult.CooldownEnd;
				bool broken = !float.IsFinite(end) || !float.IsFinite(ult.CooldownStart) || end - now > 3600f;
				if (ult.IsOnCooldown || broken) {
					ult.ResetCooldown();
					if (!float.IsFinite(ult.CooldownEnd) || !float.IsFinite(ult.CooldownStart) || ult.CooldownEnd - now > 3600f) {
						ult.CooldownStart = now;
						ult.CooldownEnd = now;
					}
				}
				continue;
			}
			float idle = _idleSince.TryGetValue(slot, out var since) ? since : (_idleSince[slot] = now);
			if (now - idle < Config.ForcedUltGapSeconds) continue;
			if (_keepCharged) KeepCharged(pawn);
			ult.ResetCooldown();
			int result = pawn.ExecuteAbility(ult);
			if (result != 0 && !_loggedCastFail) {
				_loggedCastFail = true;
				Console.WriteLine($"[Chaos] {Id}: casting {Ultimate} for {pawn.Controller?.PlayerName} returned {result}");
			}
			_castAt[slot] = now;
			_idleSince.Remove(slot);
		}
	}

	/// <summary>Makes the form's timed effects run until the event ends (End removes them).</summary>
	private void Stretch(CCitadelPlayerPawn pawn, CCitadelBaseAbility ult, float now) {
		// Silver's form counts its own time from m_flWerewolfStartTime; keep it just started.
		if (ult.AbilityName == "ability_werewolf_transformation" && _isTransformed.Get(ult.Handle) && !_isTransformingBack.Get(ult.Handle))
			_werewolfStart.Set(ult.Handle, now - 1f);
		if (pawn.ModifierProp is not { } mp) return;
		uint handle = ult.EntityHandle;
		float lasts = EffectSeconds;
		foreach (var m in mp.Modifiers) {
			if (ModifierAbility.Get(m.Handle) != handle || _modifierDuration.Get(m.Handle) <= 0f || !_stretched.Add((m.Handle, ModifierSerial.Get(m.Handle)))) continue;
			_modifierDuration.Set(m.Handle, EventClock.TotalDuration(_modifierCreated.Get(m.Handle), now, lasts));
		}
	}

	/// <summary>
	/// The ultimate is in use. Silver's form and the goo ball say so in their own fields (their
	/// modifiers have no duration, so the generic check missed them and the plugin kept pressing:
	/// re-transforming, or toggling the ball straight off). Otherwise: channeling, or a timed
	/// effect it applied is still on the player; permanent bookkeeping modifiers don't count.
	/// </summary>
	private static bool IsRunning(CCitadelPlayerPawn pawn, CCitadelBaseAbility ult) {
		switch (ult.AbilityName) {
			case "ability_werewolf_transformation":
				return _isTransformed.Get(ult.Handle) || _isTransformingBack.Get(ult.Handle);
			case "viscous_goo_bowling_ball":
				return _isRolling.Get(ult.Handle) || _rollingState.Get(ult.Handle) != 0;
		}
		if (ult.IsChanneling) return true;
		uint handle = ult.EntityHandle;
		return pawn.ModifierProp?.Modifiers.Any(m => ModifierAbility.Get(m.Handle) == handle && _modifierDuration.Get(m.Handle) > 0f) ?? false;
	}

	private void KeepCharged(CCitadelPlayerPawn pawn) {
		var r = pawn.AbilityComponent.ResourceAbility;
		if (!_loggedResource) {
			_loggedResource = true;
			Console.WriteLine($"[Chaos] {Id}: {pawn.Controller?.PlayerName} ability resource {r.CurrentValue}/{r.MaxValue}");
		}
		if (r.MaxValue <= 0f || r.CurrentValue >= r.MaxValue) return;
		r.CurrentValue = r.MaxValue;
		r.LatchValue = r.MaxValue;
		r.LatchTime = GlobalVars.CurTime;
	}

	/// <summary>
	/// Removes every modifier the borrowed ultimate put on the player (a transformation, its
	/// buffs) before the ability goes. Taking the ability away mid-transformation otherwise left
	/// players stuck in it with no way back.
	/// </summary>
	protected static void EndForm(CCitadelPlayerPawn pawn, CBaseEntity ultimate) {
		if (pawn.ModifierProp is not { } mp) return;
		uint handle = ultimate.EntityHandle;
		foreach (var mod in mp.Modifiers.Where(m => ModifierAbility.Get(m.Handle) == handle).ToList())
			pawn.RemoveModifier(mod);
	}

	protected static bool IsHero(CCitadelPlayerPawn pawn, string hero) {
		try {
			return pawn.HeroID.ToHeroName() == hero;
		} catch (KeyNotFoundException) {
			return false; // a hero id the API doesn't know yet
		}
	}

	private static void Restore(CCitadelPlayerPawn pawn, string name, int bits, Stacks.Snapshot stacks) {
		if (pawn.AddAbility(name, (ushort)EAbilitySlot.Signature4) == null) {
			Console.WriteLine($"[Chaos] could not give {pawn.Controller?.PlayerName} back {name}");
			return;
		}
		if (pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } a) {
			a.UpgradeBits = bits;
			Stacks.Restore(pawn, a, stacks);
		}
	}

	public override void OnPlayerLeft(int slot) {
		_castAt.Remove(slot);
		_original.Remove(slot);
		_done.Remove(slot);
		_resource.Remove(slot);
		_idleSince.Remove(slot);
	}

	public override void End() {
		foreach (var (slot, (name, bits, stacks)) in _original) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			if (pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } current) {
				EndForm(pawn, current);
				pawn.RemoveAbility(current);
			}
			Restore(pawn, name, bits, stacks);
			Kits.DropUnneededDependents(pawn);
			if (_resource.TryGetValue(slot, out var before)) {
				var r = pawn.AbilityComponent.ResourceAbility;
				r.CurrentValue = before;
				r.LatchValue = before;
				r.LatchTime = GlobalVars.CurTime;
			}
		}
		_original.Clear();
		_done.Clear();
		_resource.Clear();
		_idleSince.Clear();
		_castAt.Clear();
		_stretched.Clear();
	}
}
