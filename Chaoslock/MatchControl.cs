using DeadworksManaged.Api;

namespace Chaoslock;

/// <summary>
/// Match flow for hosting with friends: pausing while people join, restarting the match with
/// the standard warmup and zipline launch, and spreading each team over the lanes.
/// </summary>
public partial class Chaoslock {

	// ── Pause ──────────────────────────────────────────────────────

	// setpause is silently ignored unless the server is pausable (sv_pausable defaults to 0).
	[Command("chaos_pause", ConsoleOnly = true, Description = "Pause the game (e.g. while friends join)", Permission = "chaos.admin")]
	public void CmdPause(Caller caller) {
		ConVar.Find("sv_pausable")?.SetBool(true);
		Server.ExecuteCommand("setpause");
		ReportPause(caller, expectPaused: true);
	}

	[Command("chaos_unpause", ConsoleOnly = true, Description = "Resume a paused game", Permission = "chaos.admin")]
	public void CmdUnpause(Caller caller) {
		ConVar.Find("sv_pausable")?.SetBool(true);
		Server.ExecuteCommand("unpause");
		ReportPause(caller, expectPaused: false);
	}

	/// <summary>Says whether it took, a couple of ticks later once the engine has acted on it.</summary>
	private void ReportPause(Caller caller, bool expectPaused) =>
		Timer.Once(2.Ticks(), () => {
			bool paused = GameRules.GamePaused;
			caller.Reply(paused == expectPaused
				? $"[Chaos] {(paused ? "Paused. dw_chaos_unpause to resume." : "Resumed.")}"
				: $"[Chaos] {(expectPaused ? "pause" : "unpause")} didn't take: game paused = {paused}");
		});

	// ── Warmup ─────────────────────────────────────────────────────

	// A server without a lobby leaves the pregame the moment it enters it, so the plugin holds
	// the match in PreGameWait for WarmupSeconds and then starts it itself.
	private bool _warmupReleased;
	private IHandle? _warmupTimer;

	private IHandle? _warmupLanes;

	private void ResetWarmup() {
		_loggedBarrierReraise = false;
		_warmupReleased = false;
		_warmupTimer?.Cancel();
		_warmupTimer = null;
		_warmupLanes?.Cancel();
		_warmupLanes = null;
		_barriers.Clear(); // a new map has new entities
	}

	/// <summary>
	/// The game mode and the trooper rules in effect, so a match here can be compared with a
	/// standard one. The plugin sets none of these.
	/// </summary>
	private static void LogMatchRules() {
		string Cvar(string n) => ConVar.Find(n) is { } c ? c.GetString() : "?";
		Console.WriteLine($"[Chaos] Match: mode={GameRules.GameMode} matchmode={GameRules.MatchMode}");
		Console.WriteLine("[Chaos] Intro: " + string.Join(", ", new[] {
			"citadel_cinematic_intro_enabled", "citadel_cinematic_intro_duration_player", "citadel_cinematic_intro_duration_npc",
		}.Select(n => $"{n.Replace("citadel_cinematic_intro_", "")}={Cvar(n)}")));
		Console.WriteLine("[Chaos] Rift: " + string.Join(", ", new[] {
			"citadel_koth_enabled", "citadel_koth_spawn_initial_delay", "citadel_koth_respawn_interval",
			"citadel_koth_spawn_window", "citadel_koth_warning_time",
		}.Select(n => $"{n.Replace("citadel_koth_", "")}={Cvar(n)}")) +
			$"; spawn locations={Entities.ByDesignerName("info_koth_spawn_location").Count()}");
		Console.WriteLine("[Chaos] Troopers: " + string.Join(", ", new[] {
			"citadel_trooper_squad_size", "citadel_trooper_max_per_lane",
			"citadel_trooper_spawn_interval_early", "citadel_trooper_spawn_interval_late", "citadel_trooper_spawn_interval_late_time",
			"citadel_trooper_spawn_interval_very_late", "citadel_trooper_spawn_interval_very_late_time",
			"citadel_trooper_gold_reward", "citadel_trooper_gold_reward_bonus_per_minute",
		}.Select(n => $"{n.Replace("citadel_trooper_", "")}={Cvar(n)}")));
	}

	// ── Base barriers ──────────────────────────────────────────────

	// The base exits' barriers raised for the warmup, with whether each was already off (logged).
	private readonly List<(CBaseEntity Blocker, int WasDisabled)> _barriers = new();

	/// <summary>
	/// The base exits' barriers. dl_midtown has no func_spawn_blocker: its barriers are func_brush
	/// entities named amber_spawn_block_brush / sapphire_spawn_block_brush (a prefab, so the
	/// runtime name may carry a prefix). Spawn blockers are still taken too, should a map have them.
	/// </summary>
	private static IEnumerable<CBaseEntity> Barriers() =>
		Entities.ByDesignerName("func_spawn_blocker")
			.Concat(Entities.ByDesignerName("func_brush").Where(b => b.Name.Contains("spawn_block_brush", StringComparison.OrdinalIgnoreCase)));

	private void RaiseBarriers() {
		if (!Config.WarmupBarriers) return;
		_barriers.Clear();
		foreach (var b in Barriers()) {
			int disabled = b.GetField<int>("CFuncBrush"u8, "m_iDisabled"u8);
			_barriers.Add((b, disabled));
			b.AcceptInput("Enable");
		}
		Console.WriteLine($"[Chaos] Warmup: raised {_barriers.Count} base barrier(s) " +
			$"({string.Join(", ", _barriers.Select(x => $"{x.Blocker.Name}{(x.WasDisabled != 0 ? " was off" : "")}"))})");
	}

	private bool _loggedBarrierReraise;

	/// <summary>
	/// Every second of the warmup: the game can switch the barriers off after the plugin raised
	/// them (after a restart they were gone), so turn any that went off back on, and raise them
	/// in the first place if the map hadn't created them yet.
	/// </summary>
	private void KeepBarriersUp() {
		if (!Config.WarmupBarriers) return;
		if (_barriers.Count == 0) {
			if (Barriers().Any()) RaiseBarriers();
			return;
		}
		int raised = 0;
		foreach (var (b, _) in _barriers) {
			if (!b.IsValid || b.GetField<int>("CFuncBrush"u8, "m_iDisabled"u8) == 0) continue;
			b.AcceptInput("Enable");
			raised++;
		}
		if (raised > 0 && !_loggedBarrierReraise) {
			_loggedBarrierReraise = true;
			Console.WriteLine($"[Chaos] Warmup: {raised} barrier(s) had been switched off; raised again");
		}
	}

	// After the warmup the barriers are off, as in a normal match once it has started.
	private void LowerBarriers() {
		foreach (var (b, _) in _barriers)
			if (b.IsValid) b.AcceptInput("Disable");
		if (_barriers.Count > 0) Console.WriteLine($"[Chaos] Warmup: {_barriers.Count} barrier(s) lowered");
		_barriers.Clear();
	}

	/// <summary>Called when PreGameWait begins: start the warmup clock and show it on the HUD.</summary>
	private void BeginWarmup() {
		if (_brawl != null || Config.WarmupSeconds <= 0 || _warmupReleased || _warmupTimer != null) return;
		// The match clock, trooper waves and the start-of-match zipline all count from the game
		// start time; a real pregame puts it in the future, so do the same.
		float start = GlobalVars.CurTime + Config.WarmupSeconds;
		GameRules.SetGameStartTime(start);
		GameRules.SetGameStateEndTime(start);
		_warmupTimer = Timer.Once(Config.WarmupSeconds.Seconds(), ReleaseWarmup);
		_warmupLanes = Timer.Every(1.Seconds(), () => {
			if (_brawl == null && Config.AutoAssignLanes) AssignLanes(quiet: true);
			KeepBarriersUp();
		});
		RaiseBarriers();
		Hud.Announce("热身", $"可自由更换英雄，{Config.WarmupSeconds} 秒后出发");
		Console.WriteLine($"[Chaos] Warmup: holding the match start for {Config.WarmupSeconds}s");
	}

	private void ReleaseWarmup() {
		_warmupReleased = true;
		_warmupTimer = null;
		_warmupLanes?.Cancel();
		_warmupLanes = null;
		LowerBarriers();
		Console.WriteLine("[Chaos] Warmup over, starting the match");
		LogMatchRules();
		GameRules.SetGameStartTime(GlobalVars.CurTime);
		GameRules.ChangeGameState(EGameState.GameInProgress);
	}

	// ── Restart ────────────────────────────────────────────────────

	/// <summary>
	/// A host restart opens a fresh ready room, even after the last player has left.
	/// </summary>
	[Command("chaos_restart", ConsoleOnly = true, Description = "Return to the ready room: chaos_restart [warmup_seconds]", Permission = "chaos.admin")]
	public void CmdRestart(Caller caller, params string[] args) {
		if (_phase is Phase.Loading or Phase.ReloadingLobby or Phase.ReloadingMatch)
			throw new CommandException("[Chaos] 正在加载比赛。");
		if (args.Length > 0 && int.TryParse(args[0], out var seconds))
			Config.WarmupSeconds = Math.Clamp(seconds, 0, 600);
		var map = Server.MapName;
		if (string.IsNullOrEmpty(map)) throw new CommandException("[Chaos] No map loaded.");
		caller.Reply($"[Chaos] Restarting {map} into the ready room…");
		ReloadMap(map, Phase.ReloadingLobby);
	}

	/// <summary>Each map start: a fresh warmup, and the server made pausable.</summary>
	public override void OnStartupServer() {
		StopCycle();
		ResetMapEntities();
		Events.Kits.ResetPieces();
		_bossAlive.Clear();
		_bossesScanned = false;
		ResetWarmup();
		StartRoomMap();
		_brawlPregame = _brawlStarted = false;
		_brawl = _phase == Phase.Loading && Config.StreetBrawl is { } mode ? new StreetBrawlDraft(mode, cinematicIntro: Config.CinematicIntro) : null;
		ConVar.Find("sv_pausable")?.SetBool(true);
		// Let the host pause during warmup and right after the start too.
		ConVar.Find("citadel_pause_allow_in_pregame")?.SetBool(true);
		ConVar.Find("citadel_pause_matchtime_before_allow")?.SetFloat(0f);
		// -1 force off, 0 default (only with a matchmaking lobby), 1 force on.
		// Brawl applies its own team camera independently. Forcing the patron camera masks it.
		if (_phase == Phase.Loading)
			ConVar.Find("citadel_cinematic_intro_enabled")?.SetInt(_brawl == null && Config.CinematicIntro ? 1 : -1);
	}

	// ── Lanes ──────────────────────────────────────────────────────

	/// <summary>
	/// Holds the match in warmup until <see cref="ReleaseWarmup"/>, and picks lanes the moment it
	/// actually starts, when everyone who joined during warmup has a hero.
	/// </summary>
	public override bool OnGameStateChanging(EGameState currentState, EGameState newState) {
		// A short native results timer must not disconnect players before TickRoom.
		if (_phase == Phase.PostGame && newState == EGameState.End && !string.IsNullOrEmpty(Server.MapName)) {
			_returnAt = GlobalVars.CurTime;
			return false;
		}
		if (_phase == Phase.Lobby) return true;
		// Direct connections may skip the whole hero reveal in a single frame.
		if (_phase == Phase.Loading && currentState == EGameState.MatchIntro &&
			newState == EGameState.WaitForMapToLoad && GlobalVars.CurTime < _introUntil) {
			_introDeferred = true;
			return false;
		}
		if (newState != EGameState.GameInProgress) return true;
		if (_brawl != null && _phase == Phase.Loading && currentState != EGameState.PreGameWait) {
			_brawlPregame = true;
			return false;
		}
		if (currentState == EGameState.PreGameWait && !_warmupReleased) {
			BeginPregame(); // in case PreGameWait began before we saw it
			if (_phase != Phase.Warmup || (_brawl == null && Config.WarmupSeconds > 0)) return false;
		}
		if (_brawl == null && Config.AutoAssignLanes) AssignLanes(quiet: false);
		return true;
	}

	/// <summary>
	/// Spreads each team over the lanes in <see cref="ChaosConfig.LanePriority"/> order: one player
	/// goes mid, two take mid and the next lane, three cover all lanes, and so on round-robin.
	/// </summary>
	private void AssignLanes(bool quiet) {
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
				// The zipline launch reads the pawn's own lane color, not just the controller's.
				pawn.SetField("CCitadelPlayerPawn"u8, "m_eZipLineLaneColor"u8, (uint)lane);
				pawn.SetBotLane(lane); // no-op for people
			}
			if (members.Count > 0 && !quiet)
				Console.WriteLine($"[Chaos] team {team} lanes: " + string.Join(", ", members.Select((p, i) => $"{p.Controller!.PlayerName}={lanes[i % lanes.Count]}")));
		}
	}
}
