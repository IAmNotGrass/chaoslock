using DeadworksManaged.Api;

namespace ChaosEventsPlugin.Events;

/// <summary>
/// Fists only: everyone's items are put away for the event and replaced by every melee item,
/// enhanced (<see cref="ChaosConfig.MeleeItems"/>), and everyone is silenced and disarmed, so
/// melee is all that's left. The original items come back when it ends.
/// </summary>
/// <remarks>
/// Each stashed item keeps whether it was enhanced or corrupted, which ability it was imbued
/// into, and the stacks its modifiers had. Shops are closed for the event. Removing items never
/// refunds souls, and nothing is charged for giving them back.
/// </remarks>
public sealed class MeleeFistsEvent : PerPawnEffectEvent {
	public MeleeFistsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "melee_fists";

	private const string Disarm = "modifier_citadel_disarmed";
	// What a shop zone gives a player and buying needs; taken away during the event.
	private const string InShop = "modifier_citadel_in_shop";
	private float _nextShopCheck;

	private sealed record StashedItem(string Name, bool Enhanced, bool Corrupted, EAbilitySlot ImbuedInto, Stacks.Snapshot Stacks);

	// slot -> the items put away, and the melee items handed out
	private readonly Dictionary<int, (List<StashedItem> Stash, List<string> Given)> _inventories = new();
	// slot -> the silence and disarm we applied
	private readonly Dictionary<int, List<CBaseModifier>> _applied = new();
	private string? _silence; // first configured silence modifier the game accepts
	private bool _silenceWarned;

	public override bool CanStart() => Config.MeleeItems.Count > 0;

	public override bool WantsFrameTick => true;

	/// <summary>
	/// No shopping: whoever is standing in a shop loses the in-shop state (re-checked every 0.1 s,
	/// since walking into a shop gives it back) and has the shop closed on their screen.
	/// </summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextShopCheck) return;
		_nextShopCheck = now + 0.1f;
		foreach (var pawn in pawns) {
			if (pawn.ModifierProp?.HasModifier(InShop) != true) continue;
			// Bounded: should the game only mark it for removal, an open loop would never end.
			for (int i = 0; i < 4 && pawn.RemoveModifier(InShop); i++) { }
			NetMessages.Send(new CCitadelUserMsg_ForceShopClosed(), RecipientFilter.Single(SlotOf(pawn)));
		}
	}

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_nextShopCheck = 0f;
		_inventories.Clear();
		_applied.Clear();
		base.Start(pawns); // calls Tick
	}

	// Inventories are swapped once per player (late joiners included); silence and disarm are
	// re-applied after each respawn by the base class.
	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			int slot = SlotOf(pawn);
			if (slot < 0 || _inventories.ContainsKey(slot)) continue;
			_inventories[slot] = (Stash(pawn), Equip(pawn));
		}
		base.Tick(pawns);
	}

	private static List<StashedItem> Stash(CCitadelPlayerPawn pawn) {
		var stash = new List<StashedItem>();
		foreach (var item in pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).ToList()) {
			int bits = item.UpgradeBits;
			var imbued = item.ImbuedAbilities.FirstOrDefault() is { } target
				? Kits.Slots.FirstOrDefault(s => pawn.AbilityComponent.GetAbilityBySlot(s)?.AbilityName == target, EAbilitySlot.Invalid)
				: EAbilitySlot.Invalid;
			stash.Add(new StashedItem(item.AbilityName,
				(bits & (int)UpgradeFlags.Enhanced) != 0,
				(bits & (int)UpgradeFlags.Corrupted) != 0,
				imbued, Stacks.Capture(pawn, item)));
			pawn.RemoveItem(item.AbilityName);
		}
		return stash;
	}

	private List<string> Equip(CCitadelPlayerPawn pawn) {
		var given = new List<string>();
		foreach (var item in Config.MeleeItems.Distinct()) {
			if (pawn.AbilityComponent.FindAbilityByName(item) != null) continue;
			if (pawn.AddItem(item, Config.MeleeItemsEnhanced) != null) given.Add(item);
			else Console.WriteLine($"[Chaos] melee_fists: could not give {item} to {pawn.Controller?.PlayerName}");
		}
		return given;
	}

	private static void Unstash(CCitadelPlayerPawn pawn, List<StashedItem> stash) {
		foreach (var s in stash) {
			if (pawn.AbilityComponent.FindAbilityByName(s.Name) != null) continue; // bought again meanwhile
			var item = s.ImbuedInto != EAbilitySlot.Invalid
				? pawn.AddItem(s.Name, s.ImbuedInto, s.Enhanced, s.Corrupted) ?? pawn.AddItem(s.Name, s.Enhanced, s.Corrupted)
				: pawn.AddItem(s.Name, s.Enhanced, s.Corrupted);
			if (item == null) {
				Console.WriteLine($"[Chaos] melee_fists: could not give {pawn.Controller?.PlayerName} back {s.Name}");
				continue;
			}
			Stacks.Restore(pawn, item, s.Stacks);
		}
	}

	protected override void Apply(CCitadelPlayerPawn pawn) {
		float duration = Math.Max(Config.IntervalSeconds, Config.BonusDurationSeconds) + 10f;
		var mods = new List<CBaseModifier>();
		if (Add(pawn, Disarm, duration) is { } disarm) mods.Add(disarm);
		if (AddSilence(pawn, duration) is { } silence) mods.Add(silence);
		_applied[SlotOf(pawn)] = mods;
	}

	/// <summary>The game has no stand-alone silence modifier; try the configured ones in order.</summary>
	private CBaseModifier? AddSilence(CCitadelPlayerPawn pawn, float duration) {
		if (_silence != null) return Add(pawn, _silence, duration);
		foreach (var name in Config.SilenceModifiers) {
			if (Add(pawn, name, duration) is not { } mod) continue;
			_silence = name;
			Console.WriteLine($"[Chaos] melee_fists: silencing with {name}");
			return mod;
		}
		if (!_silenceWarned) {
			_silenceWarned = true;
			Console.WriteLine("[Chaos] melee_fists: none of SilenceModifiers worked; players keep their abilities");
		}
		return null;
	}

	private static CBaseModifier? Add(CCitadelPlayerPawn pawn, string name, float duration) {
		using var kv = new KeyValues3();
		kv.SetFloat("duration", duration);
		return pawn.AddModifier(name, kv, caster: pawn);
	}

	protected override void Remove(CCitadelPlayerPawn pawn) {
		if (!_applied.Remove(SlotOf(pawn), out var mods)) return;
		var live = pawn.ModifierProp?.Modifiers.Select(m => m.Handle).ToHashSet() ?? [];
		foreach (var mod in mods)
			if (live.Contains(mod.Handle)) pawn.RemoveModifier(mod);
	}

	public override void OnPlayerLeft(int slot) {
		base.OnPlayerLeft(slot);
		_inventories.Remove(slot);
		_applied.Remove(slot);
	}

	public override void End() {
		base.End();
		foreach (var (slot, (stash, given)) in _inventories) {
			var pawn = PawnOf(slot);
			if (pawn == null || !pawn.IsValid) continue;
			foreach (var item in given) pawn.RemoveItem(item);
			Unstash(pawn, stash);
		}
		_inventories.Clear();
		_applied.Clear();
	}
}
