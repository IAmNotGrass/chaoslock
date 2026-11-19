using System.Numerics;
using System.Text.Json;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;
using DeadworksManaged.Game;

namespace Chaoslock.Events;

public sealed class DuplicateItemsEvent : ChaosEvent {
	public DuplicateItemsEvent(ChaosConfig config) : base(config) { }
	public override string Id => "duplicate_items";

	private static readonly Lazy<Dictionary<string, string>> ItemNames = new(LoadItemNames);

	private static Dictionary<string, string> LoadItemNames() {
		var names = new Dictionary<string, string>(StringComparer.Ordinal);
		var directory = Path.Combine(AppContext.BaseDirectory, "..", "..", "citadel",
			"resource", "localization", "citadel_gc_mod_names");
		try {
			var file = Path.Combine(directory, "citadel_gc_mod_names_schinese.txt");
			foreach (var line in File.ReadLines(file)) {
				var fields = line.TrimStart().Split('"');
				if (fields.Length >= 5 && fields[0].Length == 0 && string.IsNullOrWhiteSpace(fields[2]))
					names[fields[1]] = fields[3];
			}
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
			Console.WriteLine($"[Chaos] Could not read shop item names: {ex.Message}");
		}
		return names;
	}

	private static readonly int[] PricePerTier = [0, 800, 1600, 3200, 6400, 9999];
	private static readonly SchemaAccessor<bool> InShop = new("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8);
	private static readonly SchemaAccessor<bool> ShopOpen = new("CCitadelPlayerPawn"u8, "m_bHasShopOpen"u8);
	private const string PanelId = "chaoslock_rebuy";
	private static UIPanel Panel => UI.Panel(PanelId);

	private sealed record Offer(string Name, int Count, int Price, string Icon);
	private sealed class Visit {
		public bool Fallback;
		public Offer[]? Offers;
		public int Souls = -1;
	}

	private readonly Dictionary<int, Visit> _visits = new();
	private readonly Dictionary<int, (uint Pawn, uint Item, float Time)> _pingOffers = new();
	private readonly HashSet<int> _stockShop = new();
	private IHandle? _abilityPings, _shopPings;
	private bool _active;

	public override void Start(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		_active = true;
		Panel.On("buy", PurchaseClick);
		_abilityPings = NetMessages.HookIncoming<CCitadelClientMsg_AbilityPing>(e =>
			e.Message.HasPingedPlayerSlot && e.Message.PingedPlayerSlot >= 0 && e.Message.PingedPlayerSlot != e.SenderSlot
				? HookResult.Continue : ItemPing(e.SenderSlot, e.Message.PingedAbilityId));
		_shopPings = NetMessages.HookIncoming<CCitadelClientMsg_PingWheel>(e =>
			e.Message.PingWheelOptionId == (uint)Schema.CitadelPingWheelConcept_t.CITADEL_PING_HAVE_THIS_ITEM
				? ItemPing(e.SenderSlot, e.Message.PingedAbilityId) : HookResult.Continue);
		Tick(pawns);
	}

	public override void End() {
		_active = false;
		_abilityPings?.Cancel();
		_shopPings?.Cancel();
		_pingOffers.Clear();
		_stockShop.Clear();
		foreach (var slot in _visits.Keys.ToArray()) LeaveShop(slot);
	}

	public override void OnPlayerLeft(int slot) {
		_visits.Remove(slot);
		_pingOffers.Remove(slot);
		_stockShop.Remove(slot);
	}

	private HookResult ItemPing(int slot, uint id) {
		if (!_active || id == 0 || Players.FromSlot(slot) is not { } player ||
			player.GetHeroPawn() is not { } pawn || !CanShop(pawn) || !ShopOpen.Get(pawn.Handle)) return HookResult.Continue;
		var item = pawn.AbilityComponent.Abilities.FirstOrDefault(a => a.IsValid && a.IsItem &&
			MurmurHash2.HashLowerCase(a.AbilityName, 0x31415926) == id);
		if (item == null) return HookResult.Continue;
		float now = GlobalVars.CurTime;
		if (_pingOffers.TryGetValue(slot, out var offer) && offer.Pawn == pawn.EntityHandle && offer.Item == id && now - offer.Time < 4f) {
			if (now - offer.Time < 0.25f) return HookResult.Stop;
			_pingOffers.Remove(slot);
			DuplicateItemUpgrades.Finish(slot);
			Hud.Announce("重复购买", Purchase(pawn, item.AbilityName), player.Recipients);
		} else {
			int price = Price(Data(item));
			if (price == 0) return HookResult.Continue;
			_pingOffers[slot] = (pawn.EntityHandle, id, now);
			Hud.Announce("重复购买", $"4 秒内再标记一次，花 {price} 魂重购此物品", player.Recipients);
		}
		return HookResult.Stop;
	}

	private void LeaveShop(int slot) {
		if (_visits.Remove(slot) && Players.FromSlot(slot) is { } player)
			Panel.DestroyLayout(player.Recipients);
	}

	private static bool CanShop(CCitadelPlayerPawn pawn) => pawn.IsValid && pawn.IsAlive && InShop.Get(pawn.Handle);

	public override void Tick(IReadOnlyList<CCitadelPlayerPawn> pawns) {
		var present = new HashSet<int>();
		var open = new HashSet<int>();
		foreach (var pawn in pawns) {
			if (pawn.Controller is not { IsBot: false } player || !CanShop(pawn)) continue;
			if (ShopOpen.Get(pawn.Handle)) open.Add(player.Slot);
			if (!UI.HasClientBootstrap(player.Slot)) {
				if (open.Contains(player.Slot) && _stockShop.Add(player.Slot))
					Hud.Announce("重复购买", "标记自己的一件装备，再标记一次即可重购", player.Recipients);
				continue;
			}
			present.Add(player.Slot);
			if (!_visits.TryGetValue(player.Slot, out var visit)) {
				_visits[player.Slot] = visit = new();
				Panel.LoadXml(player.Recipients, "file://{resources}/layout/chaoslock_rebuy_shop.xml");
			}
			if (!visit.Fallback && UI.Addon(player.Slot, PanelId) == AddonState.Failed) {
				visit.Fallback = true;
				visit.Offers = null;
			}
			if (visit.Fallback && !ShopOpen.Get(pawn.Handle)) {
				if (visit.Offers != null) Panel.DestroyLayout(player.Recipients);
				visit.Offers = null;
				continue;
			}
			Refresh(player, pawn, visit);
		}
		foreach (int slot in _visits.Keys.Except(present).ToArray()) LeaveShop(slot);
		_stockShop.IntersectWith(open);
		foreach (int slot in _pingOffers.Keys.Except(open).ToArray()) _pingOffers.Remove(slot);
	}

	private static Schema.CitadelItemVData? Data(CCitadelBaseAbility item) =>
		item.SubclassVData is { } v ? SchemaObject.At<Schema.CitadelItemVData>(v.Handle) : null;

	private static int Price(Schema.CitadelItemVData? data) {
		int tier = data == null ? 0 : (int)data.m_iItemTier;
		return tier > 0 && tier < PricePerTier.Length ? PricePerTier[tier] : 0;
	}

	private static void Refresh(CCitadelPlayerController player, CCitadelPlayerPawn pawn, Visit visit) {
		var offers = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem)
			.GroupBy(a => a.AbilityName).OrderBy(g => g.Key, StringComparer.Ordinal)
			.Select(g => {
				var data = Data(g.First());
				return new Offer(g.Key, g.Count(), Price(data), data?.m_strShopIconLarge ?? "");
			}).Where(o => o.Price > 0).ToArray();
		int souls = pawn.GetCurrency(ECurrencyType.EGold);
		if (!visit.Fallback) {
			if (visit.Offers == null || !offers.SequenceEqual(visit.Offers)) {
				var cards = offers.Select(o => new { id = o.Name, name = DisplayName(o), icon = o.Icon, price = PriceLabel(o) });
				Panel.Set(player.Recipients, "cards", JsonSerializer.Serialize(cards));
				Panel.Set(player.Recipients, "status", offers.Length == 0 ? "暂无可重购的物品" : "点击物品购买一件");
			}
			if (visit.Offers == null || visit.Souls != souls) Panel.Set(player.Recipients, "wallet", $"{souls} 魂");
		} else if (visit.Offers == null || !offers.SequenceEqual(visit.Offers)) {
			Panel.BuildLayout(player.Recipients, Layout(offers, souls));
		} else if (visit.Souls != souls) {
			Panel.Set(player.Recipients, "wallet", $"{souls} 魂");
		}
		visit.Offers = offers;
		visit.Souls = souls;
	}

	private static string DisplayName(Offer o) => ItemNames.Value.GetValueOrDefault(o.Name) ?? o.Name.Replace("upgrade_", "").Replace('_', ' ');
	private static string PriceLabel(Offer o) => $"{o.Price} 魂 · 已有 {o.Count}";

	private static UINode Layout(Offer[] offers, int souls) {
		var box = UI.Vertical("window").WithStyles(("horizontal-align", "left"), ("vertical-align", "top"),
			("margin-left", "2%"), ("margin-top", "20%"),
			("background-color", "#181a1bfa"), ("padding", "16px"), ("max-height", "55%"), ("overflow", "squish scroll"));
		box.Add(UI.Horizontal().Add(UI.Label("heading", "重复购买").WithStyles(("font-size", "26px"), ("color", "#ffe4aa")),
			UI.Label("wallet", $"{souls} 魂").WithStyles(("margin-left", "22px"), ("color", "#a9ebbf"))));
		UIContainer? row = null;
		for (int i = 0; i < offers.Length; i++) {
			if (i % 2 == 0) box.Add(row = UI.Horizontal());
			var o = offers[i];
			var card = UI.Button($"item{i}", "", "buy", o.Name).WithStyles(("flow-children", "down"),
				("width", "150px"), ("padding", "7px"), ("margin", "3px"), ("background-color", "#33383c"))
				.WithHoverStyle("background-color", "#4e565a");
			if (o.Icon.Length > 0) card.Add(UI.Image($"icon{i}", o.Icon).WithStyles(("width", "44px"), ("height", "44px")));
			card.Add(UI.Label($"name{i}", DisplayName(o)).WithStyle("color", "#fff3dc"),
				UI.Label($"price{i}", PriceLabel(o)).WithStyle("color", "#d2cebf"));
			row!.Add(card);
		}
		return box.Add(UI.Label("status", offers.Length == 0 ? "暂无可重购的物品" : "点击物品购买一件").WithStyle("color", "#e6decf"));
	}

	private void PurchaseClick(UIEvent e) {
		var player = e.Caller;
		DuplicateItemUpgrades.Finish(player.Slot);
		string name = e.ArgAt(0);
		if (!_active || !_visits.TryGetValue(player.Slot, out var visit) ||
			visit.Offers?.Any(o => o.Name == name) != true || player.GetHeroPawn() is not { } pawn ||
			!CanShop(pawn) || !ShopOpen.Get(pawn.Handle)) return;
		string result = Purchase(pawn, name);
		Refresh(player, pawn, visit);
		Panel.Set(player.Recipients, "status", result);
	}

	public override HookResult OnClientCommand(CCitadelPlayerController player, string command, string[] args) {
		if (command != "buyitem" || args.Length < 2 || player.GetHeroPawn() is not { IsValid: true } pawn ||
			!pawn.AbilityComponent.Abilities.Any(a => a.IsValid && a.IsItem && a.AbilityName == args[1])) return HookResult.Continue;
		if (CanShop(pawn)) Purchase(pawn, args[1]);
		return HookResult.Stop;
	}

	private static string Purchase(CCitadelPlayerPawn pawn, string name) {
		var items = pawn.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).ToList();
		var owned = items.FirstOrDefault(a => a.AbilityName == name);
		if (owned == null) return "你已没有这件物品";
		int price = Price(Data(owned));
		if (price == 0) return "这件物品已不可购买";
		if (pawn.GetCurrency(ECurrencyType.EGold) < price) return "魂不足";
		var team = Entities.ByDesignerName("citadel_team_manager").FirstOrDefault(t => t.TeamNum == pawn.TeamNum);
		int flex = team == null ? 0 : team.GetField<ushort>("CCitadelTeam"u8, "m_nFlexSlotsUnlocked"u8) & 15;
		if (items.Count >= 8 + BitOperations.PopCount((uint)flex)) return "物品栏已满";
		if (owned.IsActiveItem && items.Count(a => a.IsActiveItem) >= 4) return "主动道具栏已满";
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
