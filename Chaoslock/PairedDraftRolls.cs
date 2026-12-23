namespace Chaoslock;

// One instance per match. Deal the same sequence of quality/enhancement rolls to
// each side, even if their players finish choosing at completely different times.
// Only the three rolls are shared. Item IDs, bonuses and display order stay local.
internal sealed class PairedDraftRolls {
	internal readonly record struct Roll(int Quality, int Enhanced);
	private readonly Dictionary<(int Round, int Hand, bool Reroll), (Random Amber, Random Sapphire)> streams = [];

	internal Roll[] Deal(int round, int hand, int team, bool reroll) {
		var random = Random.Shared;
		if (team is 2 or 3) {
			var key = (round, hand, reroll);
			if (!streams.TryGetValue(key, out var pair)) {
				int seed = Random.Shared.Next();
				streams[key] = pair = (new Random(seed), new Random(seed));
			}
			random = team == 2 ? pair.Amber : pair.Sapphire;
		}

		// Consume a fixed number before checking inventory or card eligibility.
		// A reroll never consumes the other team's first offers.
		var rolls = new Roll[3];
		for (int i = 0; i < rolls.Length; i++)
			rolls[i] = new Roll(random.Next(100), random.Next(100));
		Random.Shared.Shuffle(rolls);
		return rolls;
	}
}
