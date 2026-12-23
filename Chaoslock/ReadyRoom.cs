using Chaoslock.Events;
using DeadworksManaged.Api;

namespace Chaoslock;

public partial class Chaoslock {
	private enum Phase { Lobby, ReloadingLobby, ReloadingMatch, Loading, Warmup, Playing, PostGame }
	private const int LobbyReturnSeconds = 8;
	private float _returnAt;
	private Phase _phase = Phase.Lobby;
	private readonly ReadyCheck _ready = new();
	private readonly Dictionary<int, ulong> _lobbySlots = new();
	private readonly HashSet<int> _joining = new();
	private readonly record struct Choice(int Team, Heroes Hero);
	private readonly Dictionary<ulong, Choice> _choices = new();
	private readonly HashSet<ulong> _loaded = new();
	private readonly HashSet<ulong> _restored = new();
	private int _lastReported = -1;
	private float? _loadDeadline;
	private float _nextLobbyTick;
	private bool _lobbyStarted;
	private bool _shopLogged;
	private int _practicePurchasesLogged;
	private IHandle? _roomTimer;

	private static bool PlayingTeam(int team) => team is AmberTeam or SapphireTeam;
	private static bool HasChoice(CCitadelPlayerController c) =>
		c.PlayerSteamId != 0 && c.GetHeroPawn() is { IsValid: true } p && PlayingTeam(p.TeamNum) && (int)p.HeroID > 0;

	private static IEnumerable<CCitadelPlayerController> Humans() =>
		Players.GetAll().Where(c => c.IsValid && !c.IsBot && Players.IsConnected(c.Slot) && c.TeamNum != 1);

	// The ready roster belongs to the practice map. Only identities and picks cross the reload.
	private const string WaitingMapKey = "Chaoslock.WaitingMap";
	private readonly Dictionary<string, string> _roomDefaults = new();
	private float? _introUntil;
	private bool _introDeferred;

	// These settings survive changelevel. Restore the host's values before the next map.
	private void SetRoomVar(string name, string value) {
		if (ConVar.Find(name) is not { } cv) {
			Console.WriteLine($"[Chaos] Missing room cvar: {name}");
			return;
		}
		_roomDefaults.TryAdd(name, cv.GetString());
		if (!cv.SetString(value)) Console.WriteLine($"[Chaos] Cannot set {name} to {value}");
		else Console.WriteLine($"[Chaos] Room: {name}={cv.GetString()}");
	}

	private void RestoreRoomVars() {
		foreach (var (name, value) in _roomDefaults) ConVar.Find(name)?.SetString(value);
		_roomDefaults.Clear();
	}

	private void StartRoomMap() {
		_returnAt = 0;
		RestoreRoomVars();
		// Only the completed ready countdown may skip the lobby on the new map.
		bool formal = _phase == Phase.ReloadingMatch;
		_practiceTeams = _practiceBarriers = null;
		_phase = formal ? Phase.Loading : Phase.Lobby;
		AppContext.SetData(WaitingMapKey, formal ? null : Server.MapName);
		_introUntil = null;
		_introDeferred = false;
		if (formal) {
			SetRoomVar("citadel_match_intro_force_enabled", "true");
			SetRoomVar("citadel_match_intro_style", "1");
			SetRoomVar("citadel_match_intro_duration_simple", "5");
		} else {
			_choices.Clear();
			SetRoomVar("citadel_cinematic_intro_enabled", "-1");
			SetRoomVar("citadel_start_players_on_zipline", "false");
			SetRoomVar("citadel_trooper_spawn_enabled", "false");
			SetRoomVar("citadel_pregame_wait_duration", "0");
			SetRoomVar("citadel_player_override_spawn_time", "1");
			// Only positive values enable the game's initial-spawn overrides.
			// Leave the normal respawn intervals untouched.
			SetRoomVar("citadel_neutral_spawn_enabled", "true");
			SetRoomVar("citadel_breakable_prop_breakable_enabled", "true");
			SetRoomVar("citadel_powerup_spawn_enabled", "true");
			foreach (string kind in new[] { "breakable_prop", "powerup" })
				SetRoomVar($"citadel_{kind}_initial_spawn_time_override", "1");
		}
		_lobbyStarted = false;
		_shopLogged = false;
		_practicePurchasesLogged = 0;
		_nextLobbyTick = 0;
		_ready.Reset();
		_lobbySlots.Clear();
		_joining.Clear();
		_loaded.Clear();
		_restored.Clear();
		_lastReported = -1;
		_loadDeadline = null;
		GameRules.SetWaitingForPlayersRoster(0, (uint)_choices.Count);
		Console.WriteLine($"[Chaos] Room: {_phase}, returning players={_choices.Count}");
	}

	// Native gameplay enables the full HUD and manual zipline use. The room
	// remains separate from the event cycle, objective victory and hero lock.
	private void BeginWaiting() {
		if (_lobbyStarted) return;
		_lobbyStarted = true;
		GameRules.SetGameStartTime(GlobalVars.CurTime);
		OpenPracticeMap();
		Timer.Once(1.Seconds(), SpawnWaitingCamps);
		Console.WriteLine($"[Chaos] Waiting for .r, state={GameRules.GameState}");
	}

	// Midtown uses per-camp start times. Fill each camp once after its spawn
	// points initialize, including the mid boss. The map handles later respawns.
	private void SpawnWaitingCamps() {
		if (_phase != Phase.Lobby || !_lobbyStarted || !GameRules.IsValid
			|| GameRules.GameState != EGameState.GameInProgress) return;
		var camps = Entities.ByDesignerName("info_neutral_trooper_camp").Where(c => c.IsValid).ToArray();
		foreach (var camp in camps) camp.AcceptInput("SpawnNeutrals");
		Console.WriteLine($"[Chaos] Waiting map: requested first spawn at {camps.Length} camps");
	}

	private void BeginPregame() {
		if (_phase == Phase.Loading) {
			if (_choices.Count > _loaded.Count && !LoadingExpired()) return;
			_phase = Phase.Warmup;
			RestoreRoomVars();
			_restored.Clear(); // Recheck once in case the engine reset picks during hero selection.
			GameRules.SetWaitingForPlayersRoster(0, 0);
			RestoreChoices();
		}
		if (_phase == Phase.Warmup) BeginWarmup();
	}

	private CBaseEntity[]? _practiceTeams, _practiceBarriers;

	private void OpenPracticeMap() {
		// Keep enforcing the waiting-room rules, but don't walk the entire entity
		// table three times each second. Refresh on map change or replacement.
		if (_practiceTeams is not { Length: >= 2 } || _practiceTeams.Any(t => !t.IsValid))
			_practiceTeams = FlexSlotsEvent.Teams().ToArray();
		if (_practiceBarriers == null || _practiceBarriers.Any(b => !b.IsValid))
			_practiceBarriers = Barriers().ToArray();
		FlexSlotsEvent.UnlockAll(notify: false, teams: _practiceTeams);
		foreach (var b in _practiceBarriers)
			if (b.IsValid && b.GetField<int>("CFuncBrush"u8, "m_iDisabled"u8) == 0) b.AcceptInput("Disable");
	}

	public override bool OnClientConnect(ClientConnectEvent args) {
		if (_phase == Phase.Lobby && args.SteamId != 0) _joining.Add(args.Slot);
		return true;
	}

	public override void OnClientPutInServer(ClientPutInServerEvent args) {
		if (args.IsBot) _joining.Remove(args.Slot);
		else if (_phase == Phase.Lobby) _joining.Add(args.Slot);
	}

	public override void OnClientFullConnect(ClientFullConnectEvent args) {
		_joining.Remove(args.Slot);
		if (_phase == Phase.Loading && args.Controller is { IsValid: true, IsBot: false } c && _choices.ContainsKey(c.PlayerSteamId))
			_loaded.Add(c.PlayerSteamId);
	}

	private void LeaveRoom(ClientDisconnectedEvent args) {
		_joining.Remove(args.Slot);
		if (_phase == Phase.Lobby && _lobbySlots.Remove(args.Slot, out ulong id)) {
			_ready.Disconnect(id);
		}
		if (_phase == Phase.Loading && !args.IsMapChange && args.Controller is { IsValid: true } c)
			_loaded.Remove(c.PlayerSteamId);
	}

	public override HookResult OnChatMessage(ChatMessage message) {
		if (_phase != Phase.Lobby || !_lobbyStarted || message.Controller is not { IsValid: true, IsBot: false } c)
			return HookResult.Continue;
		string command = ReadyCheck.Command(message.ChatText);
		if (command == "") return HookResult.Continue;
		if (command == "roster") {
			// A private replay must never ready/unready the player or reset the countdown.
			if (HasChoice(c) && _ready.CurrentSubtitle is { } text && !_ready.StartAt.HasValue) {
				Hud.Announce("", text, c.Recipients, duration: 8f);
				Console.WriteLine($"[Chaos] Waiting HUD: slot={c.Slot} manual replay");
			}
			return HookResult.Stop;
		}
		ulong id = c.PlayerSteamId;
		if (command == "ready") {
			if (!HasChoice(c) || !Players.IsConnected(c.Slot)) {
				Hud.Announce("请先选择阵营和英雄", "选好后在聊天中输入 .r", c.Recipients, 3f);
				return HookResult.Stop;
			}
			_lobbySlots[c.Slot] = id;
			_ready.Ready(id);
		} else {
			_ready.Leave(id);
			if (command is "amber" or "sapphire") {
				int team = command == "amber" ? AmberTeam : SapphireTeam;
				if (c.TeamNum != team) c.ChangeTeam(team);
			}
		}
		Console.WriteLine($"[Chaos] Room: slot={c.Slot} action={command} allChat={message.AllChat}");
		_nextLobbyTick = 0;
		return HookResult.Stop;
	}

	public override void OnPawnHeroInitialized(CCitadelPlayerPawn pawn) {
		if (_phase != Phase.Lobby || !_lobbyStarted) return;
		// The native callback runs inside hero initialization. Re-read the final
		// controller and hero on the next tick; do not retain a native pawn.
		Timer.NextTick(() => {
			if (_phase == Phase.Lobby && _lobbyStarted) TickRoom();
		});
	}

	private void TickRoom() {
		if (_phase is Phase.Playing or Phase.ReloadingLobby or Phase.ReloadingMatch) return;
		if (!GameRules.IsValid || GameRules.GamePaused) return;
		if (_phase == Phase.PostGame) {
			if (GlobalVars.CurTime >= _returnAt && !string.IsNullOrEmpty(Server.MapName))
				ReloadMap(Server.MapName, Phase.ReloadingLobby);
			return;
		}
		if (_phase == Phase.Loading) { TickLoading(); return; }
		if (_phase == Phase.Warmup) { RestoreChoices(); return; }
		if (_phase != Phase.Lobby || !_lobbyStarted || GameRules.GameState != EGameState.GameInProgress) return;
		float now = GlobalVars.CurTime;
		var players = Humans().OrderBy(c => c.Slot).ToArray();
		bool blocked = _joining.Count != 0 || players.Any(c => !HasChoice(c));
		bool launch = _ready.Update(now, players.Select(c => c.PlayerSteamId).ToArray(), blocked);
		if (launch) {
			ReloadForMatch(players);
			return;
		}
		bool refresh = now >= _nextLobbyTick;
		if (refresh) {
			_nextLobbyTick = now + 1;
			OpenPracticeMap();
		}
		foreach (var c in players) {
			_lobbySlots[c.Slot] = c.PlayerSteamId;
			if (!HasChoice(c) || c.GetHeroPawn() is not { IsValid: true, IsAlive: true } pawn) continue;
			EnableWaitingShop(pawn);
			if (refresh) GrantPracticeResources(pawn);
		}
		// The periodic check also covers late controller assignment, disconnects
		// and readiness changes. Repeated callbacks for the same hero are harmless.
		var picks = players.Where(HasChoice).Select(c =>
			(c.PlayerSteamId, c.PlayerName, Hero: (int)c.GetHeroPawn()!.HeroID, c.Slot)).ToArray();
		var change = _ready.UpdateSubtitle(picks.Select(p => (p.PlayerSteamId, p.PlayerName, p.Hero)));
		if (change != ReadyCheck.Change.None)
			Console.WriteLine($"[Chaos] Waiting roster: {change} selected={picks.Length} t={now:F2}");
		var first = new List<int>();
		var replace = new List<int>();
		foreach (var p in picks) {
			switch (_ready.Delivery(p.PlayerSteamId, p.Hero, now)) {
				case ReadyCheck.Change.First: first.Add(p.Slot); break;
				case ReadyCheck.Change.Replace: replace.Add(p.Slot); break;
			}
		}
		void Send(List<int> slots, bool replacing) {
			if (slots.Count == 0) return;
			var to = RecipientFilter.All;
			if (slots.Count != players.Length) {
				to = RecipientFilter.Single(slots[0]);
				for (int i = 1; i < slots.Count; i++) to.Add(slots[i]);
			}
			Hud.WaitingNotice(to, _ready.CurrentSubtitle, replacing);
			Console.WriteLine($"[Chaos] Waiting HUD: slots={string.Join(",", slots)} replace={replacing} countdown={_ready.StartAt.HasValue} t={now:F2}");
		}
		Send(first, false);
		Send(replace, true);
	}

	// Leaving a real shop clears this networked bit. Reapply it on the room tick
	// and before purchases. Changelevel creates fresh pawns with normal shop rules.
	private void EnableWaitingShop(CCitadelPlayerPawn pawn) {
		if (_phase != Phase.Lobby || !_lobbyStarted || GameRules.GameState != EGameState.GameInProgress) return;
		if (pawn.GetField<bool>("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8)) return;
		pawn.SetField("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8, true);
		if (!_shopLogged) {
			_shopLogged = true;
			bool enabled = pawn.GetField<bool>("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8);
			Console.WriteLine($"[Chaos] Waiting shop: enabled={enabled} hero={pawn.HeroID}");
		}
	}

	// Keep upgrades independent of the normal gold progression. The hero table
	// in build 6916 has 35 level-ups after the starting entry. The scoreboard
	// also counts virtual levels above the last gold threshold, so use pawn.Level.
	private static void GrantPracticeResources(CCitadelPlayerPawn pawn) {
		const int maxLevel = 35;
		bool changed = pawn.Level < maxLevel;
		if (changed) pawn.Level = maxLevel;
		foreach (var slot in Kits.Slots) {
			if (pawn.AbilityComponent.GetAbilityBySlot(slot) is not { IsValid: true } a) continue;
			if ((a.UpgradeBits & Kits.FullyUpgraded) == Kits.FullyUpgraded) continue;
			a.UpgradeBits |= Kits.FullyUpgraded;
			changed = true;
		}
		int gold = pawn.GetCurrency(ECurrencyType.EGold);
		if (gold < 50000)
			pawn.ModifyCurrency(ECurrencyType.EGold, 100000 - gold, ECurrencySource.ECheats, silent: true, forceGain: true);
		if (changed) Console.WriteLine($"[Chaos] Practice: hero={pawn.HeroID}, level={pawn.Level}, gold={pawn.GetCurrency(ECurrencyType.EGold)}");
	}

	private void ReloadForMatch(CCitadelPlayerController[] players) {
		var map = Server.MapName;
		if (string.IsNullOrEmpty(map)) return;
		_choices.Clear();
		foreach (var c in players) {
			var pawn = c.GetHeroPawn();
			if (pawn is { IsValid: true } && HasChoice(c))
				_choices[c.PlayerSteamId] = new Choice(pawn.TeamNum, pawn.HeroID);
		}
		ReloadMap(map, Phase.ReloadingMatch);
	}

	private void ReloadMap(string map, Phase destination) {
		// Leave the old phase immediately so a pending .r countdown or warmup
		// cannot start the match while ChangeLevel is queued.
		_phase = destination;
		if (destination == Phase.ReloadingLobby) {
			_choices.Clear();
			_ready.Reset();
			ResetWarmup();
		}
		RestoreRoomVars();
		StopCycle();
		// This native override survives changelevel. Set it before the first readiness check.
		if (GameRules.IsValid) GameRules.SetWaitingForPlayersRoster(0, (uint)_choices.Count);
		Console.WriteLine($"[Chaos] Room: {destination} {map} with {_choices.Count} saved picks");
		Server.ChangeLevel(map);
	}

	private bool LoadingExpired() => _loadDeadline.HasValue && GlobalVars.CurTime >= _loadDeadline.Value;

	private void TickLoading() {
		_loadDeadline ??= GlobalVars.CurTime + 90;
		foreach (var c in Players.GetAll()) {
			if (!c.IsValid || c.IsBot || !Players.IsConnected(c.Slot) || !_choices.ContainsKey(c.PlayerSteamId)) continue;
			_loaded.Add(c.PlayerSteamId);
		}
		// The client needs the saved hero before the native hero reveal starts.
		if (GameRules.GameState == EGameState.WaitingForPlayersToJoin) RestoreChoices();
		if (_introDeferred && GameRules.GameState == EGameState.MatchIntro && GlobalVars.CurTime >= _introUntil) {
			_introDeferred = false;
			GameRules.ChangeGameState(EGameState.WaitForMapToLoad);
		}
		bool expired = LoadingExpired();
		int reported = expired ? _choices.Count : _loaded.Count;
		if (_lastReported != reported) {
			_lastReported = reported;
			GameRules.SetWaitingForPlayersRoster((uint)reported, (uint)_choices.Count);
			Console.WriteLine($"[Chaos] Loading: {_loaded.Count}/{_choices.Count} state={GameRules.GameState} timeout={expired}");
		}
		if (GameRules.GameState == EGameState.PreGameWait) BeginPregame();
	}

	private void RestoreChoices() {
		foreach (var c in Players.GetAll()) {
			if (!c.IsValid || c.IsBot || !Players.IsConnected(c.Slot)) continue;
			ulong id = c.PlayerSteamId;
			if (!_choices.TryGetValue(id, out var pick) || !_restored.Add(id)) continue;
			// Apply once. Subsequent picks during the warmup always belong to the player.
			if (c.TeamNum != pick.Team) c.ChangeTeam(pick.Team);
			if (c.GetHeroPawn() is not { IsValid: true } pawn || pawn.HeroID != pick.Hero)
				c.SelectHero(pick.Hero);
			Console.WriteLine($"[Chaos] Restore state={GameRules.GameState} slot={c.Slot} team={pick.Team} hero={pick.Hero}");
		}
	}

	private void EnterMatch() {
		_phase = Phase.Playing;
		_choices.Clear();
		_loaded.Clear();
		_restored.Clear();
	}

	// Keep the native victory sequence, then reload before End disconnects the clients.
	private void ScheduleLobbyReturn() {
		if (_phase != Phase.Playing) return;
		_phase = Phase.PostGame;
		_returnAt = GlobalVars.CurTime + LobbyReturnSeconds;
		Console.WriteLine($"[Chaos] PostGame: returning to lobby in {LobbyReturnSeconds}s");
	}

	private object? RoomState() => _phase switch {
		Phase.Lobby => new { phase = "practice", starting = _ready.StartAt.HasValue, joining = _joining.Count },
		Phase.ReloadingLobby or Phase.ReloadingMatch or Phase.Loading => new { phase = "loading", loaded = _loaded.Count, total = _choices.Count },
		Phase.Warmup => new { phase = "warmup", left = EventClock.Left(GameRules.GameStartTime, GlobalVars.CurTime) },
		Phase.PostGame => new { phase = "results", left = EventClock.Left(_returnAt, GlobalVars.CurTime), total = LobbyReturnSeconds },
		_ => null,
	};
}
