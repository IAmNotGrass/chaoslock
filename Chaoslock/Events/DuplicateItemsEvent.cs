using System.Numerics;
using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock.Events;

public sealed class DuplicateItemsEvent : ChaosEvent {
	public DuplicateItemsEvent(ChaosConfig config) : base(config) { }
	public override string Id => "duplicate_items";

	private static readonly int[] PricePerTier = [0, 800, 1600, 3200, 6400, 9999];
	private static readonly SchemaAccessor<bool> InShop = new("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8);
	private static readonly SchemaAccessor<bool> ShopOpen = new("CCitadelPlayerPawn"u8, "m_bHasShopOpen"u8);
	private readonly HashSet<int> _notified = new();

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_notified.Clear();
		Tick(pawns);
	}

	public override void End() => _notified.Clear();

	public override void OnPlayerLeft(int slot) => _notified.Remove(slot);

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		foreach (var pawn in pawns) {
			if (pawn.Controller is not { IsBot: false, Slot: >= 0 } player || _notified.Contains(player.Slot)
				|| !ShopOpen.Get(pawn.Handle) || !CanShop(pawn)) continue;
			_notified.Add(player.Slot);
			Hud.Announce("重复购买", "已有商品右键再买一件，左键出售", player.Recipients);
		}
	}

	private static bool CanShop(CCitadelPlayerPawn pawn) {
		if (!pawn.IsValid || !pawn.IsAlive) return false;
		if (InShop.Get(pawn.Handle)) return true;
		// A friendly fountain permits purchases even when the shop trigger flag is unset.
		bool friendly = false, fountain = false;
		foreach (var mod in pawn.ModifierProp?.Modifiers ?? []) {
			switch (mod.SubclassVData?.Name) {
				case "modifier_citadel_in_friendly_base": friendly = true; break;
				case "modifier_citadel_in_fountain": fountain = true; break;
			}
			if (friendly && fountain) return true;
		}
		return false;
	}

	private static Schema.CitadelItemVData? Data(CCitadelBaseAbility item) =>
		item.SubclassVData is { } v ? SchemaObject.At<Schema.CitadelItemVData>(v.Handle) : null;

	private static int Price(Schema.CitadelItemVData? data) {
		int tier = data == null ? 0 : (int)data.m_iItemTier;
		return tier > 0 && tier < PricePerTier.Length ? PricePerTier[tier] : 0;
	}

	// Chaoslock forwards commands only to active rules and events.
	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		if (command != "quickbuy" || !RebuyCommand.TryGetOwnedItem(args, out uint token)
			|| player.GetHeroPawn() is not { IsValid: true } pawn || !ShopOpen.Get(pawn.Handle) || !CanShop(pawn))
			return HookResult.Continue;

		DuplicateItemUpgrades.Finish(player.Slot);
		var owned = pawn.AbilityComponent.Abilities.FirstOrDefault(a => a.IsValid && a.IsItem &&
			MurmurHash2.HashLowerCase(a.AbilityName, 0x31415926) == token);
		if (owned == null) return HookResult.Continue;

		// Even a failed rebuy must not enqueue an accidental sale.
		try {
			Hud.Announce("重复购买", Purchase(pawn, owned.AbilityName), player.Recipients, 1.8f);
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] duplicate_items: quickbuy failed: {ex}");
		}
		return HookResult.Stop;
	}

	private static string Purchase(CCitadelPlayerPawn pawn, string name) {
		var items = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).ToList();
		var owned = items.FirstOrDefault(a => a.AbilityName == name);
		if (owned == null) return "你已没有这件物品";
		var data = Data(owned);
		if (ItemSlots.IsBroker(owned.UpgradeBits) || data is { m_bNotPurchasable: true } ||
		    data is { m_eChristmasBrokerTier: > Schema.EModTier_t.EModTier_Invalid }) return "这件物品无法重购";
		int price = Price(data);
		if (price == 0) return "这件物品已不可购买";
		if (pawn.GetCurrency(ECurrencyType.EGold) < price) return "魂不足";
		var team = Entities.ByDesignerName("citadel_team_manager").FirstOrDefault(t => t.TeamNum == pawn.TeamNum);
		int flex = team == null ? 0 : team.GetField<ushort>("CCitadelTeam"u8, "m_nFlexSlotsUnlocked"u8) & 15;
		if (items.Count(a => !ItemSlots.IsBroker(a.UpgradeBits)) >= 8 + BitOperations.PopCount((uint)flex)) return "物品栏已满";
		if (ItemSlots.IsActive(owned.AbilitySlot) && items.Count(a => ItemSlots.IsActive(a.AbilitySlot)) >= ItemSlots.ActiveCapacity()) return "主动道具栏已满";
		bool enhanced = (owned.UpgradeBits & (int)UpgradeFlags.Enhanced) != 0;
		bool corrupted = (owned.UpgradeBits & (int)UpgradeFlags.Corrupted) != 0;
		var target = EAbilitySlot.Invalid;
		if (owned.CanBeImbued) {
			target = Kits.Slots.FirstOrDefault(slot => owned.ImbuedAbilities.Contains(
				pawn.AbilityComponent.GetAbilityBySlot(slot)?.AbilityName ?? ""), EAbilitySlot.Invalid);
			if (target == EAbilitySlot.Invalid) return "请先给原物品选择技能";
		}
		var added = DuplicateItemPassives.Buy(pawn, owned, target, enhanced, corrupted);
		if (added == null) return "添加物品失败";
		pawn.ModifyCurrency(ECurrencyType.EGold, -price, ECurrencySource.EItemPurchase, spendOnly: true);
		Kits.ShowPurchase(pawn, name);
		Console.WriteLine($"[Chaos] duplicate_items: bought copy {items.Count(a => a.AbilityName == name) + 1} of {name} for {price}");
		return $"已买一件，花费 {price} 魂";
	}

	// Native selling can remove every copy. After a duplicate purchase, sell one entity per click.
	public static HookResult SellOneCopy(CCitadelPlayerController player, string[] args) {
		if (args.Length < 2 || player.GetHeroPawn() is not { IsValid: true } pawn) return HookResult.Continue;
		string name = args[1];
		var copies = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem && a.AbilityName == name).ToList();
		if (copies.Count < 2) return HookResult.Continue;
		int refund = Price(Data(copies[^1])) / 2;
		if (!CanShop(pawn) || refund == 0 || !pawn.RemoveAbility(copies[^1])) return HookResult.Stop;
		pawn.ModifyCurrency(ECurrencyType.EGold, refund, ECurrencySource.EItemSale);
		Console.WriteLine($"[Chaos] duplicate_items: sold one of {copies.Count} {name} for {refund}");
		return HookResult.Stop;
	}
}
