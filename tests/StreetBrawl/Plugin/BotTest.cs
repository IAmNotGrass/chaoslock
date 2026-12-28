#if BOT_TEST
using System.Numerics;
using DeadworksManaged.Api;
using DeadworksManaged.Game;
using Phase = DeadworksManaged.Game.Schema.EStreetBrawlGameState;
public sealed partial class BrawlLab {
	private int ticks, standardTicks;
	private bool done;
	private readonly int testRounds = int.TryParse(Environment.GetEnvironmentVariable("BRAWL_TEST_ROUNDS"), out int n)
		? Math.Clamp(n, 1, 5) : 1;
	private int lastAdvanced = -1;
	private string? lastDraft;
	private readonly Dictionary<int, int> counterSlots = [];

	// Test actual Midtown trigger volumes. A nonzero stock tier alone doesn't
	// tell us whether a player receives an offer at either counter.
	private void CheckCounters() {
		// Sample just after trigger touch. AI can dash out in a fraction of a second.
		if (standardTicks is not (150 or 153)) return;
		foreach (var side in new[] { 1, -1 }) {
			var target = new Vector3(1056 * side, -3108 * side, 464);
			if (standardTicks == 150) {
				var trigger = Entities.ByDesignerName("citadel_trigger_corrupted_item_shop")
					.FirstOrDefault(e => e.IsValid && Vector3.DistanceSquared(e.Position, target) < 64);
				// Keep the five-active-item capacity probe separate from the shop test.
				var bot = Players.GetAllPawns().LastOrDefault(p => p.IsValid && p.IsAlive &&
					p.Controller?.IsBot == true && p.TeamNum == (side == 1 ? 2 : 3));
				if (trigger == null || bot == null) continue;
				counterSlots[side] = bot.Controller!.Slot;
				bot.ModifyCurrency(ECurrencyType.EGold, 100000, ECurrencySource.ECheats, silent: true, forceGain: true);
				bot.Teleport(position: trigger.Position - Vector3.UnitZ * 65, velocity: Vector3.Zero);
				continue;
			}
			var player = Players.GetAllPawns().FirstOrDefault(p => p.IsValid && p.IsAlive &&
				p.Controller?.IsBot == true && p.Controller.Slot == counterSlots.GetValueOrDefault(side, -1));
			if (player == null) {
				Console.WriteLine($"[Counter] FAIL side={side} missing trigger or bot");
				continue;
			}
			var draft = player.AsSchema<Schema.CCitadelPlayerPawn>().m_ItemDraftRoundState;
			int cards = draft.m_vecOptions.Count(c => c.m_eType == Schema.EItemDraftOptionType.Christmas);
			bool inside = player.ModifierProp?.HasModifierState(EModifierState.InCorruptedItemShop) == true;
			bool enabled = rules.ChristmasMode ?? rules.BrokerWeights.Count != 0;
			bool nearby = Vector3.DistanceSquared(player.Position, target) < 120 * 120;
			bool pass = nearby && (enabled ? inside && cards == 3 && draft.m_nDraftsRemaining > 0 : !inside && cards == 0);
			Console.WriteLine($"[Counter] {(pass ? "PASS" : "FAIL")} side={side} pos={player.Position} inside={inside} cards={cards} picks={draft.m_nDraftsRemaining}");
		}
	}
	partial void ExerciseBots(Phase phase) {
		if (done) return;
		if (Sampling) {
			if (++ticks == 40)
				for (int i = 0; i < 8; i++) Bots.Add(null, 2 + i % 2, System.Numerics.Vector3.Zero);
			return;
		}
		ticks++;
		if (ticks == 120) {
			for (int i = 0; i < 6; i++) {
				int team = 2 + i % 2;
				var home = Entities.ByDesignerName("npc_boss_tier3").FirstOrDefault(e => e.IsValid && e.TeamNum == team);
				Bots.Add(null, team, home?.Position ?? System.Numerics.Vector3.Zero);
			}
		}
		if (ticks == 400) {
			var bots = Players.GetAllPawns().Where(p => p.IsValid && p.Controller?.IsBot == true).ToArray();
			if (bots.FirstOrDefault() is { } first) {
				var hero = new[] { Heroes.Chrono, Heroes.Shiv, Heroes.Yamato, Heroes.Ghost, Heroes.Tengu, Heroes.Krill, Heroes.Bebop }
					.First(h => bots.All(p => p.HeroID != h));
				var pc = first.Controller!;
				Console.WriteLine($"[Swap] slot={pc.Slot} {first.HeroID} -> {hero}");
				pc.SelectHero(hero);
			}
		}
		if (ticks == 520)
			foreach (var p in Players.GetAllPawns().Where(p => p.IsValid && p.Controller?.IsBot == true))
				Console.WriteLine($"[Swap] slot={p.Controller?.Slot} hero={p.HeroID} alive={p.IsAlive}");
		if (rules.Standard) {
			if (GameRules.GameState != EGameState.GameInProgress) return;
			var probe = Players.GetAllPawns().FirstOrDefault(p => p.IsValid && p.Controller?.IsBot == true);
			if (probe == null) return;
			if (standardTicks++ == 0) {
				foreach (var item in new[] { "upgrade_metal_skin", "upgrade_return_fire", "upgrade_fleetfoot_boots", "upgrade_warp_stone", "upgrade_unstoppable" })
					probe.AddItem(item);
			}
			CheckCounters();
			if (standardTicks == 100 || standardTicks == 250) {
				var game = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer);
				var items = probe.AbilityComponent.Abilities.Where(a => a.IsValid && a.IsItem).Select(a => $"{a.AbilityName}/{(int)a.AbilitySlot}");
				Console.WriteLine($"[Standard] disabled={game.m_bChristmasBrokerDisabledByLobby} capacity={Chaoslock.ItemSlots.ActiveCapacity()} stock={game.m_nChristmasBrokerStockTier} items={string.Join(",", items)}");
				if (standardTicks == 100) GameRules.SetGameStartTime(GlobalVars.CurTime - 450);
				else { done = true; Server.ExecuteCommand("quit"); }
			}
			return;
		}
		if (rules.UnlimitedRerolls && ticks is 200 or 220 or 240 or 260) {
			foreach (var p in Players.GetAllPawns().Where(p => p.Controller?.IsBot == true)) {
				if (p.Controller?.Slot == 0) Console.WriteLine($"[Debit] before={p.GetCurrency(Rerolls)}");
				p.ModifyCurrency(Rerolls, -1, ECurrencySource.EItemDraftRerollUsed, spendOnly: true);
				if (p.Controller?.Slot == 0) Console.WriteLine($"[Debit] after={p.GetCurrency(Rerolls)}");
			}
		}
		if (phase == Phase.ESBGS_Buy && Players.GetAllPawns().FirstOrDefault(p => p.Controller?.Slot == 0) is { } player) {
			var game = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer);
			var s = player.AsSchema<Schema.CCitadelPlayerPawn>().m_ItemDraftRoundState;
			var kinds = string.Join(",", Enumerable.Range(0, s.m_vecOptions.Count).Select(i => s.m_vecOptions[i].m_eType));
			var line = $"[Broker] enabled={ConVars.citadel_christmas_broker_enabled.Value} disabled={game.m_bChristmasBrokerDisabledByLobby} stock={game.m_nChristmasBrokerStockTier} id={s.m_nID} picks={s.m_nDraftsRemaining} left={s.m_nRoundsRemaining}/{s.m_nRoundsTotal} cards={kinds}";
			if (lastDraft != line) Console.WriteLine(lastDraft = line);
		}
		if (phase == Phase.ESBGS_Buy && ticks % (testRounds > 1 ? 32 : 80) == 0) {
			foreach (var p in Players.GetAllPawns().Where(p => p.IsValid && p.Controller?.IsBot == true)) {
				var draft = p.AsSchema<Schema.CCitadelPlayerPawn>().m_ItemDraftRoundState;
				if (draft.m_vecOptions.Count == 0 || draft.m_nDraftsRemaining == 0) continue;
				var card = draft.m_vecOptions[0];
				Console.WriteLine($"[Native] slot={p.Controller?.Slot} type={card.m_eType} id={draft.m_nID} left={draft.m_nRoundsRemaining}/{draft.m_nRoundsTotal} picks={draft.m_nDraftsRemaining} bits={card.m_Item.m_nUpgradeBits}");
			}
			Server.ExecuteCommand("citadel_bot_purchase_random_draft_option");
		}
		if (phase == Phase.ESBGS_Combat && testRounds > 1 && ticks <= 4600 * testRounds) {
			var brawl = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer).m_tStreetBrawl;
			var round = brawl.m_iRound;
			if (round + 1 < testRounds) {
				if (round != lastAdvanced) {
					lastAdvanced = round;
					// The test command awards every simulated fight to the same side.
					// Mirror 2:0 so the engine can play the fourth and fifth drafts.
					if (round == 2 && testRounds > 3) {
						int amber = brawl.m_iTeamAmberScore;
						brawl.m_iTeamAmberScore = brawl.m_iTeamSapphireScore;
						brawl.m_iTeamSapphireScore = amber;
					}
					Server.ExecuteCommand("citadel_street_brawl_advance_state");
				}
				return;
			}
		}
		if (phase == Phase.ESBGS_Combat || ticks > 4600 * testRounds) {
			done = true;
			Server.ExecuteCommand("quit");
		}
	}
}
#endif
