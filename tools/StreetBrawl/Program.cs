using System.Text.Json;
using SteamDatabase.ValvePak;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

if (args.Length != 3) throw new ArgumentException("Expected: base pak01_dir.vpk, lab.json, new output directory");
var settings = BrawlSettings.Read(args[1]);
var dest = Path.GetFullPath(args[2]);
if (Directory.Exists(dest)) throw new IOException("Use a new staging directory, outside the game.");
using var pak = new Package();
pak.Read(args[0]);
using var output = new Package();
int[][] tiers = [];
var summary = "标准模式";
if (!settings.Standard) WriteBrawl();
bool ordinary = !settings.Standard && (settings.ItemWeights.Count > 0 || settings.Chances.Keys.Any(k => !k.StartsWith("Enhanced.")));
if (ordinary || settings.BrokerWeights.Count > 0) WriteItems(ordinary);
Directory.CreateDirectory(dest);
output.Write(Path.Combine(dest, "pak01_dir.vpk"));
File.WriteAllText(Path.Combine(dest, "lab.json"), JsonSerializer.Serialize(settings));
Console.WriteLine($"{summary}, 圣诞权重 {settings.BrokerWeights.Count} 项");

void WriteBrawl() {
	const string path = "scripts/generic_data.vdata_c";
	pak.ReadEntry(pak.FindEntry(path) ?? throw new InvalidDataException(path), out var bytes);
	using var resource = new Resource { FileName = path };
	using var source = new MemoryStream(bytes);
	resource.Read(source);
	var mode = ((BinaryKV3)resource.DataBlock!).Data.Root["m_StreetBrawl"];
	const string corruption = "m_iCorruptItemRound";
	if (settings.CorruptionMode) {
		if (!mode.ContainsKey(corruption)) throw new InvalidDataException("当前游戏版本不支持乱斗异化");
		mode[corruption] = 5;
	}
	// The Broker hand has its own per-round tier schedule outside the ordinary draft list.
	const string brokerTiers = "m_vecChristmasBrokerTierPerRound";
	string?[] Schedule(KVObject data) => data.ContainsKey(brokerTiers)
		? data[brokerTiers].Values.Select(x => (string?)x).ToArray() : [];
	var nativeSchedule = Schedule(mode);
	var rounds = mode["m_vecItemDraftRoundsPerGameRound"];
	var rolls = KVObject.Array();

	var pending = new Dictionary<string, float>(settings.Weights);
	void Override(KVObject map, string key, string id) {
		if (!pending.Remove(id, out float value)) return;
		if (!map.ContainsKey(key) || !float.IsFinite(value) || value is < 0 or > 10000)
			throw new InvalidDataException($"Invalid weight {id}");
		map[key] = value;
	}
	void Table(KVObject map, string prefix) {
		foreach (var key in map.Keys.ToArray()) Override(map, key, prefix + "." + key);
		if (!map.Values.Any(v => v.ToSingle() > 0)) throw new InvalidDataException($"All weights zero: {prefix}");
	}
	var buckets = mode["m_mapItemTierToItemDraftBuckets"];
	foreach (var tier in buckets.Keys) Table(buckets[tier]["m_mapBuckets"], tier);
	var gold = mode["m_vecGoldPerRound"];
	if (gold.Count != rounds.Count) throw new InvalidDataException("Original Souls schedule changed");
	var scaled = KVObject.Array();
	var times = mode["m_vecBuyTime"];
	if (rounds.Count != times.Count || rounds.Count != 5) throw new InvalidDataException("Street Brawl round data changed");
	for (int i = 0; i < rounds.Count; i++) {
		var round = rounds[i];
		Table(round["m_chanceRare"], $"Rare.{i}");
		Table(round["m_chanceEnhanced"], $"Enhanced.{i}");
		var hands = round["m_vecItemDraftRounds"];
		if (hands.Count != 3) throw new InvalidDataException("Original draft format changed");
		scaled.Add(times[i].ToSingle() * settings.Hands / hands.Count);
		rolls.Add(settings.UnlimitedRerolls ? Math.Max(1, settings.Rerolls) : settings.Rerolls);
		for (int j = 0; j < hands.Count; j++) {
			var hand = hands[j];
			Override(hand, "m_flRareWeight", $"HandRare.{i}.{j}");
			if (settings.Picks == 1) continue;
			var draft = new KVObject();
			draft.Add("m_nDrafts", settings.Picks);
			draft.Add("m_nOptionsToRoll", 3);
			hand["m_DraftParams"] = draft;
		}
		if (hands.Values.Any(h => h.ContainsKey("m_flRareWeight")) &&
		    !hands.Values.Any(h => h.ContainsKey("m_flRareWeight") && h["m_flRareWeight"].ToSingle() > 0))
			throw new InvalidDataException($"All weights zero: HandRare.{i}");
		// Start from the actual game schedule, including repeated hand 3 for extra picks.
		int? target = settings.Budget(i);
		if (settings.Hands == hands.Count && target == null) continue;
		int[] native = Enumerable.Range(0, settings.Hands).Select(j =>
			int.Parse(((string)hands[Math.Min(j, 2)]["m_eNormalModTier"]!).Split('_').Last())).ToArray();
		int[] plan = target is int amount ? settings.Plan(native, amount) : native;
		var configured = KVObject.Array();
		for (int j = 0; j < settings.Hands; j++) {
			var sourceHand = hands[Math.Min(j, 2)];
			var hand = new KVObject();
			foreach (var key in sourceHand.Keys) hand.Add(key, sourceHand[key]);
			if (plan[j] != native[j]) {
				int tier = plan[j];
				hand["m_eNormalModTier"] = $"EModTier_{tier}";
				hand["m_eRareModTier"] = $"EModTier_{tier + 1}";
			}
			configured.Add(hand);
		}
		round["m_vecItemDraftRounds"] = configured;
	}
	if (pending.Count != 0) throw new InvalidDataException($"Unknown weights: {string.Join(", ", pending.Keys)}");
	mode["m_vecBuyTime"] = scaled;
	mode["m_vecItemDraftRerollsPerRound"] = rolls;
	using var binary = new MemoryStream();
	resource.Serialize(binary);
	binary.Position = 0;
	using var check = new Resource { FileName = path };
	check.Read(binary);
	var savedMode = ((BinaryKV3)check.DataBlock!).Data.Root["m_StreetBrawl"];
	if (settings.CorruptionMode && savedMode[corruption].ToInt32() != 5)
		throw new InvalidDataException("异化选物回合校验失败");
	if (!nativeSchedule.SequenceEqual(Schedule(savedMode)))
		throw new InvalidDataException("圣诞选物回合校验失败");
	var saved = savedMode["m_vecItemDraftRoundsPerGameRound"];
	for (int i = 0; i < rounds.Count; i++) {
		if (savedMode["m_vecGoldPerRound"][i].ToInt32() != gold[i].ToInt32())
			throw new InvalidDataException("Round Souls did not round-trip");
		for (int j = 0; j < settings.Hands; j++) {
			var actual = saved[i]["m_vecItemDraftRounds"][j];
			var expected = rounds[i]["m_vecItemDraftRounds"][j];
			foreach (string key in new[] { "m_eNormalModTier", "m_eRareModTier" })
				if ((string?)actual[key] != (string?)expected[key])
					throw new InvalidDataException($"Draft tier did not round-trip: {i}.{j}");
		}
		if (savedMode["m_vecBuyTime"][i].ToSingle() != scaled[i].ToSingle() ||
		    savedMode["m_vecItemDraftRerollsPerRound"][i].ToSingle() != rolls[i].ToSingle())
			throw new InvalidDataException("Draft timing or rerolls did not round-trip");
	}
	if (saved.Count != rounds.Count || saved.Values.Any(r => r["m_vecItemDraftRounds"].Count != settings.Hands))
		throw new InvalidDataException("Draft did not round-trip");
	output.AddFile(path, binary.ToArray());
	tiers = saved.Values.Select(r => r["m_vecItemDraftRounds"].Values.Select(h => int.Parse(((string)h["m_eNormalModTier"]!).Split('_').Last())).ToArray()).ToArray();
	summary = $"{saved.Count} rounds, {settings.Hands} hands, {settings.Picks} picks, {scaled[0].ToSingle():F2}s";
}

void WriteItems(bool ordinary) {
	const string abilities = "scripts/abilities.vdata_c";
	pak.ReadEntry(pak.FindEntry(abilities) ?? throw new InvalidDataException(abilities), out var data);
	using var defs = new Resource { FileName = abilities };
	using var buffer = new MemoryStream(data);
	defs.Read(buffer);
	var root = ((BinaryKV3)defs.DataBlock!).Data.Root;
	var items = new Dictionary<string, int>();
	bool Flag(KVObject item, string key) => item.ContainsKey(key) && ((string?)item[key])?.ToLowerInvariant() is "true" or "1";
	int Tier(KVObject value) => int.Parse(((string)value!).Split('_').Last());
	const string brokerTier = "m_eChristmasBrokerTier", weight = "m_flChristmasBrokerOfferWeight";
	var eligible = new Dictionary<string, int>();
	foreach (var name in root.Keys.Where(k => k.StartsWith("upgrade_"))) {
		var item = root[name];
		if (item.ContainsKey(brokerTier)) {
			if (!Flag(item, "m_bChristmasBrokerUnfinished") && !Flag(item, "m_bDisabled") &&
			    !Flag(item, "m_bInDevelopment") && !Flag(item, "m_bNotPurchasable") &&
			    (settings.Standard || !Flag(item, "m_bChristmasBrokerDisabledInStreetBrawl")))
				eligible[name] = Tier(item[brokerTier]);
			continue;
		}
		if (!ordinary || Flag(item, "m_bNotPurchasable") || !item.ContainsKey("m_iItemTier") || !item.ContainsKey("m_strShopIconLarge") ||
		    !item.ContainsKey("m_eItemSlotType") || (string?)item["m_eItemSlotType"] is not
		    ("EItemSlotType_WeaponMod" or "EItemSlotType_Armor" or "EItemSlotType_Tech") ||
		    Flag(item, "m_bDisabled") || Flag(item, "m_bInDevelopment")) continue;
		items[name] = Tier(item["m_iItemTier"]);
	}
	if (settings.BrokerWeights.Count > 0) {
		// A percentage scales the native relative weight, including low-frequency items.
		// The engine retains its shop, tier schedule, special offers and team restrictions.
		var expected = new Dictionary<string, float>();
		foreach (var (name, percent) in settings.BrokerWeights) {
			if (!eligible.ContainsKey(name)) throw new InvalidDataException($"当前模式的圣诞商店不提供 {name}，请还原圣诞物品权重");
			var item = root[name];
			float original = item.ContainsKey(weight) ? item[weight].ToSingle() : 1f;
			expected[name] = original * percent / 100f;
			item[weight] = expected[name];
		}
		foreach (int tier in Enumerable.Range(1, 4)) {
			int available = eligible.Count(p => p.Value == tier && !Flag(root[p.Key], "m_bChristmasBrokerOfferedToTrailingTeamOnly")
				&& !Flag(root[p.Key], "m_bChristmasBrokerOfferedToOnePlayerPerTeam") && settings.BrokerWeights.GetValueOrDefault(p.Key, 100) > 0);
			if (available < 3) throw new InvalidDataException($"圣诞 T{tier} 至少保留 3 件无队伍限制的物品");
		}
		using var binary = new MemoryStream();
		defs.Serialize(binary);
		binary.Position = 0;
		using var check = new Resource { FileName = abilities };
		check.Read(binary);
		var saved = ((BinaryKV3)check.DataBlock!).Data.Root;
		if (saved.Count != root.Count || expected.Any(p => saved[p.Key][weight].ToSingle() != p.Value))
			throw new InvalidDataException("圣诞物品权重写入校验失败");
		output.AddFile(abilities, binary.ToArray());
	}
	if (!ordinary) return;
	foreach (var name in settings.ItemWeights.Keys)
		if (!items.ContainsKey(name)) throw new InvalidDataException($"当前游戏版本的乱斗物品池中没有 {name}");
	if (Enumerable.Range(1, 5).Any(t => items.Count(p => p.Value == t && settings.ItemWeights.GetValueOrDefault(p.Key, 100) > 0) < 3))
		throw new InvalidDataException("每个物品等级至少保留 3 件可选物品");

	Directory.CreateDirectory(dest);
	// The game owns active slots. Custom bonuses only use ordinary passive items.
	var bonus = items.Keys.Where(k => items[k] is >= 1 and <= 4 && root[k].ContainsKey("m_eAbilityActivation") &&
		(string?)root[k]["m_eAbilityActivation"] == "CITADEL_ABILITY_ACTIVATION_PASSIVE").ToArray();
	var components = items.Keys.Where(k => root[k].ContainsKey("m_vecComponentItems")).ToDictionary(
		k => k, k => root[k]["m_vecComponentItems"].Values.Select(v => v.ToString()).Where(items.ContainsKey).ToArray());
	File.WriteAllText(Path.Combine(dest, "pool.json"), JsonSerializer.Serialize(new {
		Items = items, Tiers = tiers, Bonus = bonus, Components = components
	}));
}
