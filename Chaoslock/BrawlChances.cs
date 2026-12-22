using System.Text.Json;
using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock;

// Applied once when a fresh native hand arrives, never on the second-pick refresh.
internal sealed class BrawlChances {
	private sealed record Pool(Dictionary<string, int> Items, int[][] Tiers);
	private readonly record struct Odds(int? Rare, int? Legendary, int? Enhanced);
	private readonly Odds[] rounds;
	private readonly Dictionary<uint, int> tiers = [];
	private readonly int[][] normals = [];
	private readonly Dictionary<uint, int> weights = [];
	private readonly HashSet<int> changedTiers = [];
	private readonly bool diagnostics;
	private static uint Token(string name) => MurmurHash2.HashLowerCase(name, 0x31415926);

	public BrawlChances(BrawlSettings rules, bool diagnostics) {
		this.diagnostics = diagnostics;
		int? Read(string key) => rules.Chances.TryGetValue(key, out int v) ? v : null;
		rounds = Enumerable.Range(0, 5).Select(i =>
			new Odds(Read($"Rare.{i}"), Read($"Legendary.{i}"), Read($"Enhanced.{i}"))).ToArray();
		foreach (var (name, weight) in rules.ItemWeights)
			if (weight != 100) weights[Token(name)] = weight;
		if (weights.Count == 0 && rounds.All(r => r.Rare == null && r.Legendary == null)) return;
		try {
			var path = Path.Combine(AppContext.BaseDirectory, "configs", "Chaoslock", "brawl-pool.json");
			var pool = JsonSerializer.Deserialize<Pool>(File.ReadAllText(path))!;
			foreach (var (name, tier) in pool.Items)
				if (ItemInfo.Exists(name)) {
					uint token = Token(name);
					tiers[token] = tier;
					if (weights.ContainsKey(token)) changedTiers.Add(tier);
				}
			normals = pool.Tiers;
		} catch (Exception e) {
			Console.WriteLine($"[Brawl] Cannot read item tiers, keeping native picks: {e.Message}");
		}
	}

	// Unset categories retain Valve's original roll when the custom roll misses.
	private static int Target(Odds odds, int normal, int tier, bool rare, int roll) {
		int legendary = odds.Legendary ?? 0;
		if (roll < legendary) return 5;
		if (roll < legendary + (odds.Rare ?? 0)) return Math.Min(4, normal + 1);
		if (tier == 5) return odds.Legendary == null ? tier : normal;
		return rare && odds.Rare != null ? normal : tier;
	}

	private bool Banned(uint id) => weights.GetValueOrDefault(id, 100) == 0;

	// Preserve the native card whenever possible. For a uniform original pool, move only
	// excess probability mass from underweight cards to overweight cards. A tier change
	// instead makes a fresh weighted draw. The draft's bonus slots are never candidates.
	internal static uint Choose(uint original, List<(uint Id, int Weight)> pool, Random rng) {
		if (pool.Count == 0) return original;
		int total = pool.Sum(p => p.Weight);
		var current = pool.Find(p => p.Id == original);
		bool keepNative = current.Id != 0;
		if (keepNative && rng.Next(total) < pool.Count * current.Weight) return original;
		int Mass(int weight) => keepNative ? Math.Max(0, pool.Count * weight - total) : weight;
		int roll = rng.Next(keepNative ? pool.Sum(p => Mass(p.Weight)) : total);
		foreach (var p in pool)
			if ((roll -= Mass(p.Weight)) < 0) return p.Id;
		return original;
	}

	private uint Pick(uint original, int target, HashSet<uint> used, HashSet<uint> offered) {
		var pool = new List<(uint Id, int Weight)>();
		foreach (var (key, tier) in tiers) {
			if (tier != target || (key != original && used.Contains(key))) continue;
			int weight = weights.GetValueOrDefault(key, 100);
			if (weight > 0) pool.Add((key, weight));
		}
		// A late hand can exhaust a tier. Never restore a forbidden card just to match it.
		if (pool.Count == 0 && Banned(original)) {
			var eligible = tiers.Where(p => !offered.Contains(p.Key) && !Banned(p.Key));
			var closest = eligible.GroupBy(p => (Owned: used.Contains(p.Key), Tier: p.Value))
				.OrderBy(g => g.Key.Owned).ThenBy(g => Math.Abs(g.Key.Tier - target)).ThenBy(g => g.Key.Tier).FirstOrDefault();
			if (closest != null)
				foreach (var p in closest) pool.Add((p.Key, weights.GetValueOrDefault(p.Key, 100)));
		}
		return Choose(original, pool, Random.Shared);
	}

	public void Apply(CCitadelPlayerPawn pawn, Schema.ItemDraftRoundState_t draft, int round) {
		if ((uint)round >= rounds.Length || (rounds[round] == default && weights.Count == 0)) return;
		var odds = rounds[round];
		int hand = draft.m_nRoundsTotal - draft.m_nRoundsRemaining;
		bool adjustTier = (odds.Legendary != null || odds.Rare != null) &&
			(uint)round < normals.Length && (uint)hand < normals[round].Length && tiers.Count > 0;
		var options = draft.m_vecOptions;
		HashSet<uint> used = [], offered = [];
		if (adjustTier || weights.Count != 0) {
			foreach (var a in pawn.AbilityComponent.Abilities)
				if (a.IsValid && a.IsItem) used.Add(Token(a.AbilityName));
			for (int i = 0; i < options.Count; i++) {
				offered.Add(options[i].m_Item.m_unItemID);
				offered.Add(options[i].m_BonusItem1.m_unItemID);
				offered.Add(options[i].m_BonusItem2.m_unItemID);
			}
			used.UnionWith(offered);
		}
		for (int i = 0; i < options.Count; i++) {
			var opt = options[i];
			if (opt.m_bHasBeenDrafted || opt.m_Item.m_unItemID == 0) continue;
			uint current = opt.m_Item.m_unItemID;
			if (Banned(opt.m_BonusItem1.m_unItemID)) {
				opt.m_BonusItem1.m_unItemID = opt.m_BonusItem2.m_unItemID;
				opt.m_BonusItem1.m_nUpgradeBits = opt.m_BonusItem2.m_nUpgradeBits;
				opt.m_BonusItem2.m_unItemID = 0;
				opt.m_BonusItem2.m_nUpgradeBits = 0;
			}
			if (Banned(opt.m_BonusItem1.m_unItemID)) {
				opt.m_BonusItem1.m_unItemID = 0;
				opt.m_BonusItem1.m_nUpgradeBits = 0;
			}
			if (Banned(opt.m_BonusItem2.m_unItemID)) {
				opt.m_BonusItem2.m_unItemID = 0;
				opt.m_BonusItem2.m_nUpgradeBits = 0;
			}
			if (tiers.TryGetValue(current, out int original)) {
				int roll = adjustTier ? Random.Shared.Next(100) : 0;
				int normal = adjustTier ? normals[round][hand] : original;
				int target = adjustTier ? Target(odds, normal, original, opt.m_bRare, roll) : original;
				if (target != original || changedTiers.Contains(original)) {
					uint id = Pick(current, target, used, offered);
					if (id != current) {
						used.Add(id);
						offered.Add(id);
						opt.m_Item.m_unItemID = id;
						// Bonuses are specific to the original bundle.
						opt.m_BonusItem1.m_unItemID = opt.m_BonusItem2.m_unItemID = 0;
						opt.m_BonusItem1.m_nUpgradeBits = opt.m_BonusItem2.m_nUpgradeBits = 0;
					}
				}
				if (adjustTier && tiers[opt.m_Item.m_unItemID] == target)
					opt.m_bRare = target == 5 || target > normal || roll < (odds.Legendary ?? 0) + (odds.Rare ?? 0);
			}
			if (odds.Enhanced is int enhanced) {
				var bits = (int)opt.m_Item.m_nUpgradeBits;
				int mask = (int)UpgradeFlags.Enhanced;
				opt.m_Item.m_nUpgradeBits = (Schema.AbilityUpgradeBits_t)(Random.Shared.Next(100) < enhanced ? bits | mask : bits & ~mask);
			}
			if (diagnostics)
				Console.WriteLine($"[Chance] round={round + 1} hand={hand + 1} tier={tiers.GetValueOrDefault(opt.m_Item.m_unItemID)} rare={opt.m_bRare} bits={(int)opt.m_Item.m_nUpgradeBits}");
		}
	}
}
