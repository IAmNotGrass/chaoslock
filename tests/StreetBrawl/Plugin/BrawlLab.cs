using DeadworksManaged.Api;
using DeadworksManaged.Game;
using Phase = DeadworksManaged.Game.Schema.EStreetBrawlGameState;

public sealed partial class BrawlLab : DeadworksPluginBase {
	public override string Name => "BrawlLab";
	private const ECurrencyType Rerolls = ECurrencyType.EItemDraftRerolls;
	private BrawlSettings rules = null!;
	private Chaoslock.StreetBrawlDraft draft = null!;
	private IHandle? timer;
	private const int WarmupSeconds = 10;
	private bool enterPregame, released;
	private float? startAt;
	private float nextHold;

	public override void OnLoad(bool isReload) {
		var folder = Path.Combine(AppContext.BaseDirectory, "configs", "BrawlLab");
		rules = BrawlSettings.Read(Path.Combine(folder, "lab.json"));
		Console.WriteLine($"[Brawl] native weights hands={rules.Hands} picks={rules.Picks} rolls={rules.Rerolls} unlimited={rules.UnlimitedRerolls}");
		if (isReload && GameRules.IsValid) released = GameRules.GameState == EGameState.GameInProgress;
		draft = new(rules, diagnostics: true);
		timer = Timer.Every(1.Ticks(), Tick);
	}

	public override void OnUnload() {
		timer?.Cancel();
		Chaoslock.ItemSlots.RestoreChristmas();
	}

	public override void OnStartupServer() {
		draft = new(rules, diagnostics: true);
		enterPregame = released = false;
		startAt = null;
		nextHold = 0;
		ConVar.Find("citadel_pregame_wait_duration")?.SetInt(WarmupSeconds);
		ConVar.Find("citadel_allow_team_change_when_assigned")?.SetBool(true);
		Timer.Once(12.Seconds(), () => {
			if (!GameRules.IsValid) return;
			var c = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer).m_tStreetBrawl;
			var replicated = ConVar.Find("citadel_gamemode_streetbrawl_enabled")?.GetBool();
			Console.WriteLine($"[Brawl] check phase={c.m_eStreetBrawlState} time={GlobalVars.CurTime:F1} pawns={Players.GetAllPawns().Count()} replicatedOverride={replicated}");
			Server.ExecuteCommand("status");
		});
	}

	public override void OnClientFullConnect(ClientFullConnectEvent args) {
		if (args.Controller is { IsBot: false }) Console.WriteLine($"[Brawl] fully connected slot={args.Slot}");
	}

	public override HookResult OnClientConCommand(ClientConCommandEvent args) {
		if (args.Command is not ("selecthero" or "clearhero" or "nexthero" or "prevhero") ||
		    args.Controller is not { IsBot: false } player) return HookResult.Continue;
		Console.WriteLine($"[Brawl] slot={player.Slot} team={player.TeamNum} cmd={args.Command} state={GameRules.GameState}");
		if (player.TeamNum != 1) return HookResult.Continue;
		// A spectator has no playable body to replace.
		NetMessages.Send(new CCitadelUserMsg_HudGameAnnouncement {
			TitleLocstring = "请先选择阵营", DurationOverride = 2f
		}, player.Recipients);
		return HookResult.Stop;
	}

	// Direct-connect servers skip pregame when there is no matchmaking lobby.
	// Hold the native pregame while the engine builds Street Brawl heroes.
	public override bool OnGameStateChanging(EGameState current, EGameState next) {
		if (next != EGameState.GameInProgress || released) return true;
		if (current != EGameState.PreGameWait) enterPregame = true;
		return false;
	}

	public override void OnGameStateChanged(EGameState state) {
		if (!GameRules.IsValid) return;
		if (state is EGameState.WaitingForPlayersToJoin or EGameState.PreGameWait)
			Chaoslock.ItemSlots.ConfigureChristmas(rules.ChristmasMode ?? rules.BrokerWeights.Count != 0);
		var match = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer);
		// Mode must be known when each hero spawns, before native skill and currency initialization.
		// Do not enable the replicated Street Brawl cvar during sign-on.
		if (!rules.Standard && state == EGameState.WaitingForPlayersToJoin)
			match.m_eGameMode = Schema.ECitadelGameMode.k_ECitadelGameMode_StreetBrawl;
		var mode = match.m_eGameMode;
		Console.WriteLine($"[Brawl] state={state} mode={mode} t={GlobalVars.CurTime:F2}");
	}

	private static void SetStart(float start) {
		GameRules.SetGameStartTime(start);
		GameRules.SetGameStateEndTime(start);
	}

	private void TickWarmup() {
		float now = GlobalVars.CurTime;
		bool joined = false, ready = true;
		foreach (var player in Players.GetAll()) {
			if (!player.IsValid || player.TeamNum is not (2 or 3)) continue;
			joined = true;
			if (player.GetHeroPawn() is not { IsValid: true } pawn || pawn.TeamNum != player.TeamNum ||
			    (int)pawn.HeroID <= 0 || !pawn.IsAlive) {
				ready = false;
				break;
			}
		}
		// A hero swap briefly removes the old pawn. Keep the original countdown,
		// but never start a draft while its replacement is still loading.
		if (joined && !ready && startAt.HasValue) {
			if (now >= startAt.Value && now >= nextHold) {
				SetStart(now + 1);
				nextHold = now + 0.5f;
			}
			return;
		}
		if (!joined || !ready) {
			if (startAt != null || now >= nextHold) {
				SetStart(now + WarmupSeconds);
				nextHold = now + 1;
			}
			startAt = null;
			return;
		}
		if (startAt == null) {
			startAt = now + WarmupSeconds;
#if BOT_TEST
			if (Sampling) startAt = now + 1;
#endif
			SetStart(startAt.Value);
			Console.WriteLine($"[Brawl] warmup starts at {now:F2}, ends at {startAt:F2}");
			NetMessages.Send(new CCitadelUserMsg_HudGameAnnouncement {
				TitleLocstring = "热身", DescriptionLocstring = "10 秒后开始选物，可更换英雄", DurationOverride = 2.5f
			}, RecipientFilter.All);
		}
		if (now < startAt.Value) return;

		released = true;
		SetStart(now);
		GameRules.ChangeGameState(EGameState.GameInProgress);
	}

	public override void OnClientDisconnect(ClientDisconnectedEvent args) {
		draft.Forget(args.Slot);
	}

	private void Tick() {
		if (!GameRules.IsValid || GameRules.GamePaused) return;
		if (enterPregame && !released) {
			enterPregame = false;
			if (GameRules.GameState != EGameState.PreGameWait) GameRules.ChangeGameState(EGameState.PreGameWait);
		}
		if (GameRules.GameState == EGameState.PreGameWait && !released) {
			ExerciseBots(Phase.ESBGS_Init);
			TickWarmup();
			return;
		}
		if (GameRules.GameState != EGameState.GameInProgress) return;
#if BOT_TEST
		if (Sampling) {
			SampleRound();
			return;
		}
#endif
		if (!rules.Standard) draft.Tick();
		ExerciseBots(SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer).m_tStreetBrawl.m_eStreetBrawlState);
	}
	partial void ExerciseBots(Phase phase);
}
