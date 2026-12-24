using System.Text.Json;
using Chaoslock.Events;
using DeadworksManaged.Api;
using DeadworksManaged.Game;

namespace Chaoslock;

/// <summary>
/// What the Chaoslock app's 对局 page shows, and the player actions it offers. Once a second the
/// state goes to the app as JSON (directly to stdout when the app runs the server, in console chunks otherwise).
/// It contains the mode, the running events with their time left, the players with their stats and
/// where they are, and the troopers, neutral camps and buildings for the map. In between, three quick
/// states carry only the players and troopers, so the map moves smoothly.
/// </summary>
public partial class Chaoslock {
	private const int AmberTeam = 2, SapphireTeam = 3;

	/// <summary>Buildings and bosses on the map, by the game's class name.</summary>
	private static readonly (string Class, string Kind)[] MapObjectives = [
		("npc_trooper_boss", "guardian"),
		("npc_barrack_boss", "base"),
		("npc_boss_tier2", "walker"),
		("npc_base_defense_sentry", "sentry"),
		("npc_boss_tier3", "patron"),
		("npc_super_neutral", "midboss"),
	];

	/// <summary>The minimap's corners in world units (the map's citadel_minimap_boundary entities); found once per map.</summary>
	private float[]? _mapBounds;

	private float[]? MapBounds() {
		if (_mapBounds != null) return _mapBounds;
		var corners = _mapEntities["citadel_minimap_boundary"].Where(e => e.IsValid).Select(e => e.Position).ToList();
		_mapBounds = corners.Count == 2
			? [Math.Min(corners[0].X, corners[1].X), Math.Min(corners[0].Y, corners[1].Y), Math.Max(corners[0].X, corners[1].X), Math.Max(corners[0].Y, corners[1].Y)]
			: null;
		return _mapBounds;
	}

	private static IEnumerable<CBaseEntity> AliveByClass(string name) => Entities.ByDesignerName(name).Where(e => e.IsValid && e.IsAlive);

	private static int? PatronPhase(CBaseEntity e) =>
		e.AsSchema<Schema.CNPC_Boss_Tier3>().m_ePhase switch {
			Schema.ETier3Phase_t.ETier3Phase_Phase1 => 1,
			Schema.ETier3Phase_t.ETier3Phase_Phase2 => 2,
			Schema.ETier3Phase_t.ETier3Phase_Transforming => 0,
			_ => null,
		};

	/// <summary>The game counts the Patron as dead from the end of its first phase on: while it
	/// transforms (health 0) and through its whole second phase. It stands until that phase ends.</summary>
	private static bool PatronStanding(CBaseEntity e) => PatronPhase(e) switch {
		0 => true,
		2 => e.Health > 0,
		_ => false,
	};

	private static float HealthShare(CBaseEntity e) => e.MaxHealth > 0 ? Math.Clamp(e.Health / (float)e.MaxHealth, 0f, 1f) : 1f;

	// Vaults created outside a natural camp have no camp minimap marker. Keep their serialised
	// entity handles until they are broken or the map resets.
	private readonly HashSet<CAI_BaseNPC> _mapVaults = new();

	private IEnumerable<int[]> ZipNodes(IEnumerable<CBaseEntity> entities) {
		foreach (var e in entities) {
			var node = e.AsSchema<Schema.CCitadelZipLineNode>();
			if (!_zipLayout.TryGetValue(e, out var layout)) {
				var pos = e.Position;
				var connections = node.m_vecConnections;
				var links = new List<int>(connections.Count);
				for (int i = 0; i < connections.Count; i++) {
					if (CBaseEntity.FromHandle(connections.RawHandle(i)) is { IsValid: true, DesignerName: "zip_line_node" } target)
						links.Add(target.EntityIndex);
				}
				_zipLayout[e] = layout = new([e.EntityIndex, (int)pos.X, (int)pos.Y], node.m_iPrimaryLane, links.ToArray());
			}
			yield return [.. layout.Head, e.TeamNum, node.m_eCaptureState, node.m_bCapturable ? 1 : 0, layout.Lane, .. layout.Links];
		}
	}

	// Where a node is and what it links to never changes on a map, so that is read once; each state
	// reads only who holds it. Reading the links of all 334 nodes was half of a full state's cost.
	// Keep only copied layout data. Read the live schema from a valid handle on the game thread.
	private readonly Dictionary<CBaseEntity, ZipLayout> _zipLayout = new();
	private sealed record ZipLayout(int[] Head, int Lane, int[] Links);

	private static IEnumerable<object> CampAndShopMarkers(IEnumerable<CBaseEntity> teams) {
		foreach (var e in teams) {
			if (e.TeamNum is not (AmberTeam or SapphireTeam)) continue;
			var team = e.AsSchema<Schema.CCitadelTeam>();
			foreach (var entry in team.m_vecFOWEntities) {
				if (!entry.m_bVisibleOnMap) continue;
				var kind = entry.m_eClass switch {
					Schema.Class_T.CLASS_WEAK_NEUTRAL_CAMP => "small",
					Schema.Class_T.CLASS_MEDIUM_NEUTRAL_CAMP => "medium",
					Schema.Class_T.CLASS_STRONG_NEUTRAL_CAMP => "large",
					Schema.Class_T.CLASS_VAULT_NEUTRAL_CAMP => "vault",
					Schema.Class_T.CLASS_ITEM_SHOP or Schema.Class_T.CLASS_ABILITY_SHOP => "shop",
					_ => null,
				};
				if (kind == null || CBaseEntity.FromIndex(entry.m_nEntIndex) is not { IsValid: true } marker) continue;
				var pos = marker.Position;
				yield return new { kind, team = e.TeamNum, x = (int)pos.X, y = (int)pos.Y };
			}
		}
	}

	// Standalone Deadworks instances keep their original stream. Chaoslock hosts opt in
	// at process launch and subscribe only while a visible overview needs the map.
	private bool _mapEnabled = Environment.GetEnvironmentVariable("CHAOSLOCK_MAP_ON_DEMAND") != "1";

	[Command("chaos_map", ConsoleOnly = true, Description = "Enable live map telemetry: chaos_map 0|1", Permission = "chaos.admin")]
	public void CmdMap(Caller caller, params string[] args) {
		if (args.Length != 1 || args[0] is not ("0" or "1")) return;
		bool enabled = args[0] == "1";
		if (_mapEnabled == enabled) return;
		_mapEnabled = enabled;
		ClearMapCache();
	}

	private int _stateBeat;
	// Start with a snapshot (including entities that predate a hot reload), then
	// follow spawns and prune expired handles instead of rebuilding a world lookup each second.
	private readonly Dictionary<string, HashSet<CBaseEntity>> _mapEntities = MapObjectives
		.Select(o => o.Class).Concat(["npc_trooper", "zip_line_node", "citadel_team_manager", "citadel_minimap_boundary"])
		.ToDictionary(name => name, _ => new HashSet<CBaseEntity>());
	// Only an actual subscription starts a cold snapshot. Sample on successive game
	// ticks, then send one complete state before any position-only updates.
	private sealed class FirstMap {
		public bool Indexed;
		public List<int[]>? Nodes;
		public List<object>? Players;
	}
	private FirstMap? _openingMap;
	private bool _mapScanned;

	// These exact designer names establish the types before AsSchema is used. Resolving
	// arbitrary schema types here initializes the whole registry on the first map tick.
	private void TrackMapEntity(CBaseEntity entity, string name) {
		if (_mapEntities.TryGetValue(name, out var entities)) entities.Add(entity);
	}

	private void ResetMapEntities() {
		_playerTickets.Clear();
		ClearMapCache();
		_mapVaults.Clear();
	}

	// A subscription change must not forget live event vaults.
	private void ClearMapCache() {
		foreach (var entities in _mapEntities.Values) entities.Clear();
		_zipLayout.Clear();
		_mapScanned = false;
		_stateBeat = 0;
		_mapBounds = null;
		_openingMap = _mapEnabled && !InHideout ? new FirstMap() : null;
		_zipSent = null;
	}

	private List<int[]>? _zipSent;
	private long _zipSentAt;

	// Opaque lifetime of a slot occupancy. Reusing a slot or loading a map invalidates old actions.
	private readonly Dictionary<int, int> _playerTickets = new();
	private int PlayerTicket(int slot) => _playerTickets.TryGetValue(slot, out int ticket)
		? ticket : _playerTickets[slot] = Random.Shared.Next(1, int.MaxValue);

	private void CheckTicket(int slot, int ticket) {
		if (ticket != 0 && _playerTickets.GetValueOrDefault(slot) != ticket)
			throw new CommandException("[Chaos] Player changed, refresh the match panel.");
	}

	private List<object> PlayerRows(bool humansOnly = false) =>
		// SourceTV (demo recording) is a bot without a team or hero; it isn't playing.
		Players.GetAll().Where(c => c.IsValid && !(humansOnly && c.IsBot) && !(c.IsBot && c.TeamNum < AmberTeam && c.GetHeroPawn() == null)).Select(c => {
			var pawn = c.GetHeroPawn();
			var data = c.PlayerDataGlobal;
			bool alive = pawn is { IsValid: true, IsAlive: true };
			return new {
				slot = c.Slot, ticket = PlayerTicket(c.Slot),
				// Private correlation key, removed by the host before sending the roster to the UI.
				peer = _directStates && !c.IsBot && c.PlayerSteamId != 0 ? c.PlayerSteamId.ToString() : null,
				name = c.PlayerName,
				team = (pawn?.TeamNum ?? c.TeamNum) switch { AmberTeam => "amber", SapphireTeam => "sapphire", _ => "none" },
				hero = pawn == null ? null : HeroName(pawn),
				heroId = pawn == null ? null : HeroId(pawn),
				bot = c.IsBot,
				participant = _phase == Phase.Lobby && !c.IsBot && c.TeamNum != 1 && Players.IsConnected(c.Slot),
				ready = _phase == Phase.Lobby && !c.IsBot && _ready.IsReady(c.PlayerSteamId) && HasChoice(c),
				alive,
				respawn = pawn != null && !alive ? (int?)Math.Max(0, (int)Math.Ceiling(pawn.RespawnTime - GlobalVars.CurTime)) : null,
				hp = alive ? (float?)MathF.Round(HealthShare(pawn!), 2) : 0f,
				x = alive ? (int?)pawn!.Position.X : null,
				y = alive ? (int?)pawn!.Position.Y : null,
				// Where they look: degrees, 0 = east (+x), 90 = north (+y).
				yaw = alive ? (int?)pawn!.EyeAngles.Y : null,
				level = data.Level,
				souls = data.GoldNetWorth,
				kills = data.PlayerKills,
				deaths = data.Deaths,
				assists = data.PlayerAssists,
			};
		}).ToList<object>();

	/// <summary>[team, x, y, entity]: compact, it goes out four times a second. The entity index lets
	/// the map keep each trooper's marker and glide it.</summary>
	private List<int[]> TrooperRows() =>
		_mapEntities["npc_trooper"].Where(e => e.IsValid && e.IsAlive).Select(e => new[] { e.TeamNum, (int)e.Position.X, (int)e.Position.Y, e.EntityIndex }).ToList();

	// The Chaoslock app opts in (on Windows and under Wine): it reads the server's stdout itself.
	// A server started any other way keeps the chunked Deadworks console feed.
	private bool _directStates = Environment.GetEnvironmentVariable("CHAOSLOCK_STATE_STDOUT") == "1" && Console.IsOutputRedirected;
	private Task? _stateWrite;
	private bool _stateFailed;

	/// <summary>Four times a second: a full state, then three quick ones with only what moves (when the
	/// app takes them, <see cref="ChaosConfig.QuickStates"/>; otherwise only the full one).</summary>
	private void EmitState() {
		if (_openingMap == null) SendState();
	}

	private void SendState() {
		try {
			// If the app stalls, skip sampling until it catches up. Never queue stale
			// positions or block a game tick waiting for a full output pipe.
			if (_stateWrite is { IsCompleted: false }) return;
			if (_stateWrite?.Exception is { } failure) {
				_directStates = false;
				_stateWrite = null;
				_stateBeat = 0;
				_zipSent = null;
				Console.WriteLine($"[Chaos] State pipe failed, using console: {failure.GetBaseException().Message}");
			}
			if (!_mapEnabled) {
				// Only the network tab needs this data. No map, pawn or NPC reads.
				if (_stateBeat++ % 4 == 0 && _directStates) {
					var players = Players.GetAll().Where(c => c.IsValid && !c.IsBot && c.PlayerSteamId != 0)
						.Select(c => new { slot = c.Slot, peer = c.PlayerSteamId.ToString(), name = c.PlayerName }).ToArray();
					WriteStateLines(new { networkOnly = true, map = Server.MapName, serverCpu = CpuLoad(), players });
				}
				return;
			}
			if (InHideout) {
				// Hideout has practice dummies and no tactical minimap. Only send the roster.
				_openingMap = null;
				if (_stateBeat++ % 4 == 0 && GameRules.IsValid)
					WriteStateLines(new { map = LobbyMap, room = RoomState(), paused = GameRules.GamePaused,
						serverCpu = _directStates ? CpuLoad() : null, players = PlayerRows(humansOnly: true) });
				return;
			}
			if (!_mapScanned) {
				if (!GameRules.IsValid) return;
				var first = _openingMap ??= new FirstMap();
				if (!first.Indexed) {
					foreach (var e in Entities.All)
						if (e.IsValid) TrackMapEntity(e, e.DesignerName);
					MapBounds();
					first.Indexed = true;
					return;
				}
				if (first.Nodes == null) {
					first.Nodes = ZipNodes(_mapEntities["zip_line_node"].Where(e => e.IsValid)).ToList();
					return;
				}
				if (first.Players == null) {
					first.Players = PlayerRows();
					return;
				}
				WriteState(first);
				_mapScanned = true;
				_openingMap = null;
				_stateBeat = 1;
				return;
			}
			if (_stateBeat++ % 4 == 0) WriteState(null);
			else if (Config.QuickStates) WriteStateLines(new { quick = true, players = PlayerRows(), troopers = TrooperRows() });
		} catch (Exception ex) {
			// Retry failed initialization on the regular timer, not every game tick.
			_openingMap = null;
			// Once: a broken state line every second would bury the log.
			if (!_stateFailed) Console.WriteLine($"[Chaos] State line failed: {ex}");
			_stateFailed = true;
		}
	}

	private long _cpuAt;
	private double _cpuTime;
	private double? _cpuLoad;

	private double? CpuLoad() {
		long now = Environment.TickCount64;
		if (_cpuAt != 0 && now - _cpuAt < 3000) return _cpuLoad;
		try {
			using var process = System.Diagnostics.Process.GetCurrentProcess();
			double total = process.TotalProcessorTime.TotalMilliseconds;
			if (_cpuAt != 0) _cpuLoad = Math.Round(Math.Clamp((total - _cpuTime) * 100 / (now - _cpuAt) / Environment.ProcessorCount, 0, 100), 1);
			_cpuTime = total;
			_cpuAt = now;
		} catch (Exception) {
			// Optional telemetry must never interrupt the match state feed.
			_cpuAt = now;
			_cpuLoad = null;
		}
		return _cpuLoad;
	}

	private static bool SameNodes(List<int[]>? last, List<int[]> nodes) {
		if (last == null || last.Count != nodes.Count) return false;
		for (int i = 0; i < nodes.Count; i++)
			if (!last[i].AsSpan().SequenceEqual(nodes[i])) return false;
		return true;
	}

	private void WriteState(FirstMap? first) {
		float now = Clock;
		var main = Main;
		foreach (var entities in _mapEntities.Values) entities.RemoveWhere(e => !e.IsValid);
		_mapVaults.RemoveWhere(v => !v.IsValid || !v.IsAlive);
		var nodes = first?.Nodes ?? ZipNodes(_mapEntities["zip_line_node"]).ToList();
		// Zipline nodes go out when they change (a capture) and every 10 s, for an app started mid-match;
		// every time to an app that doesn't keep them (one without quick states).
		bool sendZip = !Config.QuickStates || !SameNodes(_zipSent, nodes) || Environment.TickCount64 - _zipSentAt > 10_000;
		object Timed(Active a) {
			var end = a.Bonus ? a.EndsAt : _cycleClock.Deadline;
			return new { id = a.Event.Id, left = end == float.MaxValue ? 0 : EventClock.Left(end, now), total = a.Bonus ? a.Duration : _cycleClock.Duration };
		}
		var state = new {
			mode = Config.ModeName,
			serverCpu = _directStates ? CpuLoad() : null,
			room = RoomState(),
			running = _running,
			paused = GameRules.GamePaused,
			nextTotal = _cycleClock.Duration,
			map = Server.MapName,
			bounds = MapBounds(),
			next = _running && _timed && main == null && _cycleClock.Deadline != float.MaxValue ? (int?)EventClock.Left(_cycleClock.Deadline, now) : null,
			main = main == null ? null : Timed(main),
			bonus = _active.Where(a => a.Bonus).Select(Timed).ToList(),
			rules = _active.Where(a => a.Rule).Select(a => a.Event.Id).ToList(),
			players = first?.Players ?? PlayerRows(),
			troopers = TrooperRows(),
			// Null while unchanged: the app keeps the last ones. About two thirds of a full state.
			zipNodes = sendZip ? nodes : null,
			mapMarkers = CampAndShopMarkers(_mapEntities["citadel_team_manager"]).ToList(),
			eventVaults = _mapVaults.Select(v => new[] { (int)v.Position.X, (int)v.Position.Y }).ToList(),
			objectives = MapObjectives.SelectMany(o => _mapEntities[o.Class].Where(e => e.IsAlive || o.Kind == "patron" && PatronStanding(e)).Select(e => new {
				kind = o.Kind,
				// Building target names also identify their lane.
				name = e.Name,
				team = e.TeamNum switch { AmberTeam => "amber", SapphireTeam => "sapphire", _ => "none" },
				x = (int)e.Position.X,
				y = (int)e.Position.Y,
				// The Patron's health is per phase: 1, 2, or 0 while it transforms between them.
				hp = MathF.Round(HealthShare(e), 2),
				phase = o.Kind == "patron" ? PatronPhase(e) : (int?)null,
			})).ToList(),
		};
		WriteStateLines(state);
		if (sendZip) {
			_zipSent = nodes;
			_zipSentAt = Environment.TickCount64;
		}
	}

	/// <summary>Characters of JSON per line: the engine's console cuts a line at about 2 KB (in
	/// bytes, and a Chinese name takes three), and a cut line is lost.</summary>
	private const int StateChunk = 600;
	private int _stateSeq;

	/// <summary>Write a single state to the app's pipe, or split it to fit the engine console.</summary>
	private void WriteStateLines(object snapshot) {
		if (_directStates) {
			// Materialize every sequence on the game thread. The worker sees only copied values.
			_stateWrite = Task.Run(() => {
				var json = JsonSerializer.Serialize(snapshot);
				using var output = Console.OpenStandardOutput();
				output.Write(System.Text.Encoding.UTF8.GetBytes($"[Chaos/state] {json}\n"));
			});
			return;
		}
		string json = JsonSerializer.Serialize(snapshot);
		int seq = _stateSeq = (_stateSeq + 1) % 10000;
		int n = Math.Max(1, (json.Length + StateChunk - 1) / StateChunk);
		for (int i = 0; i < n; i++)
			Console.WriteLine($"[Chaos/state {seq} {i + 1}/{n}] {json.Substring(i * StateChunk, Math.Min(StateChunk, json.Length - i * StateChunk))}");
	}

	/// <summary>For testing what the map shows when buildings fall: damage every living NPC of a class (optionally one team's).</summary>
	[Command("chaos_damage", ConsoleOnly = true, Description = "Damage NPCs for testing: chaos_damage <class> <amount> [team]", Permission = "chaos.admin")]
	public void CmdDamage(Caller caller, string name, float amount, int team = 0) {
		int hit = 0;
		foreach (var e in AliveByClass(name).Where(e => team == 0 || e.TeamNum == team).ToList()) {
			e.Hurt(amount, e);
			hit++;
		}
		caller.Reply($"[Chaos] damaged {hit} {name} by {amount}");
	}

	/// <summary>What kinds of NPCs exist right now, for checking the map's class names.</summary>
	[Command("chaos_npcs", ConsoleOnly = true, Description = "Count the NPCs on the map by class: chaos_npcs [class to list positions of]")]
	public void CmdNpcs(Caller caller, params string[] args) {
		if (args.Length > 0) {
			foreach (var e in Entities.ByDesignerName(args[0]).Where(e => e.IsValid).Take(40))
				caller.Reply($"{args[0]} team={e.TeamNum} alive={e.IsAlive} at {(int)e.Position.X},{(int)e.Position.Y},{(int)e.Position.Z}");
			return;
		}
		caller.Reply($"[Chaos] npcs on {Server.MapName}:");
		foreach (var g in Entities.All.Where(e => e.IsValid && e.DesignerName.StartsWith("npc_", StringComparison.Ordinal)).GroupBy(e => e.DesignerName).OrderBy(g => g.Key))
			caller.Reply($"{g.Key}: {g.Count()} ({g.Count(e => e.IsAlive)} alive, teams {string.Join("/", g.Select(e => e.TeamNum).Distinct().Order())})");
	}

	private static string? HeroId(CCitadelPlayerPawn pawn) {
		try {
			return pawn.HeroID.ToHeroName();
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	private static string? HeroName(CCitadelPlayerPawn pawn) {
		try {
			var name = pawn.HeroID.ToHeroName();
			return HeroKits.All.TryGetValue(name, out var kit) ? kit.Name : name;
		} catch (KeyNotFoundException) {
			return null;
		}
	}

	[Command("chaos_items", ConsoleOnly = true, Description = "List your items with slot and upgrade bits")]
	public void CmdItems(Caller caller) {
		var pawn = caller.Player?.GetHeroPawn() ?? throw new CommandException("Run this from your game console (F7) while you have a hero.");
		foreach (var a in pawn.AbilityComponent.Abilities.Where(a => a.IsValid))
			caller.Reply($"{a.AbilityName} slot={a.AbilitySlot} bits=0x{a.UpgradeBits:X} item={a.IsItem}");
	}

	[Command("chaos_kick", ConsoleOnly = true, Description = "Kick a player: chaos_kick <slot>", Permission = "chaos.admin")]
	public void CmdKick(Caller caller, int slot, int ticket = 0) {
		CheckTicket(slot, ticket);
		var c = Players.FromSlot(slot) ?? throw new CommandException($"[Chaos] No player in slot {slot}.");
		Server.Kick(slot);
		Console.WriteLine($"[Chaos] Kicked {c.PlayerName}");
	}

	[Command("chaos_team", ConsoleOnly = true, Description = "Move a player to the other team: chaos_team <slot>", Permission = "chaos.admin")]
	public void CmdTeam(Caller caller, int slot, int ticket = 0) {
		CheckTicket(slot, ticket);
		var c = Players.FromSlot(slot) ?? throw new CommandException($"[Chaos] No player in slot {slot}.");
		int team = (c.GetHeroPawn()?.TeamNum ?? c.TeamNum) == AmberTeam ? SapphireTeam : AmberTeam;
		c.ChangeTeam(team);
		Console.WriteLine($"[Chaos] Moved {c.PlayerName} to team {team}");
	}
}
