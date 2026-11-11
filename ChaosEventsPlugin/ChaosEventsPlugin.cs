using ChaosEventsPlugin.Events;
using DeadworksManaged.Api;

namespace ChaosEventsPlugin;

/// <summary>
/// A normal match, but every few minutes a random event takes over until the next one.
/// </summary>
public partial class ChaosEventsPlugin : DeadworksPluginBase {
	public override string Name => "Chaos Events";

	[PluginConfig]
	public ChaosConfig Config { get; set; } = new();

	private static readonly Random _rng = new();

	private List<ChaosEvent> _events = new();
	private ChaosEvent? _current;
	private ChaosEvent? _last;
	private bool _running;
	private IHandle? _nextTimer;
	private IHandle? _tickTimer;
	private IHandle? _frameTimer;

	#region Lifecycle

	public override void OnLoad(bool isReload) {
		BuildEvents();
		InitProbe();
		Console.WriteLine($"[Chaos] {(isReload ? "Reloaded" : "Loaded")} with {_events.Count} events");

		// Hot reload mid-match: pick the cycle back up.
		if (isReload && Config.AutoStart && GameRules.GameState == EGameState.GameInProgress)
			StartCycle(Config.FirstEventDelaySeconds);
	}

	public override void OnUnload() {
		StopCycle();
		ShutdownProbe();
	}

	public override void OnConfigReloaded() {
		// Events read Config live, but the legendary pool is validated up front.
		var wasRunning = _running;
		StopCycle();
		BuildEvents();
		if (wasRunning) StartCycle(Config.IntervalSeconds);
	}

	private void BuildEvents() {
		var legendary = new LegendaryItemEvent(Config);
		legendary.ValidateItems();
		_events = [
			new AbilityShuffleEvent(Config),
			legendary,
			new WerewolfEvent(Config),
			new ShrinkEvent(Config),
			new ConVarEvent(Config, "enhanced_shop", "citadel_item_purchases_force_enhanced"),
			new ConVarEvent(Config, "corrupted_shop", "citadel_item_purchases_force_corrupted"),
			new RejuvSpawnEvent(Config),
			new NoCooldownEvent(Config),
			new InfiniteDurationEvent(Config),
			new RiftTroopersEvent(Config),
			new ConVarEvent(Config, "friendly_fire", "mp_friendlyfire"),
		];
	}

	public override void OnGameStateChanged(EGameState newState) {
		if (newState == EGameState.GameInProgress && Config.AutoStart && !_running)
			StartCycle(Config.FirstEventDelaySeconds);
		else if (newState is EGameState.PostGame or EGameState.End or EGameState.Abandoned)
			StopCycle();
	}

	public override void OnClientDisconnect(ClientDisconnectedEvent args) => _current?.OnPlayerLeft(args.Slot);

	#endregion

	#region Cycle

	private void StartCycle(int firstDelaySeconds) {
		StopCycle();
		_running = true;
		_tickTimer = Timer.Every(1.Seconds(), TickCurrent);
		ScheduleNext(firstDelaySeconds);
		Console.WriteLine($"[Chaos] Cycle started, first event in {firstDelaySeconds}s");
	}

	private void StopCycle() {
		_nextTimer?.Cancel();
		_nextTimer = null;
		_tickTimer?.Cancel();
		_tickTimer = null;
		EndCurrent(announce: false);
		_running = false;
	}

	private void ScheduleNext(int delaySeconds) {
		_nextTimer?.Cancel();
		int warn = Math.Min(Config.WarningSeconds, delaySeconds - 1);
		if (warn <= 0) {
			_nextTimer = Timer.Once(delaySeconds.Seconds(), () => TriggerEvent(null));
			return;
		}
		_nextTimer = Timer.Once((delaySeconds - warn).Seconds(), () => {
			Broadcast(Config.WarningText.Replace("{seconds}", warn.ToString()));
			_nextTimer = Timer.Once(warn.Seconds(), () => TriggerEvent(null));
		});
	}

	private void TriggerEvent(ChaosEvent? forced) {
		EndCurrent(announce: true);

		var next = forced ?? PickEvent();
		if (next != null) {
			var pawns = Players.GetAllPawns().ToList();
			try {
				next.Start(pawns);
				_current = next;
				_last = next;
				// chaos_next can fire an event while the cycle is stopped; it still needs ticks.
				_tickTimer ??= Timer.Every(1.Seconds(), TickCurrent);
				if (next.WantsFrameTick)
					_frameTimer = Timer.Every(1.Ticks(), FrameTickCurrent);
				Announce(next);
				Console.WriteLine($"[Chaos] Started {next.Id} for {pawns.Count} players");
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {next.Id}.Start failed: {ex}");
				SafeEnd(next);
			}
		} else {
			Console.WriteLine("[Chaos] No event could start");
		}

		if (_running) ScheduleNext(Config.IntervalSeconds);
	}

	private ChaosEvent? PickEvent() {
		var candidates = _events.Where(e => e.Settings.Enabled && e.Settings.Weight > 0 && e.CanStart()).ToList();
		if (Config.AvoidRepeat && candidates.Count > 1)
			candidates.Remove(_last!);
		if (candidates.Count == 0) return null;

		int roll = _rng.Next(candidates.Sum(e => e.Settings.Weight));
		foreach (var e in candidates) {
			roll -= e.Settings.Weight;
			if (roll < 0) return e;
		}
		return candidates[^1];
	}

	private void TickCurrent() {
		if (_current == null) return;
		try {
			_current.Tick(Players.GetAllPawns().ToList());
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] {_current.Id}.Tick failed: {ex}");
		}
	}

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		if (_current == null) return HookResult.Continue;
		try {
			return _current.OnTakeDamage(args);
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] {_current.Id}.OnTakeDamage failed: {ex}");
			return HookResult.Continue;
		}
	}

	private void FrameTickCurrent() {
		if (_current == null) return;
		try {
			_current.FrameTick(Players.GetAllPawns().ToList());
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] {_current.Id}.FrameTick failed: {ex}");
			_frameTimer?.Cancel(); // don't spam the log every tick
			_frameTimer = null;
		}
	}

	private void EndCurrent(bool announce) {
		_frameTimer?.Cancel();
		_frameTimer = null;
		if (_current == null) return;
		var ending = _current;
		_current = null;
		SafeEnd(ending);
		if (announce)
			Chat.PrintToChatAll($"{Config.ChatPrefix} {Config.EndText.Replace("{title}", ending.Settings.Title)}");
	}

	private static void SafeEnd(ChaosEvent e) {
		try {
			e.End();
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] {e.Id}.End failed: {ex}");
		}
	}

	#endregion

	#region Presentation

	private void Announce(ChaosEvent e) {
		NetMessages.Send(new CCitadelUserMsg_HudGameAnnouncement {
			TitleLocstring = e.Settings.Title,
			DescriptionLocstring = e.Settings.Description,
		}, RecipientFilter.All);

		Chat.PrintToChatAll($"{Config.ChatPrefix} {e.Settings.Title} — {e.Settings.Description}");

		if (!string.IsNullOrEmpty(Config.AnnounceSound))
			foreach (var pawn in Players.GetAllPawns())
				pawn.EmitSound(Config.AnnounceSound);
	}

	private void Broadcast(string text) {
		NetMessages.Send(new CCitadelUserMsg_HudGameAnnouncement {
			TitleLocstring = Config.ChatPrefix,
			DescriptionLocstring = text,
		}, RecipientFilter.All);
		Chat.PrintToChatAll($"{Config.ChatPrefix} {text}");
	}

	#endregion

	#region Commands

	[Command("chaos_start", Description = "Start the random event cycle", Permission = "chaos.admin")]
	public void CmdStart(Caller caller) {
		StartCycle(Config.WarningSeconds + 1);
		caller.Reply("[Chaos] Cycle started.");
	}

	[Command("chaos_stop", Description = "Stop the cycle and end the current event", Permission = "chaos.admin")]
	public void CmdStop(Caller caller) {
		StopCycle();
		caller.Reply("[Chaos] Cycle stopped.");
	}

	[Command("chaos_next", Description = "Trigger an event now: chaos_next [event_id]", Permission = "chaos.admin")]
	public void CmdNext(Caller caller, params string[] args) {
		ChaosEvent? forced = null;
		if (args.Length > 0) {
			forced = _events.FirstOrDefault(e => e.Id.Equals(args[0], StringComparison.OrdinalIgnoreCase))
				?? throw new CommandException($"[Chaos] Unknown event \"{args[0]}\". Try chaos_list.");
			if (!forced.CanStart())
				throw new CommandException($"[Chaos] {forced.Id} can't start right now (check the server log).");
		}
		_nextTimer?.Cancel();
		TriggerEvent(forced);
	}

	/// <summary>
	/// Bots to test events alone: chaos_bot [count] [ally|enemy]. From the server console (or RCON)
	/// "ally"/"enemy" are relative to the first human player, and bots spawn next to them.
	/// </summary>
	[Command("chaos_bot", Description = "Add bots near you: chaos_bot [count] [ally|enemy]", Permission = "chaos.admin")]
	public void CmdBot(Caller caller, params string[] args) {
		var pawn = caller.Player?.GetHeroPawn()
			?? Players.GetAllPawns().FirstOrDefault(p => p.BotBrain == null)
			?? throw new CommandException("[Chaos] No human player with a hero to spawn bots next to.");
		int count = args.Length > 0 && int.TryParse(args[0], out var n) ? Math.Clamp(n, 1, 10) : 1;
		bool ally = args.Length > 1 && args[1].Equals("ally", StringComparison.OrdinalIgnoreCase);
		int team = ally ? pawn.TeamNum : (pawn.TeamNum == 2 ? 3 : 2);
		Bots.SetAiEnabled(true);
		int added = 0;
		for (int i = 0; i < count; i++) {
			var spot = Nav.GetRandomPoint(pawn.Position, 300f, 800f) ?? pawn.Position;
			if (Bots.Add(null, team, spot) != null) added++;
		}
		caller.Reply($"[Chaos] added {added}/{count} {(ally ? "ally" : "enemy")} bots next to {pawn.Controller?.PlayerName}");
	}

	[Command("chaos_list", Description = "List the random events")]
	public void CmdList(Caller caller) {
		foreach (var e in _events) {
			var s = e.Settings;
			var state = e == _current ? " ◀ active" : "";
			caller.Reply($"{e.Id}: {s.Title} (enabled={s.Enabled}, weight={s.Weight}){state}");
		}
		caller.Reply($"[Chaos] running={_running}, interval={Config.IntervalSeconds}s");
	}

	#endregion
}
