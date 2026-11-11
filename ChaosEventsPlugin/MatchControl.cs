using DeadworksManaged.Api;

namespace ChaosEventsPlugin;

/// <summary>
/// Match flow for hosting with friends: pausing while people join, restarting the match with
/// the standard warmup and zipline launch, and spreading each team over the lanes.
/// </summary>
public partial class ChaosEventsPlugin {
	private const string PregameWaitConVar = "citadel_pregame_wait_duration";

	// ── Pause ──────────────────────────────────────────────────────

	[Command("chaos_pause", ConsoleOnly = true, Description = "Pause the game (e.g. while friends join)", Permission = "chaos.admin")]
	public void CmdPause(Caller caller) {
		Server.ExecuteCommand("setpause");
		caller.Reply("[Chaos] Paused. dw_chaos_unpause to resume.");
	}

	[Command("chaos_unpause", ConsoleOnly = true, Description = "Resume a paused game", Permission = "chaos.admin")]
	public void CmdUnpause(Caller caller) {
		Server.ExecuteCommand("unpause");
		caller.Reply("[Chaos] Resumed.");
	}

	// ── Restart ────────────────────────────────────────────────────

	/// <summary>
	/// Reloads the map, which runs a normal match start: players reconnect, wait in base for the
	/// warmup, then ride the ziplines out to their lanes.
	/// </summary>
	[Command("chaos_restart", ConsoleOnly = true, Description = "Restart the match with a warmup: chaos_restart [warmup_seconds]", Permission = "chaos.admin")]
	public void CmdRestart(Caller caller, params string[] args) {
		if (args.Length > 0 && int.TryParse(args[0], out var seconds))
			Config.WarmupSeconds = Math.Clamp(seconds, 5, 600);
		var map = Server.MapName;
		if (string.IsNullOrEmpty(map)) throw new CommandException("[Chaos] No map loaded.");
		caller.Reply($"[Chaos] Restarting {map} with {Config.WarmupSeconds}s warmup…");
		StopCycle();
		Server.ChangeLevel(map);
	}

	/// <summary>Each map start: apply the configured warmup length before the match gets there.</summary>
	public override void OnStartupServer() {
		StopCycle();
		_bossAlive.Clear();
		if (ConVar.Find(PregameWaitConVar) is { } wait)
			wait.SetFloat(Config.WarmupSeconds);
		else
			Console.WriteLine($"[Chaos] {PregameWaitConVar} not found; warmup stays at the game's default");
	}

	// ── Lanes ──────────────────────────────────────────────────────

	/// <summary>Lanes are picked just before the match starts, so everyone who joined during warmup is counted.</summary>
	public override bool OnGameStateChanging(EGameState currentState, EGameState newState) {
		if (Config.AutoAssignLanes && newState is EGameState.PreGameWait or EGameState.GameInProgress)
			AssignLanes();
		return true;
	}

	/// <summary>
	/// Spreads each team over the lanes in <see cref="ChaosConfig.LanePriority"/> order: one player
	/// goes mid, two take mid and the next lane, three cover all lanes, and so on round-robin.
	/// </summary>
	private void AssignLanes() {
		var lanes = Config.LanePriority
			.Select(name => Enum.TryParse<LaneColor>(name, ignoreCase: true, out var lane) ? lane : LaneColor.Invalid)
			.Where(l => l != LaneColor.Invalid)
			.ToList();
		if (lanes.Count == 0) return;

		foreach (int team in (int[])[2, 3]) {
			var members = Players.GetAllPawns()
				.Where(p => p.TeamNum == team && p.Controller != null)
				.OrderBy(p => p.BotBrain == null ? 0 : 1) // people before bots
				.ThenBy(p => p.Controller!.Slot)
				.ToList();
			for (int i = 0; i < members.Count; i++) {
				var pawn = members[i];
				var lane = lanes[i % lanes.Count];
				pawn.Controller!.AssignedLane = lane;
				pawn.Controller.OriginalLaneAssignment = lane;
				pawn.SetBotLane(lane); // no-op for people
			}
			if (members.Count > 0)
				Console.WriteLine($"[Chaos] team {team} lanes: " + string.Join(", ", members.Select((p, i) => $"{p.Controller!.PlayerName}={lanes[i % lanes.Count]}")));
		}
	}
}
