using DeadworksManaged.Api;

namespace Chaoslock.Events;

/// <summary>
/// While it runs, an item you already own can be bought again in the shop: another copy, at the
/// item's tier price. Copies stay after the event (they were paid for).
/// </summary>
/// <remarks>
/// The game itself refuses buyitem for an item you own (tested: no souls taken, nothing added),
/// so that command is handled here: souls are spent as a purchase and the item is added with
/// AddItem, which does give a second copy. Whether copies stack depends on the item: tested,
/// Extra Health added its health once per copy, while Healing Rite copies replaced each other's
/// effect. Anything not owned yet goes through the game's normal purchase.
///
/// The shop shows Sell instead of Buy on an item you own. Selling still works from the inventory
/// in the corner, so while the event runs each player's owned-items list (what the shop goes by,
/// <see cref="OwnedUpgrades"/>) is kept empty, and rebuilt from the inventory at the end.
/// </remarks>
public sealed class DuplicateItemsEvent : ChaosEvent {
	public DuplicateItemsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "duplicate_items";

	// generic_data m_nItemPricePerTier, by EModTier (1-5).
	private static readonly int[] PricePerTier = [0, 800, 1600, 3200, 6400, 9999];
	private static readonly SchemaAccessor<int> _tier = new("CitadelItemVData"u8, "m_iItemTier"u8);
	private static readonly SchemaAccessor<bool> _inShop = new("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8);
	private int _logged;

	// Players whose owned-items list this event emptied.
	private readonly Dictionary<int, CCitadelPlayerController> _emptied = new();
	private float _nextCheck;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_logged = 0;
		_emptied.Clear();
		_nextCheck = 0;
	}

	public override bool WantsFrameTick => true;

	/// <summary>Empties each player's owned-items list, again whenever the game refills it (a purchase).</summary>
	public override void FrameTick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		float now = GlobalVars.CurTime;
		if (now < _nextCheck) return;
		_nextCheck = now + 0.1f;
		foreach (var pawn in pawns) {
			if (pawn.Controller is not { } c || SlotOf(pawn) is var slot && slot < 0) continue;
			var ids = OwnedUpgrades.Read(c);
			if (ids.Length == 0) continue;
			if (!_emptied.ContainsKey(slot) && _logged < 20) {
				int items = pawn.AbilityComponent.Abilities.Count(IsItem);
				Log($"duplicate_items: {c.PlayerName} owned-items list had {ids.Length} entries, inventory {items} items");
			}
			if (OwnedUpgrades.Write(c, [])) _emptied[slot] = c;
		}
	}

	public override void End() {
		foreach (var (slot, c) in _emptied) {
			if (!c.IsValid || PawnOf(slot) is not { IsValid: true } pawn) continue;
			var ids = pawn.AbilityComponent.Abilities.Where(IsItem)
				.Select(a => MurmurHash2.HashLowerCase(a.AbilityName, 0x31415926)).ToList();
			OwnedUpgrades.Write(c, ids);
		}
		_emptied.Clear();
	}

	// By name: an item-only field read off a hero ability's data would be garbage.
	private static bool IsItem(CCitadelBaseAbility a) => a.IsValid && ItemInfo.Exists(a.AbilityName);

	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		if (command != "buyitem" || args.Length < 2) return HookResult.Continue;
		string item = args[1];
		if (player.GetHeroPawn() is not { IsValid: true } pawn) return HookResult.Continue;
		var owned = pawn.AbilityComponent.Abilities.FirstOrDefault(a => a.IsValid && a.AbilityName == item);
		if (owned == null) return HookResult.Continue; // first copy: the game's own purchase

		if (!_inShop.Get(pawn.Handle)) return HookResult.Stop;
		int tier = owned.SubclassVData is { } vdata ? _tier.Get(vdata.Handle) & 0xff : 0;
		if (tier <= 0 || tier >= PricePerTier.Length) {
			Log($"duplicate_items: {item} has tier {tier}, not sold again");
			return HookResult.Stop;
		}
		int price = PricePerTier[tier];
		if (pawn.GetCurrency(ECurrencyType.EGold) < price) return HookResult.Stop;

		int before = pawn.AbilityComponent.Abilities.Count(a => a.IsValid && a.AbilityName == item);
		if (pawn.AddItem(item) == null) {
			Log($"duplicate_items: AddItem({item}) failed for {player.PlayerName}");
			return HookResult.Stop;
		}
		pawn.ModifyCurrency(ECurrencyType.EGold, -price, ECurrencySource.EItemPurchase, spendOnly: true);
		Kits.ShowPurchase(pawn, item);
		Log($"duplicate_items: {player.PlayerName} bought copy {before + 1} of {item} for {price}");
		return HookResult.Stop;
	}

	private void Log(string line) {
		if (_logged++ < 20) Console.WriteLine("[Chaos] " + line);
	}
}
