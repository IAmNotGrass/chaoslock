#if BOT_TEST
using DeadworksManaged.Api;
using DeadworksManaged.Game;
using Phase = DeadworksManaged.Game.Schema.EStreetBrawlGameState;

// Never label a customized offer as native. Neither sampling mode rerolls.
public sealed partial class BrawlLab {
	private readonly bool sampleNative = Environment.GetEnvironmentVariable("BRAWL_SAMPLE_NATIVE") == "1";
	private readonly bool sampleCustom = Environment.GetEnvironmentVariable("BRAWL_SAMPLE_CUSTOM") == "1";
	private bool Sampling => sampleNative || sampleCustom;
	private readonly HashSet<(int Round, int Slot, int Hand)> sampled = [];
	private Phase? sampledPhase;
	private int requested, lastRequest;

	private void SampleRound() {
		if (sampleCustom) draft.Tick();
		if (done) return;
		var control = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer).m_tStreetBrawl;
		int round = control.m_iRound;
		var phase = control.m_eStreetBrawlState;
		if (++ticks > 9000) { done = true; Server.ExecuteCommand("quit"); return; }
		if (sampledPhase != phase) {
			sampledPhase = phase;
			Console.WriteLine($"[SamplePhase] {round} {phase} {sampled.Count} {ticks}");
			if (phase is Phase.ESBGS_PreBuy or Phase.ESBGS_PreScoring or Phase.ESBGS_Scoring)
				control.m_flNextStateTime = GameTime.FromNow(0.2f);
			if (phase == Phase.ESBGS_Combat) {
				if (round >= 4) {
					Console.WriteLine($"[{(sampleCustom ? "CustomEnd" : "SampleEnd")}] {sampled.Count}");
					done = true;
					Server.ExecuteCommand("quit");
					return;
				}
				if (round == 2) {
					int amber = control.m_iTeamAmberScore;
					control.m_iTeamAmberScore = control.m_iTeamSapphireScore;
					control.m_iTeamSapphireScore = amber;
				}
				Server.ExecuteCommand("citadel_street_brawl_advance_state");
				return;
			}
		}
		if (phase != Phase.ESBGS_Buy) return;
		bool pending = false;
		foreach (var p in Players.GetAllPawns()) {
			if (!p.IsValid || p.Controller is not { IsBot: true } pc) continue;
			var state = p.AsSchema<Schema.CCitadelPlayerPawn>().m_ItemDraftRoundState;
			if (state.m_vecOptions.Count != 3 || state.m_nDraftsRemaining <= 0 || state.m_nID == uint.MaxValue) continue;
			pending = true;
			int hand = state.m_nRoundsTotal - state.m_nRoundsRemaining;
			if (sampled.Contains((round, pc.Slot, hand))) continue;
			var cards = new List<string>(3);
			for (int i = 0; i < 3; i++) {
				var c = state.m_vecOptions[i];
				if (c.m_bHasBeenDrafted || c.m_Item.m_unItemID == 0 ||
					!Chaoslock.ItemSlots.OrdinaryOption(c.m_eType, (int)c.m_Item.m_nUpgradeBits)) break;
				int extra = (c.m_BonusItem1.m_unItemID == 0 ? 0 : 1) + (c.m_BonusItem2.m_unItemID == 0 ? 0 : 1);
				bool enhanced = ((int)c.m_Item.m_nUpgradeBits & (int)UpgradeFlags.Enhanced) != 0;
				cards.Add($"{c.m_Item.m_unItemID}:{(c.m_bRare ? 1 : 0)}:{(enhanced ? 1 : 0)}:{extra}");
			}
			if (cards.Count != 3) continue;
			sampled.Add((round, pc.Slot, hand));
			if (hand == 0) Console.WriteLine($"[SampleTeam] {round} {pc.Slot} {pc.TeamNum}");
			Console.WriteLine($"[{(sampleCustom ? "CustomOffer" : "Offer")}] {round} {pc.Slot} {hand} {p.HeroID} {string.Join(" ", cards)}");
		}
		// A command is queued until the engine handles it. Don't queue two picks for the same hand.
		if (pending && sampled.Count % 8 == 0 && (sampled.Count != requested || ticks - lastRequest > 96)) {
			requested = sampled.Count;
			lastRequest = ticks;
			Server.ExecuteCommand("citadel_bot_purchase_random_draft_option");
		}
	}
}
#endif
