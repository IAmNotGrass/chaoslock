using DeadworksManaged.Api;
using DeadworksManaged.Game;
using Phase = DeadworksManaged.Game.Schema.EStreetBrawlGameState;

namespace Chaoslock;

internal sealed class StreetBrawlDraft(BrawlSettings rules, bool diagnostics = false, bool cinematicIntro = true) {
	private static readonly EAbilitySlot[] SignatureSlots = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];
	private const ECurrencyType Rerolls = ECurrencyType.EItemDraftRerolls;
	private readonly record struct Hand(int Round, int Left, uint Id, int Remaining, float RefreshAt);
	private readonly Dictionary<int, Hand> seen = [];
	private readonly Dictionary<int, (uint Id, int Left, int Picks, int Mask)> deferred = [];
	private Phase? last;
	private float nextIdlePoll;
	private bool pendingDraft;
	private bool inventoryChanged;

	// The native counter includes a player's extra Christmas hand. Writing the
	// ordinary hand limit over it can discard that hand when rerolls are off.
	internal static bool LimitHands(int rerolls, bool unlimited, bool christmas) =>
		rerolls == 0 && !unlimited && !christmas;

	internal static bool PollDraft(bool combat, bool pending, float now, ref float nextPoll) {
		if (!combat || pending) {
			nextPoll = 0;
			return true;
		}
		if (now < nextPoll) return false;
		nextPoll = now + 0.25f;
		return true;
	}

	public bool TakeInventoryChange() {
		bool changed = inventoryChanged;
		inventoryChanged = false;
		return changed;
	}
	private int lastBrokerRound = -1;
	private BrawlChances? chances;
	private readonly HashSet<int> finalDraft = [];
	private readonly HashSet<int> corruptionOffered = [];
	private readonly HashSet<int> extraCorruption = [];
	public bool InCombat => last == Phase.ESBGS_Combat;
	// Separate the second view from the engine's sequential IDs without reusing the next native ID.
	private const uint SecondPickFlag = 0x4000;
	private const float ReopenDelay = 0.9f; // Panorama DraftSelectedClassDuration is 0.8 s.

	public void Forget(int slot) {
		seen.Remove(slot);
		deferred.Remove(slot);
		finalDraft.Remove(slot);
		corruptionOffered.Remove(slot);
		extraCorruption.Remove(slot);
	}

	// The native Broker shares the draft state. Never mask, reroll or reopen its cards.
	private static bool Ordinary(Schema.ItemDraftRoundState_t draft) {
		var options = draft.m_vecOptions;
		if (options.Count != 3) return false;
		for (int i = 0; i < options.Count; i++) {
			var card = options[i];
			if (!ItemSlots.OrdinaryOption(card.m_eType, (int)card.m_Item.m_nUpgradeBits)) return false;
		}
		return true;
	}

	public void Tick() {
		if (!GameRules.IsValid || GameRules.GamePaused || GameRules.GameState != EGameState.GameInProgress) return;
		var game = SchemaObject.At<Schema.CCitadelGameRules>(GameRules.Pointer);
		var control = game.m_tStreetBrawl;
		var phase = control.m_eStreetBrawlState;
		int round = control.m_iRound;
		if (phase != last) {
			// Native PreBuy deals the hand while Panorama plays the wheel over the
			// team camera. Leave both timers alone unless the host skips the intro.
			if (!cinematicIntro && round == 0 && last == Phase.ESBGS_Init && phase == Phase.ESBGS_PreBuy)
				control.m_flNextStateTime = GameTime.FromNow(0.1f);
			last = phase;
			nextIdlePoll = 0;
			if (phase == Phase.ESBGS_Combat) inventoryChanged = true;
			if (phase is Phase.ESBGS_PreScoring or Phase.ESBGS_Scoring or Phase.ESBGS_Buy) {
				// Do not expose an unfinished hand over the native score screen.
				foreach (var pc in Players.GetAll()) {
					if (!pc.IsValid || pc.GetHeroPawn() is not { IsValid: true } pawn) continue;
					var draft = pawn.AsSchema<Schema.CCitadelPlayerPawn>().m_ItemDraftRoundState;
					if (phase == Phase.ESBGS_Buy) ResumeDraft(pc.Slot, draft);
					else HoldDraft(pc.Slot, draft);
				}
			}
			Console.WriteLine($"[Brawl] round={round + 1} phase={phase}");
			if (diagnostics) {
				foreach (var pc in Players.GetAll()) {
					if (pc.GetHeroPawn() is not { IsValid: true } p) continue;
					var levels = string.Join(",", SignatureSlots.Select(slot => p.AbilityComponent.GetAbilityBySlot(slot) is { IsValid: true } a ? $"{a.AbilityName}/{a.UpgradeBits}" : "-"));
					Console.WriteLine($"[Skills] round={round + 1} phase={phase} slot={pc.Slot} hero={p.HeroID} level={p.Level} gold={p.GetCurrency(ECurrencyType.EGold)} ap={p.GetCurrency(ECurrencyType.EAbilityPoints)} unlocks={p.GetCurrency(ECurrencyType.EAbilityUnlocks)} kit={levels}");
				}
				if (phase == Phase.ESBGS_Combat) {
					foreach (var p in Players.GetAllPawns())
						Console.WriteLine($"[Bag] {p.Controller?.Slot} " + string.Join(",", p.AbilityComponent.Abilities
							.Where(a => a.IsValid && a.IsItem).Select(a => $"{a.AbilityName}/{a.UpgradeBits}")));
				}
			}
		}
		if (phase is not (Phase.ESBGS_PreBuy or Phase.ESBGS_Buy or Phase.ESBGS_Combat)) return;
		// No draft is normally visible during combat. Still check for late offers
		// four times per second. Keep full tick precision while a hand is pending.
		if (!PollDraft(phase == Phase.ESBGS_Combat, pendingDraft || extraCorruption.Count != 0, GlobalVars.CurTime, ref nextIdlePoll)) return;
		bool wasPending = pendingDraft;
		pendingDraft = false;
		bool limitHands = LimitHands(rules.Rerolls, rules.UnlimitedRerolls, !game.m_bChristmasBrokerDisabledByLobby);
		// A dead player can keep drafting while controlling a spectator pawn.
		foreach (var player in Players.GetAll()) {
			if (!player.IsValid || player.Slot < 0 || deferred.ContainsKey(player.Slot)) continue;
			if (player.GetHeroPawn() is not { IsValid: true } p) continue;
			var pawn = p.AsSchema<Schema.CCitadelPlayerPawn>();
			var s = pawn.m_ItemDraftRoundState;
			if (rules.CorruptionMode && round == 4 && player.TeamNum is 2 or 3)
				CheckCorruption(pawn, player.Slot, phase);
			if (s.m_nID == uint.MaxValue || s.m_vecOptions.Count != 3 || s.m_nDraftsRemaining <= 0) {
				// A reroll may clear the list transiently. Only forget a completed draft.
				if (s.m_nRoundsRemaining == 0 && seen.Remove(player.Slot)) inventoryChanged = true;
				continue;
			}
			pendingDraft = true;
			if (!Ordinary(s)) {
				if (lastBrokerRound != round && s.m_vecOptions[0].m_eType == Schema.EItemDraftOptionType.Christmas) {
					lastBrokerRound = round;
					Console.WriteLine($"[Brawl] round={round + 1} native Christmas offer");
				}
				seen.Remove(player.Slot);
				continue;
			}
			SyncHand(p, player.Slot, s, round, phase, limitHands);
		}
		if (wasPending && !pendingDraft) inventoryChanged = true;
	}

	// The old round setting alone no longer issues a charge on build 6947.
	// Only signal the stock picker after the player's entire queue (including gifts) has cleared.
	private void CheckCorruption(Schema.CCitadelPlayerPawn pawn, int slot, Phase phase) {
		if (phase == Phase.ESBGS_Combat) {
			if (extraCorruption.Remove(slot) && pawn.m_nStreetBrawlCorruptionsAvailable == 1)
				pawn.m_nStreetBrawlCorruptionsAvailable = 0;
			return;
		}
		if (phase != Phase.ESBGS_Buy || corruptionOffered.Contains(slot)) return;
		if (pawn.m_nStreetBrawlCorruptionsAvailable > 0) {
			corruptionOffered.Add(slot);
			return;
		}
		var state = pawn.m_ItemDraftRoundState;
		if (state.m_nRoundsRemaining > 0 || state.m_nDraftsRemaining > 0 || state.m_vecOptions.Count != 0) {
			if (state.m_nDraftsRemaining > 0 && Ordinary(state)) finalDraft.Add(slot);
			return;
		}
		if (state.m_nID != uint.MaxValue || !finalDraft.Remove(slot)) return;
		pawn.m_nStreetBrawlCorruptionsAvailable = 1;
		corruptionOffered.Add(slot);
		extraCorruption.Add(slot);
		if (diagnostics) Console.WriteLine($"[Corruption] offered slot={slot} round=5");
	}

	private void HoldDraft(int slot, Schema.ItemDraftRoundState_t draft) {
		if (deferred.ContainsKey(slot) || draft.m_nID == uint.MaxValue ||
		    !Ordinary(draft) || draft.m_nDraftsRemaining <= 0) return;
		int mask = 0;
		for (int i = 0; i < 3; ++i) {
			var option = draft.m_vecOptions[i];
			if (option.m_bHasBeenDrafted) mask |= 1 << i;
			option.m_bHasBeenDrafted = true;
		}
		deferred[slot] = (draft.m_nID, draft.m_nRoundsRemaining, draft.m_nDraftsRemaining, mask);
		draft.m_nID = uint.MaxValue;
		draft.m_nDraftsRemaining = draft.m_nRoundsRemaining = 0;
	}

	private void ResumeDraft(int slot, Schema.ItemDraftRoundState_t draft) {
		if (!deferred.Remove(slot, out var saved)) return;
		// Never overwrite fresh options if the engine already dealt the next round.
		if (draft.m_nID != uint.MaxValue || !Ordinary(draft)) return;
		draft.m_nID = saved.Id;
		draft.m_nRoundsRemaining = saved.Left;
		draft.m_nDraftsRemaining = saved.Picks;
		for (int i = 0; i < 3; ++i)
			draft.m_vecOptions[i].m_bHasBeenDrafted = (saved.Mask & (1 << i)) != 0;
	}

	private void SyncHand(CCitadelPlayerPawn pawn, int slot, Schema.ItemDraftRoundState_t draft, int round, Phase phase, bool limitHands) {
		// In fixed mode every new ID is a new hand. Native Remaining counts the
		// entire backlog, including unfinished draws from earlier game rounds.
		if (limitHands) {
			int left = rules.Hands;
			if (seen.TryGetValue(slot, out var prior)) {
				if (prior.Round == round) left = prior.Left - (draft.m_nID == prior.Id ? 0 : 1);
			} else if (draft.m_nRoundsRemaining > 0) {
				// A hot reload can attach partway through a round.
				left = Math.Min(left, draft.m_nRoundsRemaining);
			}
			if (left == 0) {
				HoldDraft(slot, draft);
				Console.WriteLine($"[Brawl] slot={slot} round={round + 1} reached {rules.Hands} hands");
				return;
			}
			if (draft.m_nRoundsTotal != rules.Hands) draft.m_nRoundsTotal = rules.Hands;
			if (draft.m_nRoundsRemaining != left) draft.m_nRoundsRemaining = left;
		}
		// A new ID can mean a reroll. Only advancing to another hand renews the pick budget.
		bool sameHand = seen.TryGetValue(slot, out var prev) && prev.Round == round && prev.Left == draft.m_nRoundsRemaining;
		if ((rules.Chances is { Count: > 0 } || rules.ItemWeights is { Count: > 0 }) && (!sameHand || prev.Id != draft.m_nID) &&
		    (draft.m_nID & SecondPickFlag) == 0 && !draft.m_vecOptions[0].m_bHasBeenDrafted &&
		    !draft.m_vecOptions[1].m_bHasBeenDrafted && !draft.m_vecOptions[2].m_bHasBeenDrafted)
			(chances ??= new BrawlChances(rules, diagnostics)).Apply(pawn, draft, round, reroll: sameHand);
		int remaining = Math.Min(rules.Picks, draft.m_nDraftsRemaining);
		if (sameHand) remaining = Math.Min(remaining, prev.Remaining);
		if (draft.m_nDraftsRemaining != remaining) draft.m_nDraftsRemaining = remaining;
		// The engine fills Remaining from VData but leaves Total at 0 on build 6916.
		if (draft.m_nDraftsTotal != rules.Picks) draft.m_nDraftsTotal = rules.Picks;

		// Use the game's own currency transaction rather than marking an array element dirty.
		if (rules.UnlimitedRerolls && phase != Phase.ESBGS_Combat) {
			int delta = Math.Max(1, rules.Rerolls) - pawn.GetCurrency(Rerolls);
			if (delta > 0)
				pawn.ModifyCurrency(Rerolls, delta, ECurrencySource.ECheats, silent: true, forceGain: true);
		}

		if (sameHand && prev.Id == draft.m_nID && prev.Remaining == remaining) {
			if (prev.RefreshAt > 0 && GlobalVars.CurTime >= prev.RefreshAt) {
				// The vanilla picker clears its cards after a click. Reopen the
				// same options once after that animation, without a new roll.
				int mask = 0;
				for (int i = 0; i < 3; i++)
					if (draft.m_vecOptions[i].m_bHasBeenDrafted) mask |= 1 << i;
				if (mask is 1 or 2 or 4) {
					// Native draft resolution still reads all three item tokens, including the used one.
					draft.m_nID = prev.Id | SecondPickFlag;
					if (diagnostics) Console.WriteLine($"[Reopen] slot={slot} id={prev.Id}->{draft.m_nID} left={prev.Left} picks={remaining} mask={mask} options={draft.m_vecOptions[0].m_Item.m_unItemID},{draft.m_vecOptions[1].m_Item.m_unItemID},{draft.m_vecOptions[2].m_Item.m_unItemID}");
				}
				seen[slot] = prev with { Id = draft.m_nID, RefreshAt = 0 };
			}
			return;
		}
		int chosen = 0;
		for (int i = 0; i < draft.m_vecOptions.Count; i++)
			if (draft.m_vecOptions[i].m_bHasBeenDrafted) chosen++;
		float refreshAt = rules.Picks == 2 && remaining == 1 && chosen == 1 && (draft.m_nID & SecondPickFlag) == 0
			? GlobalVars.CurTime + ReopenDelay : 0;
		var hand = new Hand(round, draft.m_nRoundsRemaining, draft.m_nID, remaining, refreshAt);
		seen[slot] = hand;
		if (diagnostics) Console.WriteLine($"[Hand] slot={slot} round={round + 1} phase={phase} id={hand.Id} left={hand.Left}/{draft.m_nRoundsTotal} picks={remaining}/{draft.m_nDraftsTotal} available={draft.m_vecOptions.Count - chosen} alive={pawn.IsAlive} rolls={pawn.GetCurrency(Rerolls)}");
	}
}
