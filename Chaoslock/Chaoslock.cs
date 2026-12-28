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

	private Dictionary<string, Lazy<ChaosEvent>> _events = new();
	private readonly List<Active> _active = new();
	// Callbacks can end events. Allocate a stable iteration view only when membership changes.
	private Active[] _snapshot = [];
	private bool _checkInventory;
	private bool _sawDuplicates;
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
		_checkInventory = isReload;
		bool tookOldConfig = TakeOverOldConfig();
		_tickTimer = Timer.Every(1.Seconds(), TickActive);
		// The 对局 page's map follows the state: four times a second keeps heroes moving smoothly.
		_stateTimer = Timer.Every(250.Milliseconds(), EmitState);
		_frameTimer = Timer.Every(1.Ticks(), FrameTickActive);
		_roomTimer = Timer.Every(250.Milliseconds(), TickRoom);
		Console.WriteLine($"[Chaos] {(isReload ? "Reloaded" : "Loaded")} with {_events.Count} registered events (on demand)");

		if (tookOldConfig) Timer.Once(2.Ticks(), () => Server.ExecuteCommand("dw_reloadconfig Chaoslock"));

		// Hot reload mid-match: pick the cycle back up.
		// OnUnload restored the engine's seasonal default. A live map won't
		// emit the waiting / pregame notifications again after a DLL reload.
		if (isReload && GameRules.IsValid && Server.MapName == MatchMap &&
			GameRules.GameState is EGameState.GameInProgress or EGameState.PreGameWait &&
			AppContext.GetData(WaitingMapKey) as string != MatchMap)
			ItemSlots.ConfigureChristmas(Config.ChristmasMode);
		if (isReload && GameRules.GameState == EGameState.GameInProgress) {
			if (InHideout || AppContext.GetData(WaitingMapKey) is string waiting && waiting == Server.MapName) {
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

	// Keep the same eligibility rules as PickEvent. A rule always runs regardless
	// of its random weight and excludes mutually exclusive candidates.
	internal static bool MayRun(ChaosConfig config, string id) {
		if (config.Rules.Contains(id)) return true;
		if (!config.AutoStart && !config.BonusOnBossKill) return false;
		return RandomEligible(config, id);
	}

	// Rules reserve their event and conflicts even while the intro timer is pending.
	private static bool RandomEligible(ChaosConfig config, string id) =>
		!config.Rules.Contains(id) && config.SettingsFor(id) is { Enabled: true, Weight: > 0 }
			&& !Conflicts.Any(group => group.Contains(id) && group.Any(config.Rules.Contains));

	internal static HashSet<string> PlanHeroes(ChaosConfig config, IEnumerable<string> picks, bool lobby) {
		var heroes = new HashSet<string>(picks);
		if (lobby) return heroes;
		if (MayRun(config, "ability_shuffle")) {
			foreach (var name in config.ShuffleExtraAbilities.Concat(config.ShuffleExtraUltimates))
				if (AbilityShuffleEvent.ExtraOwner(name) is string owner && !config.KitSwapExcludedHeroes.Contains(owner)) heroes.Add(owner);
		}
		if (MayRun(config, "werewolf")) heroes.Add("hero_werewolf");
		if (MayRun(config, "goo_ball")) heroes.Add("hero_viscous");
		if (MayRun(config, "hotel")) heroes.Add("hero_doorman");
		if (MayRun(config, "lash_kit")) heroes.Add("hero_lash");
		if (MayRun(config, "plants_zombies")) {
			if (config.Rules.Contains("plants_zombies") && config.TeamKits is { } teams) {
				foreach (var team in teams)
					foreach (var h in team.Slots)
						if (HeroKits.All.ContainsKey(h) && !config.KitSwapExcludedHeroes.Contains(h)) heroes.Add(h);
			} else heroes.UnionWith(PlantsVsZombiesEvent.Heroes);
		}
		if (MayRun(config, "hero_copy")) {
			foreach (var h in config.HeroCopySlots)
				if (HeroKits.All.ContainsKey(h)) heroes.Add(h);
			if (HeroKits.All.ContainsKey(config.HeroCopyHero)) heroes.Add(config.HeroCopyHero);
			else if (!HeroCopyEvent.KeepOriginals(config, config.Rules.Contains("hero_copy")) && config.HeroCopyPrecacheCount > 0) {
				var pool = HeroKits.All.Keys.Where(h => !heroes.Contains(h) && !config.KitSwapExcludedHeroes.Contains(h)).ToArray();
				_rng.Shuffle(pool);
				heroes.UnionWith(pool.Take(config.HeroCopyPrecacheCount));
			}
		}
		return heroes;
	}

	// Native effects must be loaded during map precache, never on a live game tick.
	public override void OnPrecacheResources() {
		bool lobby = _phase is Phase.Lobby or Phase.ReloadingLobby;
		var picks = _choices.Values.Where(c => Enum.IsDefined(c.Hero)).Select(c => c.Hero.ToHeroName()).Distinct().ToArray();
		var heroes = PlanHeroes(Config, picks, lobby);
		PrecachedHeroes.Clear();
		foreach (var hero in heroes) {
			Precache.AddHero(hero);
			PrecachedHeroes.Add(hero);
		}
		RiftTroopersEvent.DeathReady = !lobby && MayRun(Config, "rift_troopers");
		if (RiftTroopersEvent.DeathReady) Precache.AddResource(RiftTroopersEvent.DeathParticle);
		Console.WriteLine($"[Chaos] Precache: picks={picks.Length}, extra heroes={heroes.Count - picks.Length}, rift={RiftTroopersEvent.DeathReady}");
	}

	/// <summary>Heroes precached for this map; events may only borrow from these or from heroes in the match.</summary>
	public static HashSet<string> PrecachedHeroes { get; } = new();

	public override void OnUnload() {
		_roomTimer?.Cancel();
		ItemSlots.RestoreChristmas();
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
		Console.WriteLine($"[Chaos] Config reloaded: timed={Config.AutoStart}, boss={Config.BonusOnBossKill}, rules={Config.Rules.Count}");
	}

	private UnlimitedEffects? _unlimited;
	private readonly SizeCamera _sizeCamera = new();

	private void BuildEvents() {
		_events = new(StringComparer.OrdinalIgnoreCase) {
			["ability_shuffle"] = new(() => new AbilityShuffleEvent(Config)),
			["legendary_item"] = new(() => new LegendaryItemEvent(Config)),
			// Neither is forced. The werewolf transforms by itself once its meter is full
			// (m_bAutoTransformOnReadyComplete) and keepCharged keeps it full; pressing it as well
			// re-triggered the transformation. Casting the goo ball for players never took (its icon
			// just flashed), so they roll it themselves. Both then last the whole event (sustain).
			["werewolf"] = new(() => new UltSwapEvent(Config, "werewolf", "ability_werewolf_transformation", "hero_werewolf", keepCharged: true, sustain: true, maxLevel: true)),
			["goo_ball"] = new(() => new UltSwapEvent(Config, "goo_ball", "viscous_goo_bowling_ball", "hero_viscous", sustain: true, maxLevel: true)),
			["hotel"] = new(() => new HotelEvent(Config)),
			["hero_copy"] = new(() => new HeroCopyEvent(Config)),
			["lash_kit"] = new(() => new HeroCopyEvent(Config, "lash_kit", "hero_lash", c => c.LashCooldownSeconds, maxLevel: true)),
			["plants_zombies"] = new(() => new PlantsVsZombiesEvent(Config)),
			["giants_tiny"] = new(() => new GiantsVsTinyEvent(Config)),
			["shrink"] = new(() => new ShrinkEvent(Config)),
			["enhanced_shop"] = new(() => new ConVarEvent(Config, "enhanced_shop", "citadel_item_purchases_force_enhanced")),
			["corrupted_shop"] = new(() => new ConVarEvent(Config, "corrupted_shop", "citadel_item_purchases_force_corrupted")),
			["rejuv_stones"] = new(() => new RejuvSpawnEvent(Config)),
			["sinners_sacrifice"] = new(() => new SinnersSacrificeEvent(Config, vault => _mapVaults.Add(vault))),
			["duplicate_items"] = new(() => new DuplicateItemsEvent(Config)),
			["no_cooldown"] = new(() => new NoCooldownEvent(Config, _unlimited ??= new())),
			["rift_troopers"] = new(() => new RiftTroopersEvent(Config, () => Timer)),
			// Parked until it works: friendly_fire (the game ignores mp_friendlyfire).
			["all_flex_slots"] = new(() => new FlexSlotsEvent(Config)),
			["rapid_stamina"] = new(() => new StaminaEvent(Config)),
			["stealth"] = new(() => new StealthEvent(Config)),
			["seraphim_wings"] = new(() => new GiveItemsEvent(Config, "seraphim_wings", c => c.SeraphimItems)),
			["melee_fists"] = new(() => new MeleeFistsEvent(Config)),		};
	}

	public override void OnGameStateChanged(EGameState newState) {
		Console.WriteLine($"[Chaos] Room: {_phase} -> {newState} t={GlobalVars.CurTime:F2}");
		if (_phase is Phase.ReloadingLobby or Phase.ReloadingMatch) return;
		if (Server.MapName == MatchMap && newState is (EGameState.WaitingForPlayersToJoin or EGameState.PreGameWait))
			ItemSlots.ConfigureChristmas(Config.ChristmasMode);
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
			ScheduleLobbyReturn();
			StopCycle();
		}
	}

	public override void OnClientDisconnect(ClientDisconnectedEvent args) {
		_playerTickets.Remove(args.Slot);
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
		if (Config.Rules.Count > 0 || Config.ItemEffects.Count > 0 || Config.ModeName.Length > 0) {
			// After the intro, so the announcement isn't lost behind it and every hero has spawned.
			int session = _session;
			int delay = _brawl == null && Config.CinematicIntro && GameRules.GameClock < 15 ? 11 : 1;
			Timer.Once(delay.Seconds(), () => { if (_running && session == _session) StartRules(); });
		}
	}

	/// <summary>Starts the mode's whole-match rules and announces the mode.</summary>
	private void StartRules() {
		var started = new List<ChaosEvent>();
		// Fixed equipment takes priority over a random draw when space is limited.
		void StartItems() {
			if (Config.ItemEffects.Count == 0 || _active.Any(a => a.Event is ItemEffectsEvent)) return;
			var items = new ItemEffectsEvent(Config);
			if (StartActive(items, bonus: false, rule: true)) started.Add(items);
		}
		foreach (var id in Config.Rules) {
			if (!_events.TryGetValue(id, out var entry)) {
				Console.WriteLine($"[Chaos] Rule {id}: no such event");
				continue;
			}
			var running = _active.Select(a => a.Event.Id).ToHashSet();
			if (running.Contains(id) || Conflicts.Any(g => g.Contains(id) && g.Any(running.Contains))) {
				Console.WriteLine($"[Chaos] Rule {id}: clashes with an event already running, skipped");
				continue;
			}
			if (id == "legendary_item") StartItems();
			var e = entry.Value;
			if ((e is UltSwapEvent || e is PlantsVsZombiesEvent && Config.TeamKits == null) && !e.CanStart()) continue;
			if (!StartActive(e, bonus: false, rule: true)) continue;
			started.Add(e);
		}
		StartItems();
		string title = Config.ModeName.Length > 0 ? Config.ModeName : "本局规则";
		string rules = string.Join("、", started.Select(e => e.Id switch {
			"hero_copy" or "lash_kit" => "全员技能组",
			"legendary_item" => $"随机传说 ×{Config.WholeMatchLegendaryCount}",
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
		foreach (var a in _snapshot) EndActive(a, announce: false);
		foreach (var entry in _events.Values)
			if (entry.IsValueCreated) entry.Value.Shutdown();
		_unlimited?.Reset();
		_running = false;
	}

	/// <summary>Match time in seconds, frozen while the game is paused.</summary>
	private static float Clock => GameRules.GameClock;

	/// <summary>Runs every tick: fires the next timed event and bonus endings on the match clock.</summary>
	private void RunSchedule() {
		bool canRoll = _running && _timed && (_brawl == null || _brawl.InCombat);
		if (!canRoll && !_active.Exists(a => a.Bonus)) return;
		float now = Clock;
		if (canRoll && now >= _cycleClock.Deadline) TriggerMain(null);
		else if (canRoll && _cycleClock.TakeReminder(now))
			Hud.Announce(Main == null ? "3 秒后开始随机事件" : "3 秒后切换事件", "", duration: 2f);
		foreach (var a in _snapshot)
			if (a.Bonus && now >= a.EndsAt) EndActive(a, announce: true);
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
		_snapshot = _active.ToArray();
		if (e is ShrinkEvent or GiantsVsTinyEvent or ItemEffectsEvent) SyncSizeCamera(pawns);
		_timesRun[e.Id] = _timesRun.GetValueOrDefault(e.Id) + 1;
		Console.WriteLine($"[Chaos] Started {e.Id} ({(rule ? "rule" : bonus ? "bonus" : "main")}) for {pawns.Count} players");
		return true;
	}

	private void EndActive(Active a, bool announce) {
		if (!_active.Remove(a)) return;
		_snapshot = _active.ToArray();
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
		var candidates = new List<ChaosEvent>();
		foreach (var (id, entry) in _events) {
			if (running.Contains(id) || blocked.Contains(id) || !RandomEligible(Config, id)) continue;
			var e = entry.Value;
			if (e.CanStart()) candidates.Add(e);
		}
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
		bool watchBoss = _running && Config.BonusOnBossKill && (_brawl == null || _brawl.InCombat);
		// Copies survive their event. Also check inventories after plugin reload and
		// native brawl drafts, which can grant items outside the shop command path.
		bool copies = _checkInventory || _sawDuplicates || DuplicateItemPassives.HasWork;
		bool needPawns = _snapshot.Length != 0 || copies || _sizeCamera.HasActive;
		if ((!watchBoss && !needPawns) || GameRules.GamePaused) return;
		if (watchBoss) WatchBosses();
		if (!needPawns && _snapshot.Length == 0) return;
		var pawns = Players.GetAllPawns().ToList();
		if (copies) {
			_checkInventory = false;
			_sawDuplicates = false;
			foreach (var pawn in pawns) _sawDuplicates |= DuplicateItemPassives.Sync(pawn);
			DuplicateItemPassives.ForgetDespawned();
		}
		foreach (var a in _snapshot) {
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
		if (_openingMap != null) SendState();
		if (!_brawlPregame && (_phase != Phase.Playing || _brawl == null) && _snapshot.Length == 0
			&& !(_running && _timed) && _unlimited?.HasWork != true && !DuplicateItemPassives.HasWork) return;
		if (GameRules.GamePaused) return;
		if (_brawlPregame && GameRules.IsValid) {
			_brawlPregame = false;
			if (_phase == Phase.Loading && GameRules.GameState != EGameState.PreGameWait)
				GameRules.ChangeGameState(EGameState.PreGameWait);
		}
		if (_phase == Phase.Playing && _brawl is { } brawl) {
			bool wasCombat = brawl.InCombat;
			brawl.Tick();
			if (brawl.TakeInventoryChange()) _checkInventory = true;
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
		_unlimited?.Tick();
		DuplicateAuras.Update();
		DuplicateItemPassives.UpdateShots();
		RunSchedule();
		IReadOnlyList<CCitadelPlayerPawn>? pawns = null;
		foreach (var a in _snapshot) {
			if (_frameFailed.Contains(a.Event)) continue;
			try {
				if (!a.Event.FrameDue()) continue;
				if (a.Event.NeedsFramePawns) pawns ??= Players.GetAllPawns().ToList();
				a.Event.FrameTick(pawns ?? Array.Empty<CCitadelPlayerPawn>());
			} catch (Exception ex) {
				Console.WriteLine($"[Chaos] {a.Event.Id}.FrameTick failed, disabled until the event restarts: {ex}");
				_frameFailed.Add(a.Event); // don't spam the log every tick
			}
		}
	}

	public override HookResult OnAddModifier(AddModifierEvent args) {
		if (_brawl != null && !Config.CinematicIntro && args.ModifierVData?.Name == "modifier_street_brawl_intro_player")
			return HookResult.Stop;
		_unlimited?.ReplaceStructure(args);
		foreach (var a in _active) {
			if (a.Event is StealthEvent duel && duel.BlockItemProc(args)) return HookResult.Stop;
			if (a.Event is NoCooldownEvent) _unlimited?.OnAdd(args);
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
		bool watchBoss = _running && Config.BonusOnBossKill && (_brawl == null || _brawl.InCombat);
		if (_phase == Phase.Lobby && _lobbyStarted && args.Entity.DesignerName == "citadel_team_manager")
			_practiceTeams = null;
		if (_mapEnabled && _phase != Phase.Lobby) TrackMapEntity(args.Entity, args.Entity.DesignerName);
		if (watchBoss) TrackBoss(args.Entity);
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
		if (forced != null && _active.Any(a => (a.Bonus || a.Rule) && a.Event.Id == forced.Id))
			throw new CommandException($"[Chaos] {forced.Id} is already running as a rule or bonus event.");
		TriggerMain(forced);
	}

	[Command("chaos_bonus", ConsoleOnly = true, Description = "Start an extra event as if a boss died: chaos_bonus [event_id]", Permission = "chaos.admin")]
	public void CmdBonus(Caller caller, params string[] args) {
		RequireLiveMatch();
		var forced = args.Length > 0 ? FindStartable(args[0]) : null;
		if (forced != null && _active.Any(a => a.Event.Id == forced.Id))
			throw new CommandException($"[Chaos] {forced.Id} is already running.");
		TriggerBonus(Config.ManualBonusReason, forced);
	}

	private void RequireLiveMatch() {
		if (_phase != Phase.Playing || GameRules.GameState != EGameState.GameInProgress)
			throw new CommandException("[Chaos] 请在正式比赛开始后触发事件。");
	}

	private ChaosEvent FindStartable(string id) {
		var e = _events.GetValueOrDefault(id)?.Value
			?? throw new CommandException($"[Chaos] Unknown event \"{id}\". Try chaos_list.");
		if (!e.CanStart()) {
			if (e is UltSwapEvent or PlantsVsZombiesEvent or HeroCopyEvent)
				throw new CommandException($"[Chaos] {e.Id} 缺少可用英雄资源，请在玩法中启用对应事件并重开地图。");
			throw new CommandException($"[Chaos] {e.Id} can't start right now (check the server log).");
		}
		return e;
	}

	/// <summary>
	/// Explicit teams always spawn near their own base. Legacy ally/enemy commands still
	/// use the first human as their reference, alternating teams when nobody is playing.
	/// </summary>
	[Command("chaos_bot", ConsoleOnly = true, Description = "Add bots: chaos_bot [count] [amber|sapphire|ally|enemy]", Permission = "chaos.admin")]
	public void CmdBot(Caller caller, params string[] args) {
		int count = args.Length > 0 && int.TryParse(args[0], out var n) ? Math.Clamp(n, 1, 10) : 1;
		int? requested = args.ElementAtOrDefault(1)?.ToLowerInvariant() switch {
			"amber" => AmberTeam, "sapphire" => SapphireTeam, _ => null,
		};
		var pawn = requested.HasValue ? null : caller.Player?.GetHeroPawn() ?? Players.GetAllPawns().FirstOrDefault(p => p.BotBrain == null);
		if (pawn == null) {
			Bots.SetAiEnabled(true);
			int placed = 0;
			for (int i = 0; i < count; i++) {
				int side = requested ?? (i % 2 == 0 ? AmberTeam : SapphireTeam);
				var home = Entities.ByDesignerName("npc_boss_tier3").FirstOrDefault(e => e.IsValid && e.TeamNum == side)?.Position;
				if (home == null) continue;
				var spot = Nav.GetRandomPoint(home.Value, 600f, 1500f) ?? home.Value;
				if (Bots.Add(null, side, spot) != null) placed++;
			}
			var destination = requested switch { AmberTeam => "amber", SapphireTeam => "sapphire", _ => "both teams in turn" };
			caller.Reply($"[Chaos] added {placed}/{count} bots, {destination}");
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
		foreach (var id in _events.Keys) {
			var s = Config.SettingsFor(id);
			var a = _active.FirstOrDefault(a => a.Event.Id == id);
			var state = a == null ? "" : a.Rule ? " ◀ rule" : a.Bonus ? " ◀ bonus" : " ◀ main";
			caller.Reply($"{id}: {s.Title} (enabled={s.Enabled}, weight={s.Weight}){state}");
		}
		caller.Reply($"[Chaos] running={_running}, interval={Config.IntervalSeconds}s, bonus={Config.BonusDurationSeconds}s on boss kill={Config.BonusOnBossKill}");
	}

	#endregion
}
