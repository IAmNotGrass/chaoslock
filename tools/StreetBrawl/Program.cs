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
const string path = "scripts/generic_data.vdata_c";
pak.ReadEntry(pak.FindEntry(path) ?? throw new InvalidDataException(path), out var bytes);
using var resource = new Resource { FileName = path };
using var source = new MemoryStream(bytes);
resource.Read(source);
var mode = ((BinaryKV3)resource.DataBlock!).Data.Root["m_StreetBrawl"];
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
	// Reuse the last native tier so an extra hand never drops back to a cheaper tier.
	while (hands.Count < settings.Hands) hands.Add(hands[2]);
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
var saved = savedMode["m_vecItemDraftRoundsPerGameRound"];
for (int i = 0; i < rounds.Count; i++) {
	if (savedMode["m_vecBuyTime"][i].ToSingle() != scaled[i].ToSingle() ||
	    savedMode["m_vecItemDraftRerollsPerRound"][i].ToSingle() != rolls[i].ToSingle())
		throw new InvalidDataException("Draft timing or rerolls did not round-trip");
}
if (saved.Count != rounds.Count || saved.Values.Any(r => r["m_vecItemDraftRounds"].Count != settings.Hands))
	throw new InvalidDataException("Draft did not round-trip");

// Tier and individual item overrides share the same replacement pool. Read the installed game's
// shop catalogue and normal draft tiers rather than shipping item data.
if (settings.ItemWeights.Count > 0 || settings.Chances.Keys.Any(k => !k.StartsWith("Enhanced."))) {
	const string abilities = "scripts/abilities.vdata_c";
	pak.ReadEntry(pak.FindEntry(abilities) ?? throw new InvalidDataException(abilities), out var data);
	using var defs = new Resource { FileName = abilities };
	using var buffer = new MemoryStream(data);
	defs.Read(buffer);
	var root = ((BinaryKV3)defs.DataBlock!).Data.Root;
	var items = new Dictionary<string, int>();
	bool Flag(KVObject item, string key) => item.ContainsKey(key) && ((string?)item[key])?.ToLowerInvariant() is "true" or "1";
	int Tier(KVObject value) => int.Parse(((string)value!).Split('_').Last());
	foreach (var name in root.Keys.Where(k => k.StartsWith("upgrade_"))) {
		var item = root[name];
		if (!item.ContainsKey("m_iItemTier") || !item.ContainsKey("m_strShopIconLarge") ||
		    !item.ContainsKey("m_eItemSlotType") || (string?)item["m_eItemSlotType"] is not
		    ("EItemSlotType_WeaponMod" or "EItemSlotType_Armor" or "EItemSlotType_Tech") ||
		    Flag(item, "m_bDisabled") || Flag(item, "m_bInDevelopment")) continue;
		items[name] = Tier(item["m_iItemTier"]);
	}
	foreach (var name in settings.ItemWeights.Keys)
		if (!items.ContainsKey(name)) throw new InvalidDataException($"当前游戏版本的乱斗物品池中没有 {name}");
	if (Enumerable.Range(1, 5).Any(t => items.Count(p => p.Value == t && settings.ItemWeights.GetValueOrDefault(p.Key, 100) > 0) < 3))
		throw new InvalidDataException("每个物品等级至少保留 3 件可选物品");
	var tiers = rounds.Values.Select(r => r["m_vecItemDraftRounds"].Values.Select(h => Tier(h["m_eNormalModTier"])).ToArray()).ToArray();
	Directory.CreateDirectory(dest);
	File.WriteAllText(Path.Combine(dest, "pool.json"), JsonSerializer.Serialize(new { Items = items, Tiers = tiers }));
}
Directory.CreateDirectory(dest);
using var output = new Package();
output.AddFile(path, binary.ToArray());
output.Write(Path.Combine(dest, "pak01_dir.vpk"));
File.WriteAllText(Path.Combine(dest, "lab.json"), JsonSerializer.Serialize(settings));
Console.WriteLine($"{saved.Count} rounds, {settings.Hands} hands, {settings.Picks} picks, {scaled[0].ToSingle():F2}s, {settings.Weights.Count + settings.Chances.Count + settings.ItemWeights.Count} overrides");
