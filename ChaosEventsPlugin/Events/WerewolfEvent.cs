using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Everyone's ultimate becomes Silver's Lycan Curse for the event, so each player can turn into
/// a werewolf themselves. Originals (and the points in them) come back when it ends.
/// </summary>
/// <remarks>
/// Lycan Curse charges from an ability resource, which on other heroes only fills when they take
/// damage; the event keeps it full so the ultimate's cooldown is the only limit.
///
/// Putting Silver's werewolf modifier straight onto other heroes crashes the server inside the
/// game, so this hands out the ability that applies it instead. Silver keeps her own. Her
/// resources are precached at map start (see the plugin's OnPrecacheResources); a plugin loaded
/// mid-map missed that, so the event stays off until the next map.
/// </remarks>
public sealed class WerewolfEvent : ChaosEvent {
	public WerewolfEvent(ChaosConfig config) : base(config) { }

	public override string Id => "werewolf";

	private const string Ultimate = "ability_werewolf_transformation";
	private const string SilverHero = "hero_werewolf";

	private static readonly SchemaAccessor<uint> _modifierAbility = new("CBaseModifier"u8, "m_hAbility"u8);

	/// <summary>Set once Silver's resources were precached for this map.</summary>
	public static bool Precached { get; set; }

	// slot -> the ultimate they had (name, upgrade bits)
	private readonly Dictionary<int, (string Name, int Bits)> _original = new();
	// slots handled (swapped, or skipped because they're Silver / had no ultimate)
	private readonly HashSet<int> _done = new();
	// slot -> ability resource before the swap, given back at the end
	private readonly Dictionary<int, float> _resource = new();
	private bool _loggedResource;

	public override bool CanStart() {
		if (!Precached) Console.WriteLine("[Chaos] werewolf: Silver's resources weren't precached on this map (plugin loaded mid-map?); skipped until the next map");
		return Precached;
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_original.Clear();
		_done.Clear();
		_resource.Clear();
		_loggedResource = false;
		Tick(pawns);
	}

	// Late joiners get it on the next tick; anyone mid-channel is retried then too.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0) continue;
			if (_original.ContainsKey(slot)) {
				KeepCharged(pawn);
				continue;
			}
			if (_done.Contains(slot)) continue;
			if (IsSilver(pawn)) {
				_done.Add(slot);
				continue;
			}
			var ult = pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4);
			if (ult == null || !ult.IsValid) {
				_done.Add(slot);
				continue;
			}
			if (ult.IsChanneling) continue;

			var original = (ult.AbilityName, ult.UpgradeBits);
			pawn.RemoveAbility(ult);
			if (pawn.AddAbility(Ultimate, (ushort)EAbilitySlot.Signature4) == null) {
				Console.WriteLine($"[Chaos] werewolf: AddAbility({Ultimate}) failed on {pawn.Controller?.PlayerName}; giving their ultimate back");
				Restore(pawn, original.AbilityName, original.UpgradeBits);
				_done.Add(slot);
				continue;
			}
			// Unlocked even if they hadn't put a point into their ultimate yet.
			if (pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } wolf)
				wolf.UpgradeBits = original.UpgradeBits | 1;
			_original[slot] = original;
			_resource[slot] = pawn.AbilityComponent.ResourceAbility.CurrentValue;
			_done.Add(slot);
			KeepCharged(pawn);
		}
	}

	private void KeepCharged(CCitadelPlayerPawn pawn) {
		var r = pawn.AbilityComponent.ResourceAbility;
		if (!_loggedResource) {
			_loggedResource = true; // tells us next test whether this is the pool the ultimate uses
			Console.WriteLine($"[Chaos] werewolf: {pawn.Controller?.PlayerName} ability resource {r.CurrentValue}/{r.MaxValue}");
		}
		if (r.MaxValue <= 0f || r.CurrentValue >= r.MaxValue) return;
		r.CurrentValue = r.MaxValue;
		r.LatchValue = r.MaxValue;
		r.LatchTime = GlobalVars.CurTime;
	}

	/// <summary>
	/// Removes every modifier the borrowed ultimate put on the player (the werewolf form, its
	/// buffs) before the ability goes. Taking the ability away mid-transformation otherwise left
	/// players stuck as a werewolf with no way back.
	/// </summary>
	private static void EndForm(CCitadelPlayerPawn pawn, CBaseEntity ultimate) {
		if (pawn.ModifierProp is not { } mp) return;
		uint handle = ultimate.EntityHandle;
		foreach (var mod in mp.Modifiers.Where(m => _modifierAbility.Get(m.Handle) == handle).ToList())
			pawn.RemoveModifier(mod);
	}

	private static bool IsSilver(CCitadelPlayerPawn pawn) {
		try {
			return pawn.HeroID.ToHeroName() == SilverHero;
		} catch (KeyNotFoundException) {
			return false; // a hero id the API doesn't know yet
		}
	}

	private static void Restore(CCitadelPlayerPawn pawn, string name, int bits) {
		if (pawn.AddAbility(name, (ushort)EAbilitySlot.Signature4) == null) {
			Console.WriteLine($"[Chaos] werewolf: could not give {pawn.Controller?.PlayerName} back {name}");
			return;
		}
		if (pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } a)
			a.UpgradeBits = bits;
	}

	public override void OnPlayerLeft(int slot) {
		_original.Remove(slot);
		_done.Remove(slot);
		_resource.Remove(slot);
	}

	public override void End() {
		foreach (var (slot, (name, bits)) in _original) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			if (pawn.AbilityComponent.GetAbilityBySlot(EAbilitySlot.Signature4) is { IsValid: true } current) {
				EndForm(pawn, current);
				pawn.RemoveAbility(current);
			}
			Restore(pawn, name, bits);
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
	}
}
