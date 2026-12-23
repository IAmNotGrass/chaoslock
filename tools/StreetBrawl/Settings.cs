using System.Text.Json;

public sealed class BrawlSettings {
	// Only the pack writer uses Standard. A standard match never installs brawl rules.
	public bool Standard { get; init; }
	public bool CorruptionMode { get; init; }
	public bool? ChristmasMode { get; init; }
	public Dictionary<string, int> BrokerWeights { get; init; } = [];
	public int Hands { get; init; } = 3;
	public int Picks { get; init; } = 1;
	public int Rerolls { get; init; } = 1;
	public bool UnlimitedRerolls { get; init; }
	public Dictionary<string, float> Weights { get; init; } = [];
	// Sparse relative weights for the whole draft. 100 is the unchanged native item.
	public Dictionary<string, int> ItemWeights { get; init; } = [];
	// Optional per-card percentages, separate from older native distribution overrides.
	public Dictionary<string, int> Chances { get; init; } = [];
	public static BrawlSettings Read(string path) {
		var s = JsonSerializer.Deserialize<BrawlSettings>(File.ReadAllText(path),
			new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })
			?? throw new InvalidDataException("Missing settings");
		if (s.Weights == null || s.Hands is < 3 or > 5 || s.Picks is < 1 or > 2 || s.Rerolls is < 0 or > 99)
			throw new InvalidDataException("Invalid draft settings");
		if (s.ChristmasMode == false) s.BrokerWeights?.Clear();
		if (s.BrokerWeights == null || s.BrokerWeights.Any(p => !p.Key.StartsWith("upgrade_", StringComparison.Ordinal) ||
		    p.Value is < 0 or > 1000))
			throw new InvalidDataException("圣诞物品权重应在 0–1000% 之间");
		if (s.ItemWeights == null || s.ItemWeights.Any(p => !p.Key.StartsWith("upgrade_", StringComparison.Ordinal) ||
		    p.Value is < 0 or > 1000))
			throw new InvalidDataException("Invalid Street Brawl item weight");
		if (s.Chances == null || s.Chances.Any(p => p.Value is < 0 or > 100 ||
		    !System.Text.RegularExpressions.Regex.IsMatch(p.Key, @"^(Rare|Legendary|Enhanced|BonusOne|BonusTwo)\.[0-4]\z")))
			throw new InvalidDataException("Invalid draft probability");
		for (int i = 0; i < 5; i++) {
			if (s.Chances.GetValueOrDefault($"Rare.{i}") + s.Chances.GetValueOrDefault($"Legendary.{i}") > 100)
				throw new InvalidDataException("Rare and legendary chances exceed 100%");
			if (s.Chances.GetValueOrDefault($"BonusOne.{i}") + s.Chances.GetValueOrDefault($"BonusTwo.{i}") > 100)
				throw new InvalidDataException("Bonus item chances exceed 100%");
		}
		return s;
	}
}
