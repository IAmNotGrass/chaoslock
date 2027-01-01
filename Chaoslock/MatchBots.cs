using DeadworksManaged.Api;

namespace Chaoslock;

public sealed class MatchBotSettings {
	public int Amber { get; set; }
	public int Sapphire { get; set; }
	public int MaxPlayers { get; set; } = 12;
	public string Difficulty { get; set; } = "medium";

	internal BotDifficulty Level => Difficulty switch {
		"easy" => BotDifficulty.Easy, "hard" => BotDifficulty.Hard, _ => BotDifficulty.Medium,
	};

	// Fill the smaller team first if the host has limited total seats.
	internal (int Amber, int Sapphire) Plan(bool street, int amber, int sapphire, int occupied) {
		int cap = street ? 4 : 6;
		int a = 0, b = 0;
		int free = Math.Clamp(MaxPlayers, 1, 32) - occupied;
		while (free-- > 0) {
			bool canA = a < Amber && amber + a < cap;
			bool canB = b < Sapphire && sapphire + b < cap;
			if (!canA && !canB) break;
			if (canA && (!canB || amber + a <= sapphire + b)) a++;
			else b++;
		}
		return (a, b);
	}
}

public partial class Chaoslock {
	private bool AddBaseBot(int side) {
		var home = Entities.ByDesignerName("npc_boss_tier3").FirstOrDefault(e => e.IsValid && e.TeamNum == side)?.Position;
		if (home == null) return false;
		var spot = Nav.GetRandomPoint(home.Value, 600f, 1500f) ?? home.Value;
		return Bots.Add(null, side, spot, Config.MatchBots?.Level) != null;
	}

	// Only the transition out of Loading allocates seats. Never refill kicked bots.
	private void SpawnMatchBots() {
		if (Server.MapName != MatchMap || Config.MatchBots is not { } options ||
			(options.Amber <= 0 && options.Sapphire <= 0)) return;
		int amber = 0, sapphire = 0, occupied = 0;
		var present = new HashSet<ulong>();
		foreach (var c in Players.GetAll()) {
			if (!c.IsValid) continue;
			int team = c.GetHeroPawn()?.TeamNum ?? c.TeamNum;
			if (c.IsBot && !PlayingTeam(team)) continue; // SourceTV
			if (!c.IsBot) {
				present.Add(c.PlayerSteamId);
				if (_choices.TryGetValue(c.PlayerSteamId, out var saved)) team = saved.Team;
			}
			occupied++;
			if (team == AmberTeam) amber++;
			if (team == SapphireTeam) sapphire++;
		}
		// A slow client may still be reconnecting after the loading timeout.
		foreach (var (id, pick) in _choices) {
			if (present.Contains(id)) continue;
			occupied++;
			if (pick.Team == AmberTeam) amber++;
			if (pick.Team == SapphireTeam) sapphire++;
		}
		var (a, b) = options.Plan(_brawl != null, amber, sapphire, occupied);
		if (a + b > 0) Bots.SetAiEnabled(true);
		int addedA = 0, addedB = 0;
		for (int i = 0; i < Math.Max(a, b); i++) {
			if (i < a && AddBaseBot(AmberTeam)) addedA++;
			if (i < b && AddBaseBot(SapphireTeam)) addedB++;
		}
		Console.WriteLine($"[Chaos] Bots: {options.Level}, amber={addedA}/{options.Amber}, sapphire={addedB}/{options.Sapphire}");
	}
}
