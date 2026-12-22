using Chaoslock.Events;
using DeadworksManaged.Api;

namespace Chaoslock;

/// <summary>
/// A normal match, but at regular intervals a random event takes over until the next one.
/// Killing a walker or the mid boss sets off an extra event on top for a few minutes.
/// </summary>
public partial class Chaoslock : DeadworksPluginBase {
	public override string Name => "Chaoslock";

	[PluginConfig]
	public ChaosConfig Config { get; set; } = new();

	private StreetBrawlDraft? _brawl;
	private bool _brawlPregame, _brawlStarted;
	private static readonly Random _rng = new();

	// Events that must never run together.
	private static readonly string[][] Conflicts = [
		["enhanced_shop", "corrupted_shop"],
		// all of these replace abilities; two at once would fight over the same slots
		["ability_shuffle", "werewolf", "goo_ball", "hotel", "hero_copy", "plants_zombies", "lash_kit"],
		["shrink", "giants_tiny"], // both resize everyone
		["melee_fists", "duplicate_items"],
		["melee_fists", "legendary_item", "seraphim_wings"],
		["melee_fists", "stealth"], // melee_fists swaps out whole inventories
		// no_cooldown caps cooldowns and stretches buffs while these reset cooldowns and stretch
		// their forms; together a werewolf re-transformed forever and its cooldown ran away after
		["no_cooldown", "werewolf", "goo_ball"],
	];

	/// <summary>A running event. The main one is the timed cycle's; bonus ones come from boss kills and end on their own timer.</summary>
	private sealed class Active {
		public required ChaosEvent Event;
		public required bool Bonus;
		/// <summary>Match clock time a bonus event ends at.</summary>
		public float EndsAt = float.MaxValue;
		public int Duration;
		/// <summary>A whole-match rule (<see cref="ChaosConfig.Rules"/>): ends only with the match.</summary>
		public bool Rule;
	}

	private List<ChaosEvent> _events = new();
	private readonly List<Active> _active = new();
	private string? _lastId;
	// How often each event has run this match, for spreading picks over all of them.
	private readonly Dictionary<string, int> _timesRun = new();
	private bool _running;
	// Match clock (pause-aware) time of the next timed event.
	// Plugin timers keep running while the game is paused, so scheduling goes by the match clock.
	private readonly EventClock _cycleClock = new();
	private IHandle? _tickTimer;
	private IHandle? _stateTimer;
	private IHandle? _frameTimer;

	private Active? Main => _active.FirstOrDefault(a => !a.Bonus && !a.Rule);

	#region Lifecycle

	public override void OnLoad(bool isReload) {
		BuildEvents();
		bool tookOldConfig = TakeOverOldConfig();
		_tickTimer = Timer.Every(1.Seconds(), TickActive);
		// The 对局 page's map follows the state: four times a second keeps heroes moving smoothly.
		_stateTimer = Timer.Every(250.Milliseconds(), EmitState);
		_frameTimer = Timer.Every(1.Ticks(), FrameTickActive);
		_roomTimer = Timer.Every(250.Milliseconds(), TickRoom);
		Console.WriteLine($"[Chaos] {(isReload ? "Reloaded" : "Loaded")} with {_events.Count} events");

		if (tookOldConfig) Timer.Once(2.Ticks(), () => Server.ExecuteCommand("dw_reloadconfig Chaoslock"));

		// Hot reload mid-match: pick the cycle back up.
		if (isReload && GameRules.GameState == EGameState.GameInProgress) {
			if (AppContext.GetData(WaitingMapKey) is string waiting && waiting == Server.MapName) {
				StartRoomMap();
				BeginWaiting();
				return;
			}
			if (Config.StreetBrawl is { } mode) _brawl = new(mode, cinematicIntro: Config.CinematicIntro);
			EnterMatch();
			if (_brawl == null) StartCycle(Config.FirstEventDelaySeconds, timed: Config.AutoStart);
		} else if (isReload && GameRules.GameState is EGameState.PostGame or EGameState.PostGamePlayOfTheGame) {
			_phase = Phase.Playing;
			ScheduleLobbyReturn();
		} else if (isReload && GameRules.GameState == EGameState.PreGameWait) {
			if (Config.StreetBrawl is { } mode) _brawl = new(mode, cinematicIntro: Config.CinematicIntro);
			_phase = Phase.Warmup;
			BeginPregame();
		}
	}

	/// <summary>
	/// Before the rename the plugin was ChaosEventsPlugin, with its config under that name. An
	/// older app hot-updates this dll in place of the old one before it updates itself, so the
	/// settings are carried over here too (the app does the same, and cleans up, on its next
	/// start). The marker stops a later stale copy of the old file from replacing them again.
	/// </summary>
	private static bool TakeOverOldConfig() {
		try {
			var configs = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "configs"));
			var old = Path.Combine(configs, "ChaosEventsPlugin", "ChaosEventsPlugin.jsonc");
			var dir = Path.Combine(configs, "Chaoslock");
			var marker = Path.Combine(dir, "migrated-from-ChaosEventsPlugin");
			if (!File.Exists(old) || File.Exists(marker)) return false;
			Directory.CreateDirectory(dir);
			File.Copy(old, Path.Combine(dir, "Chaoslock.jsonc"), true);
			File.WriteAllText(marker, "");
			Console.WriteLine("[Chaos] Took over the settings of ChaosEventsPlugin (the plugin's name before Chaoslock)");
			return true;
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] Couldn't take over ChaosEventsPlugin's settings: {ex.Message}");
			return false;
		}
	}

	/// <summary>
	/// Resources events use that a match may not load by itself. Werewolf form on a match without
	/// Silver loads her effects on the spot, which the engine treats as a fatal error.
	/// </summary>
	public override void OnPrecacheResources() {
		PrecachedHeroes.Clear();
		Precache.AddResource(RiftTroopersEvent.DeathParticle);
		// Heroes whose ultimates events hand out, plus a few random ones for hero_copy.
		var heroes = new List<string> { "hero_werewolf", "hero_viscous", "hero_doorman" };
		heroes.AddRange(PlantsVsZombiesEvent.Heroes);
		heroes.Add("hero_lash"); // lash_kit
		foreach (var choice in _choices.Values) {
			if (!Enum.IsDefined(choice.Hero)) continue;
			string name = choice.Hero.ToHeroName();
			if (!heroes.Contains(name)) heroes.Add(name);
		}
		var selected = Config.HeroCopySlots.Prepend(Config.HeroCopyHero);
		if (Config.TeamKits != null) selected = selected.Concat(Config.TeamKits.SelectMany(team => team.Slots));
		foreach (var h in selected)
			if (HeroKits.All.ContainsKey(h) && !heroes.Contains(h)) heroes.Add(h);
		heroes.AddRange(HeroKits.All.Keys.Except(heroes).OrderBy(_ => _rng.Next()).Take(Config.HeroCopyPrecacheCount));
		foreach (var hero in heroes) {
			Precache.AddHero(hero);
			PrecachedHeroes.Add(hero);
		}
		Console.WriteLine($"[Chaos] Precached heroes: {string.Join(", ", heroes)}");
	}

	/// <summary>Heroes precached for this map; events may only borrow from these or from heroes in the match.</summary>
	public static HashSet<string> PrecachedHeroes { get; } = new();

	public override void OnUnload() {
		_roomTimer?.Cancel();
		RestoreRoomVars();
		_warmupTimer?.Cancel();
		_warmupLanes?.Cancel();
		GameRules.SetWaitingForPlayersRoster(0, 0);
		StopCycle();
		_tickTimer?.Cancel();
		_stateTimer?.Cancel();
		_frameTimer?.Cancel();
		DuplicateItemPassives.Unload();
	}

	/// <summary>
	/// dw_reloadconfig: future picks use the new settings straight away. Running events keep going
	/// with the settings they started with, and the next timed event comes when it was due.
	/// </summary>
	public override void OnConfigReloaded() {
		BuildEvents();
		Console.WriteLine($"[Chaos] Config reloaded: {_events.Count(e => e.Settings.Enabled && e.Settings.Weight > 0)} events enabled, interval {Config.IntervalSeconds}s");
	}

	private readonly UnlimitedEffects _unlimited = new();
	private readonly SizeCamera _sizeCamera = new();
	private ItemEffectsEvent _itemEffects = null!;

	private void BuildEvents() {
		_itemEffects = new ItemEffectsEvent(Config);
		_events = [
			new AbilityShuffleEvent(Config),
			new LegendaryItemEvent(Config),
			// Neither is forced. The werewolf transforms by itself once its meter is full
			// (m_bAutoTransformOnReadyComplete) and keepCharged keeps it full; pressing it as well
			// re-triggered the transformation. Casting the goo ball for players never took (its icon
			// just flashed), so they roll it themselves. Both then last the whole event (sustain).
			new UltSwapEvent(Config, "werewolf", "ability_werewolf_transformation", "hero_werewolf", keepCharged: true, sustain: true, maxLevel: true),
			new UltSwapEvent(Config, "goo_ball", "viscous_goo_bowling_ball", "hero_viscous", sustain: true, maxLevel: true),
			new HotelEvent(Config),
			new HeroCopyEvent(Config),
			new HeroCopyEvent(Config, "lash_kit", "hero_lash", c => c.LashCooldownSeconds, maxLevel: true),
			new PlantsVsZombiesEvent(Config),
			new GiantsVsTinyEvent(Config),
			new ShrinkEvent(Config),
			new ConVarEvent(Config, "enhanced_shop", "citadel_item_purchases_force_enhanced"),
			new ConVarEvent(Config, "corrupted_shop", "citadel_item_purchases_force_corrupted"),
			new RejuvSpawnEvent(Config),
			new SinnersSacrificeEvent(Config, vault => _mapVaults.Add(vault)),
			new DuplicateItemsEvent(Config),
			new NoCooldownEvent(Config, _unlimited),
			new RiftTroopersEvent(Config, Timer),
			// Parked until it works: friendly_fire (the game ignores mp_friendlyfire).
			new FlexSlotsEvent(Config),
			new StaminaEvent(Config),
			new StealthEvent(Config),
			new GiveItemsEvent(Config, "seraphim_wings", c => c.SeraphimItems),
			new MeleeFistsEvent(Config),
		];
	}

	public override void OnGameStateChanged(EGameState newState) {
		Console.WriteLine($"[Chaos] Room: {_phase} -> {newState} t={GlobalVars.CurTime:F2}");
		if (_phase is Phase.ReloadingLobby or Phase.ReloadingMatch) return;
		if (_brawl != null && newState == EGameState.WaitingForPlayersToJoin && GameRules.IsValid) {
			// Let the engine initialize the hero's kit in brawl mode before restoring team picks.
			var match = DeadworksManaged.Game.SchemaObject.At<DeadworksManaged.Game.Schema.CCitadelGameRules>(GameRules.Pointer);
			match.m_eGameMode = DeadworksManaged.Game.Schema.ECitadelGameMode.k_ECitadelGameMode_StreetBrawl;
			Console.WriteLine("[Brawl] Native Street Brawl enabled before hero selection");
		}
		if (newState == EGameState.MatchIntro && _phase == Phase.Loading) {
			_introUntil = GlobalVars.CurTime + 5;
			GameRules.SetGameStateEndTime(_introUntil.Value);
		}
		if (newState == EGameState.PreGameWait) BeginPregame();
		if (newState == EGameState.GameInProgress && _phase == Phase.Lobby) {
			BeginWaiting();
			return;
		}
		// The match always gets its rules and boss bonuses; AutoStart decides the timed events.
		if (newState == EGameState.GameInProgress && !_running && _phase != Phase.Playing) {
			EnterMatch();
			if (_brawl == null) StartCycle(Config.FirstEventDelaySeconds, timed: Config.AutoStart);
		} else if (newState is EGameState.PostGame or EGameState.PostGamePlayOfTheGame or EGameState.End or EGameState.Abandoned) {
			if (newState is EGameState.PostGame or EGameState.PostGamePlayOfTheGame) ScheduleLobbyReturn();
			StopCycle();
		}
	}

	public override void OnClientDisconnect(ClientDisconnectedEvent args) {
		_brawl?.Forget(args.Slot);
		_sizeCamera.Forget(args.Slot);
		LeaveRoom(args);
		foreach (var a in _active) a.Event.OnPlayerLeft(args.Slot);
	}

	#endregion

	#region Cycle

	// Whether the cycle fires timed events (a mode can run with only rules and boss bonuses).
	private bool _timed = true;
	// Bumped by every start and stop, so a delayed rule start from an earlier match does nothing.
	private int _session;

	private void StartCycle(int firstDelaySeconds, bool timed = true) {
		StopCycle();
		_running = true;
		_timed = timed;
		_timesRun.Clear();
		_lastId = null;
		_bossAlive.Clear();
		_bossesScanned = false;
		if (timed) _cycleClock.Schedule(Clock, firstDelaySeconds);
		Console.WriteLine(timed ? $"[Chaos] Cycle started, first event in {firstDelaySeconds}s" : "[Chaos] Cycle started without timed events");
		if (Config.Rules.Count > 0 || Config.ModeName.Length > 0) {
			// After the intro, so the announcement isn't lost behind it and every hero has spawned.
			int session = _session;
			int delay = _brawl == null && Config.CinematicIntro && GameRules.GameClock < 15 ? 11 : 1;
			Timer.Once(delay.Seconds(), () => { if (_running && session == _session) StartRules(); });
		}
	}

	/// <summary>Starts the mode's whole-match rules and announces the mode.</summary>
	private void StartRules() {
		var started = new List<ChaosEvent>();
		foreach (var id in Config.Rules) {
			var e = _events.FirstOrDefault(x => x.Id == id);
			if (e == null) {
				Console.WriteLine($"[Chaos] Rule {id}: no such event");
				continue;
			}
			var running = _active.Select(a => a.Event.Id).ToHashSet();
			if (running.Contains(id) || Conflicts.Any(g => g.Contains(id) && g.Any(running.Contains))) {
				Console.WriteLine($"[Chaos] Rule {id}: clashes with an event already running, skipped");
				continue;
			}
			if (!StartActive(e, bonus: false, rule: true)) continue;
			started.Add(e);
		}
		// A custom mode's item effects run like a rule; they're not an event of the cycle.
		if (_itemEffects.CanStart() && _active.All(a => a.Event != _itemEffects) && StartActive(_itemEffects, bonus: false, rule: true))
			started.Add(_itemEffects);
		string title = Config.ModeName.Length > 0 ? Config.ModeName : "本局规则";
		string rules = string.Join("、", started.Select(e => e.Id switch {
			"hero_copy" or "lash_kit" => "全员技能组",
			"shrink" when Config.WholeMatchShrinkScale > 1f => "全员放大",
			"plants_zombies" when Config.TeamKits != null => "分队技能组",
			_ => e.Settings.Title,
		}));
		if (Config.ModeName.Length > 0 || rules.Length > 0)
			Hud.Announce(title, rules.Length > 0 ? $"整局生效：{rules}" : "");
	}

	private void StopCycle() {
		_session++;
		_cycleClock.Cancel();
		foreach (var a in _active.ToList()) EndActive(a, announce: false);
		foreach (var e in _events) e.Shutdown();
		_unlimited.Reset();
		_running = false;
	}

	/// <summary>Match time in seconds, frozen while the game is paused.</summary>
	private static float Clock => GameRules.GameClock;

	/// <summary>Runs every tick: fires the next timed event and bonus endings on the match clock.</summary>
	private void RunSchedule() {
		float now = Clock;
		bool canRoll = _running && (_brawl == null || _brawl.InCombat);
		if (canRoll && now >= _cycleClock.Deadline) TriggerMain(null);
		else if (canRoll && _cycleClock.TakeReminder(now))
			Hud.Announce(Main == null ? "3 秒后开始随机事件" : "3 秒后切换事件", "", duration: 2f);
		foreach (var a in _active.Where(a => a.Bonus && now >= a.EndsAt).ToList())
			EndActive(a, announce: true);
	}

	/// <summary>Replace the timed event.</summary>
	private void TriggerMain(ChaosEvent? forced) {
		if (Main is { } main) EndActive(main, announce: true);
		if (_running && _timed) _cycleClock.Schedule(Clock, Config.IntervalSeconds);
		else _cycleClock.Cancel();
		var next = forced ?? PickEvent(avoidId: _lastId);
		if (next == null) Console.WriteLine("[Chaos] No event could start");
		else if (StartActive(next, bonus: false)) {
			_lastId = next.Id;
			Announce(next, Config.EventTitleFormat);
		}
	}

	/// <summary>An extra event on top of the timed one, ending by itself after BonusDurationSeconds.</summary>
	private void TriggerBonus(string reason, ChaosEvent? forced) {
		var next = forced ?? PickEvent(avoidId: null);
		if (next == null) {
			Console.WriteLine($"[Chaos] {reason}: no bonus event could start");
			return;
		}
		if (!StartActive(next, bonus: true)) return;
		_active[^1].EndsAt = next.Deadline!.Value;
		_active[^1].Duration = Config.BonusDurationSeconds;
		Announce(next, Config.BonusTitleFormat.Replace("{reason}", reason));
	}

	private bool StartActive(ChaosEvent e, bool bonus, bool rule = false) {
		var pawns = Players.GetAllPawns().ToList();
		e.WholeMatch = rule;
		e.Deadline = bonus ? Clock + Config.BonusDurationSeconds
			: !rule && _running && _timed ? _cycleClock.Deadline : null;
		try {
			e.Start(pawns);
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] {e.Id}.Start failed: {ex}");
			SafeEnd(e);
			return false;
		}
		_active.Add(new Active { Event = e, Bonus = bonus, Rule = rule });
		if (e is ShrinkEvent or GiantsVsTinyEvent or ItemEffectsEvent) SyncSizeCamera(pawns);
		_timesRun[e.Id] = _timesRun.GetValueOrDefault(e.Id) + 1;
		Console.WriteLine($"[Chaos] Started {e.Id} ({(rule ? "rule" : bonus ? "bonus" : "main")}) for {pawns.Count} players");
		return true;
	}

	private void EndActive(Active a, bool announce) {
		if (!_active.Remove(a)) return;
		SafeEnd(a.Event);
		if (a.Event is ShrinkEvent or GiantsVsTinyEvent or ItemEffectsEvent) SyncSizeCamera();
		// A replaced timed event is followed straight away by the next one's announcement;
		// only a bonus event ending on its own gets one of its own.
		if (announce && a.Bonus && a.Event is not SinnersSacrificeEvent)
			Hud.Announce(Config.ChatPrefix, Config.EndText.Replace("{title}", a.Event.Settings.Title));
	}

	/// <summary>
	/// Weighted pick among enabled events that aren't running and don't clash with one that is.
	/// Each event's weight is scaled by how often it already ran this match: unseen ones by
	/// <see cref="ChaosConfig.UnseenEventBoost"/>, ones that ran n times divided by 1 + n. That
	/// spreads a match over most events without forcing every one in.
	/// </summary>
	private ChaosEvent? PickEvent(string? avoidId) {
		var running = _active.Select(a => a.Event.Id).ToHashSet();
		var blocked = Conflicts.Where(g => g.Any(running.Contains)).SelectMany(g => g).ToHashSet();
		var candidates = _events.Where(e =>
			e.Settings.Enabled && e.Settings.Weight > 0 &&
			!running.Contains(e.Id) && !blocked.Contains(e.Id) &&
			e.CanStart()).ToList();
		if (Config.AvoidRepeat && avoidId != null && candidates.Count > 1)
			candidates.RemoveAll(e => e.Id == avoidId);
		if (candidates.Count == 0) return null;

		double Weight(ChaosEvent e) {
			int runs = _timesRun.GetValueOrDefault(e.Id);
			return e.Settings.Weight * (runs == 0 ? Config.UnseenEventBoost : 1.0 / (1 + runs));
		}
		double roll = _rng.NextDouble() * candidates.Sum(Weight);
		foreach (var e in candidates) {
			roll -= Weight(e);
			if (roll < 0) return e;
		}
		return candidates[^1];
	}

	private void SyncSizeCamera(IReadOnlyList<CCitadelPlayerPawn>? pawns = null) {
		float amber = 0, sapphire = 0;
		foreach (var a in _active) {
			if (a.Event is ShrinkEvent or GiantsVsTinyEvent) {
				float remaining = a.Event.EffectSeconds;
				amber = Math.Max(amber, remaining);
				sapphire = Math.Max(sapphire, remaining);
			} else if (a.Event is ItemEffectsEvent items) {
				if (items.NeedsSizeCamera(2)) amber = Math.Max(amber, items.EffectSeconds);
				if (items.NeedsSizeCamera(3)) sapphire = Math.Max(sapphire, items.EffectSeconds);
			}
		}
		try {
			_sizeCamera.Sync(pawns ?? Players.GetAllPawns().ToList(), amber, sapphire);
		} catch (Exception ex) {
			// A disconnect during a camera update must not interrupt event cleanup.
			Console.WriteLine($"[Chaos] Size camera sync failed: {ex.Message}");
		}
	}

	private void TickActive() {
		if (GameRules.GamePaused) return;
		if (_running && Config.BonusOnBossKill && (_brawl == null || _brawl.InCombat)) WatchBosses();
		var pawns = Players.GetAllPawns().ToList();
		foreach (var pawn in pawns) DuplicateItemPassives.Sync(pawn);
		DuplicateItemPassives.ForgetDespawned();
		foreach (var a in _active.ToList()) {
			try {
				a.Event.Tick(pawns);
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.Tick failed: {ex}");
			}
		}
		SyncSizeCamera(pawns);
	}

	private readonly HashSet<ChaosEvent> _frameFailed = new();

	private void FrameTickActive() {
		if (GameRules.GamePaused) return;
		if (_brawlPregame && GameRules.IsValid) {
			_brawlPregame = false;
			if (_phase == Phase.Loading && GameRules.GameState != EGameState.PreGameWait)
				GameRules.ChangeGameState(EGameState.PreGameWait);
		}
		if (_phase == Phase.Playing && _brawl is { } brawl) {
			bool wasCombat = brawl.InCombat;
			brawl.Tick();
			if (brawl.InCombat && !wasCombat) {
				if (!_running && !_brawlStarted) {
					_brawlStarted = true;
					StartCycle(Config.FirstEventDelaySeconds, timed: Config.AutoStart);
				}
			} else if (wasCombat && !brawl.InCombat) {
				// The engine removes objectives during scoring. They aren't player kills.
				_bossesScanned = false;
				_bossAlive.Clear();
			}
		}
		_unlimited.Tick();
		DuplicateAuras.Update();
		DuplicateItemPassives.UpdateShots();
		RunSchedule();
		if (!_active.Any(a => a.Event.WantsFrameTick)) return;
		var pawns = Players.GetAllPawns().ToList();
		foreach (var a in _active.ToList()) {
			if (!a.Event.WantsFrameTick || _frameFailed.Contains(a.Event)) continue;
			try {
				a.Event.FrameTick(pawns);
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.FrameTick failed, disabled until the event restarts: {ex}");
				_frameFailed.Add(a.Event); // don't spam the log every tick
			}
		}
	}

	public override HookResult OnAddModifier(AddModifierEvent args) {
		if (_brawl != null && !Config.CinematicIntro && args.ModifierVData?.Name == "modifier_street_brawl_intro_player")
			return HookResult.Stop;
		_unlimited.ReplaceStructure(args);
		foreach (var a in _active) {
			if (a.Event is StealthEvent duel && duel.BlockItemProc(args)) return HookResult.Stop;
			if (a.Event is NoCooldownEvent) _unlimited.OnAdd(args);
		}
		return HookResult.Continue;
	}

	public override HookResult OnTakeDamage(TakeDamageEvent args) {
		if (_phase == Phase.Lobby && args.Entity.DesignerName == "npc_boss_tier3") return HookResult.Stop;
		var result = HookResult.Continue;
		foreach (var a in _active) {
			try {
				if (a.Event.OnTakeDamage(args) != HookResult.Continue) result = HookResult.Stop;
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.OnTakeDamage failed: {ex}");
			}
		}
		return result;
	}

	public override HookResult OnModifyCurrency(ModifyCurrencyEvent args) {
		if (_phase == Phase.Lobby && _practicePurchasesLogged < 3 && args.CurrencyType == ECurrencyType.EGold &&
			args.Amount < 0 && args.Pawn.Controller is { IsBot: false } player) {
			_practicePurchasesLogged++;
			Console.WriteLine($"[Chaos] Waiting shop: slot={player.Slot} souls={args.Amount} source={args.Source} at={args.Pawn.Position}");
		}
		var result = HookResult.Continue;
		foreach (var a in _active) {
			try {
				if (a.Event.OnModifyCurrency(args) != HookResult.Continue) result = HookResult.Stop;
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.OnModifyCurrency failed: {ex}");
			}
		}
		return result;
	}

	// The in-game hero menu sends these; once the match is on, a hero is locked in.
	private static readonly HashSet<string> HeroChangeCommands = ["selecthero", "clearhero", "nexthero", "prevhero"];
	private bool _loggedHeroLock;

	/// <summary>Client commands: the hero lock, then each active event (melee_fists closes the shop this way).</summary>
	public override HookResult OnClientConCommand(ClientConCommandEvent args) {
		if (args.Controller is not { } player) return HookResult.Continue;
		if (_brawl != null && player.TeamNum == 1 && HeroChangeCommands.Contains(args.Command)) {
			Hud.Announce("请先选择阵营", "", player.Recipients, 2f);
			return HookResult.Stop;
		}
		bool purchasing = args.Command is "buyitem" or "buyactiveitem" or "buydependentitem"
			|| (args.Command == "quickbuy" && args.Args.ElementAtOrDefault(1) == "purchase");
		if (purchasing || args.Command == "sellitem") {
			if (_phase == Phase.Lobby && !player.IsBot && HasChoice(player) &&
				player.GetHeroPawn() is { IsValid: true, IsAlive: true } pawn)
				EnableWaitingShop(pawn);
			DuplicateItemUpgrades.Finish(player.Slot);
		}
		if (_phase == Phase.Playing && Config.LockHeroes && HeroChangeCommands.Contains(args.Command)
			&& GameRules.GameState == EGameState.GameInProgress && player.GetHeroPawn() is { IsValid: true }) {
			if (!_loggedHeroLock) {
				_loggedHeroLock = true;
				Console.WriteLine($"[Chaos] Refused {args.Command} from {player.PlayerName}: heroes are locked once the match is on (LockHeroes)");
			}
			return HookResult.Stop;
		}
		var result = HookResult.Continue;
		foreach (var a in _active) {
			try {
				if (a.Event.OnClientCommand(player, args.Command, args.Args) != HookResult.Continue) result = HookResult.Stop;
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.OnClientCommand failed: {ex}");
			}
		}
		// Copies can outlive the event. A sale must remove only one.
		if (result == HookResult.Continue && args.Command == "sellitem" && DuplicateItemsEvent.SellOneCopy(player, args.Args) == HookResult.Stop)
			result = HookResult.Stop;
		if (result == HookResult.Continue && purchasing) DuplicateItemUpgrades.BeforePurchase(player, Timer.NextTick);
		return result;
	}

	public override void OnEntityStartTouch(EntityTouchEvent args) {
		foreach (var a in _active) {
			try {
				a.Event.OnStartTouch(args);
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.OnStartTouch failed: {ex}");
			}
		}
	}

	public override void OnEntitySpawned(EntitySpawnedEvent args) {
		var name = args.Entity.DesignerName;
		Kits.TrackSpawn(args.Entity, name);
		TrackMapEntity(args.Entity, name);
		// The rift (koth) zone: the circle players capture in didn't show; see when and what spawns.
		if (name.Contains("koth", StringComparison.Ordinal))
			Console.WriteLine($"[Chaos] Rift: spawned {args.Entity.DesignerName} ({args.Entity.Classname}) at {args.Entity.Position}");
		if (_running && Config.BonusOnBossKill && (_brawl == null || _brawl.InCombat)) TrackBoss(args.Entity);
		foreach (var a in _active) {
			try {
				a.Event.OnEntitySpawned(args);
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.OnEntitySpawned failed: {ex}");
			}
		}
	}

	public override void OnAbilityAttempt(AbilityAttemptEvent args) {
		foreach (var a in _active) {
			try {
				a.Event.OnAbilityAttempt(args);
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.OnAbilityAttempt failed: {ex}");
			}
		}
	}

	private void SafeEnd(ChaosEvent e) {
		_frameFailed.Remove(e);
		try {
			e.End();
		} catch (Exception ex) {
			Console.WriteLine($"[Chaos] {e.Id}.End failed: {ex}");
		}
	}

	// Walkers and the mid boss, by entity handle: the entity, why it counts, alive last time we looked.
	private readonly Dictionary<uint, (CBaseEntity Entity, string Reason, bool Alive)> _bossAlive = new();
	private bool _bossesScanned;

	/// <summary>Remembers walkers and mid bosses as they spawn, so watching them needs no entity scan.</summary>
	private void TrackBoss(CBaseEntity e) {
		if (Config.BonusTriggers.TryGetValue(e.DesignerName, out var reason))
			_bossAlive[e.EntityHandle] = (e, reason, e.IsAlive);
	}

	/// <summary>
	/// The game raises no event when a walker or the mid boss dies, so this looks once a second at
	/// the few it tracks: one that was alive and is now dead or gone counts as killed.
	/// </summary>
	private void WatchBosses() {
		if (GameRules.GameState != EGameState.GameInProgress) {
			_bossAlive.Clear(); // map changes and the end of a match delete them without a kill
			_bossesScanned = false;
			return;
		}
		// Bosses spawned before the plugin was watching (plugin loaded mid-match): one full scan.
		if (!_bossesScanned) {
			_bossesScanned = true;
			foreach (var e in Entities.All) TrackBoss(e);
		}
		foreach (var (handle, (entity, reason, wasAlive)) in _bossAlive.ToList()) {
			bool exists = entity.IsValid;
			bool alive = exists && entity.IsAlive;
			if (wasAlive && !alive) TriggerBonus(reason, null);
			if (exists) _bossAlive[handle] = (entity, reason, alive);
			else _bossAlive.Remove(handle);
		}
	}

	#endregion

	#region Presentation

	private void Announce(ChaosEvent e, string titleFormat) {
		Hud.Announce(titleFormat.Replace("{title}", e.Settings.Title), e.Settings.Description.Replace("{hero}", e.AnnounceDetail ?? ""));

		if (!string.IsNullOrEmpty(Config.AnnounceSound))
			foreach (var pawn in Players.GetAllPawns())
				pawn.EmitSound(Config.AnnounceSound);
	}

	#endregion

	#region Commands

	[Command("chaos_start", ConsoleOnly = true, Description = "Start the random event cycle", Permission = "chaos.admin")]
	public void CmdStart(Caller caller) {
		RequireLiveMatch();
		StartCycle(Config.FirstEventDelaySeconds);
		caller.Reply("[Chaos] Cycle started.");
	}

	[Command("chaos_stop", ConsoleOnly = true, Description = "Stop the cycle and end the current event", Permission = "chaos.admin")]
	public void CmdStop(Caller caller) {
		StopCycle();
		caller.Reply("[Chaos] Cycle stopped.");
	}

	[Command("chaos_next", ConsoleOnly = true, Description = "Replace the timed event now: chaos_next [event_id]", Permission = "chaos.admin")]
	public void CmdNext(Caller caller, params string[] args) {
		RequireLiveMatch();
		var forced = args.Length > 0 ? FindStartable(args[0]) : null;
		if (forced != null && _active.Any(a => a.Bonus && a.Event == forced))
			throw new CommandException($"[Chaos] {forced.Id} is already running as a bonus event.");
		TriggerMain(forced);
	}

	[Command("chaos_bonus", ConsoleOnly = true, Description = "Start an extra event as if a boss died: chaos_bonus [event_id]", Permission = "chaos.admin")]
	public void CmdBonus(Caller caller, params string[] args) {
		RequireLiveMatch();
		var forced = args.Length > 0 ? FindStartable(args[0]) : null;
		if (forced != null && _active.Any(a => a.Event == forced))
			throw new CommandException($"[Chaos] {forced.Id} is already running.");
		TriggerBonus(Config.ManualBonusReason, forced);
	}

	private void RequireLiveMatch() {
		if (_phase != Phase.Playing || GameRules.GameState != EGameState.GameInProgress)
			throw new CommandException("[Chaos] 请在正式比赛开始后触发事件。");
	}

	private ChaosEvent FindStartable(string id) {
		var e = _events.FirstOrDefault(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
			?? throw new CommandException($"[Chaos] Unknown event \"{id}\". Try chaos_list.");
		if (!e.CanStart())
			throw new CommandException($"[Chaos] {e.Id} can't start right now (check the server log).");
		return e;
	}

	/// <summary>
	/// Bots to test events alone: chaos_bot [count] [ally|enemy]. From the server console (or RCON)
	/// "ally"/"enemy" are relative to the first human player, and bots spawn next to them. With no
	/// human in the game, the bots go to both teams in turn, near their own base.
	/// </summary>
	[Command("chaos_bot", ConsoleOnly = true, Description = "Add bots near you: chaos_bot [count] [ally|enemy]", Permission = "chaos.admin")]
	public void CmdBot(Caller caller, params string[] args) {
		int count = args.Length > 0 && int.TryParse(args[0], out var n) ? Math.Clamp(n, 1, 10) : 1;
		var pawn = caller.Player?.GetHeroPawn() ?? Players.GetAllPawns().FirstOrDefault(p => p.BotBrain == null);
		if (pawn == null) {
			Bots.SetAiEnabled(true);
			int placed = 0;
			for (int i = 0; i < count; i++) {
				int side = i % 2 == 0 ? AmberTeam : SapphireTeam;
				var home = Entities.ByDesignerName("npc_boss_tier3").FirstOrDefault(e => e.IsValid && e.TeamNum == side)?.Position;
				if (home == null) continue;
				var spot = Nav.GetRandomPoint(home.Value, 600f, 1500f) ?? home.Value;
				if (Bots.Add(null, side, spot) != null) placed++;
			}
			caller.Reply($"[Chaos] no human player: added {placed}/{count} bots, both teams in turn");
			return;
		}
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

	[Command("chaos_list", ConsoleOnly = true, Description = "List the random events")]
	public void CmdList(Caller caller) {
		foreach (var e in _events) {
			var s = e.Settings;
			var a = _active.FirstOrDefault(a => a.Event == e);
			var state = a == null ? "" : a.Rule ? " ◀ rule" : a.Bonus ? " ◀ bonus" : " ◀ main";
			caller.Reply($"{e.Id}: {s.Title} (enabled={s.Enabled}, weight={s.Weight}){state}");
		}
		caller.Reply($"[Chaos] running={_running}, interval={Config.IntervalSeconds}s, bonus={Config.BonusDurationSeconds}s on boss kill={Config.BonusOnBossKill}");
	}

	#endregion
}
