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
/// The shop offers only Sell on an item you own, and that's the client's own decision: it goes by
/// the controller's owned-items list, which also feeds the inventory display and which the game
/// keeps refilling (emptying it made items blink in and out). So during the event that Sell click
/// (a bare "sellitem X") buys a copy instead.
///
/// The game's sell removed every copy at once, so selling an item you have more than one of is
/// handled here too, at any time (copies outlive the event): one copy goes, for half its price.
/// </remarks>
public sealed class DuplicateItemsEvent : ChaosEvent {
	public DuplicateItemsEvent(ChaosConfig config) : base(config) { }

	public override string Id => "duplicate_items";

	// generic_data m_nItemPricePerTier, by EModTier (1-5).
	private static readonly int[] PricePerTier = [0, 800, 1600, 3200, 6400, 9999];
	private static readonly SchemaAccessor<int> _tier = new("CitadelItemVData"u8, "m_iItemTier"u8);
	private static readonly SchemaAccessor<bool> _inShop = new("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8);
	private int _logged;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) => _logged = 0;
	public override void End() { }

	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		// Which shop/inventory action sends what (two sell forms exist: "sellitem X" and "sellitem X 1 1").
		if (command is "buyitem" or "sellitem" && _logged < 20) Log($"duplicate_items: {player.PlayerName} sent \"{string.Join(' ', args)}\"");
		// The shop shows only Sell on an owned item, and clicking it sends a bare "sellitem X"
		// (logged): during the event that click buys another copy. The other form, "sellitem X 1 1",
		// is left to sell.
		bool shopClick = command == "sellitem" && args.Length == 2;
		if (!(command == "buyitem" || shopClick) || args.Length < 2) return HookResult.Continue;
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

	private static int _soldLogged;

	/// <summary>
	/// sellitem for an item the player has two or more of: removes one copy and pays half its
	/// price, instead of the game's sell, which took every copy. Runs whether or not the event does.
	/// </summary>
	public static HookResult SellOneCopy(CCitadelPlayerController player, string[] args) {
		if (args.Length < 2 || player.GetHeroPawn() is not { IsValid: true } pawn) return HookResult.Continue;
		string item = args[1];
		var copies = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.AbilityName == item).ToList();
		if (copies.Count < 2) return HookResult.Continue;
		int tier = copies[^1].SubclassVData is { } vdata ? _tier.Get(vdata.Handle) & 0xff : 0;
		int refund = tier is > 0 and < 6 ? PricePerTier[tier] / 2 : 0;
		if (!pawn.RemoveAbility(copies[^1])) return HookResult.Continue;
		if (refund > 0) pawn.ModifyCurrency(ECurrencyType.EGold, refund, ECurrencySource.EItemSale);
		if (_soldLogged++ < 20) Console.WriteLine($"[Chaos] duplicate_items: {player.PlayerName} sold one of {copies.Count} {item} for {refund}");
		return HookResult.Stop;
	}

	private void Log(string line) {
		if (_logged++ < 20) Console.WriteLine("[Chaos] " + line);
	}
}
