using DeadworksManaged.Api;

namespace Chaoslock;

public class EventSettings {
	public bool Enabled { get; set; } = true;
	/// <summary>Relative chance of being picked. 0 disables the event.</summary>
	public int Weight { get; set; } = 10;
	public string Title { get; set; } = "";
	public string Description { get; set; } = "";
}

public class ChaosConfig : IConfig {
	public MatchBotSettings? MatchBots { get; set; }
	public bool ChristmasMode { get; set; }
	public BrawlSettings? StreetBrawl { get; set; }
	public int ConfigVersion { get; set; } = 10;

	// ── Scheduling ─────────────────────────────────────────────
	/// <summary>Start the event cycle automatically when the match enters GameInProgress.</summary>
	public bool AutoStart { get; set; } = true;
	/// <summary>
	/// Events that run for the whole match (a mode's rules, set by the Chaoslock app): started a
	/// few seconds into the match and ended only when it ends. Random events never pick them or
	/// anything that clashes with them.
	/// </summary>
	public List<string> Rules { get; set; } = new();
	/// <summary>The mode's name, announced at the start of the match; empty for none.</summary>
	public string ModeName { get; set; } = "";
	/// <summary>
	/// Items whose active effect a team (or both) has for the whole match, a custom mode's choice.
	/// Started with the rules; see <see cref="Events.ItemEffectsEvent"/>.
	/// </summary>
	public List<ItemEffect> ItemEffects { get; set; } = new();
	/// <summary>Seconds after the match starts before the first event.</summary>
	public int FirstEventDelaySeconds { get; set; } = 30;
	/// <summary>Seconds between events. Each event lasts until the next one replaces it.</summary>
	public int IntervalSeconds { get; set; } = 30;
	/// <summary>
	/// Weight multiplier for events that haven't run yet this match; one that ran n times has its
	/// weight divided by 1 + n. 1 turns this off (plain weights).
	/// </summary>
	public double UnseenEventBoost { get; set; } = 3.0;
	/// <summary>Never pick the same event twice in a row (when more than one is enabled).</summary>
	public bool AvoidRepeat { get; set; } = true;

	// ── Presentation ───────────────────────────────────────────
	/// <summary>Title of the center-screen end notices (the name is historical; nothing goes to chat).</summary>
	public string ChatPrefix { get; set; } = "[随机事件]";
	public string EndText { get; set; } = "事件「{title}」结束";
	public string AnnounceSound { get; set; } = "Mystical.Piano.AOE.Warning";
	/// <summary>Announcement title for the timed event. {title} is the event's title.</summary>
	public string EventTitleFormat { get; set; } = "{title}";
	/// <summary>Announcement title for a bonus event. {reason} is what died, {title} the event.</summary>
	public string BonusTitleFormat { get; set; } = "{reason}被击倒！额外事件：{title}";

	// ── Match ──────────────────────────────────────────────────
	/// <summary>Seconds players wait in base before the zipline launch; the plugin holds the match start that long. 0 starts at once.</summary>
	public int WarmupSeconds { get; set; } = 25;
	/// <summary>Keep players in base during warmup with the base exits' spawn blockers, like a normal pregame.</summary>
	public bool WarmupBarriers { get; set; } = true;
	/// <summary>
	/// Play the patron intro (camera on the Hidden King / Archmother) when the match starts, like
	/// a matchmade game. The game only plays it with a matchmaking lobby unless
	/// citadel_cinematic_intro_enabled is 1, which this sets in standard mode.
	/// Street Brawl uses its own team camera before the first draft instead.
	/// </summary>
	public bool CinematicIntro { get; set; } = true;
	/// <summary>Refuse the in-game hero menu once the match is on (warmup still allows changing).</summary>
	public bool LockHeroes { get; set; } = true;
	/// <summary>
	/// The app reads quick states (only players and troopers, three between the full ones each second)
	/// and keeps the zipline nodes while a full state leaves them out. The Chaoslock app sets this from
	/// 1.0.6 on; older apps take only full states, so without it the 对局 page gets one a second.
	/// </summary>
	public bool QuickStates { get; set; } = false;
	/// <summary>Spread each team over the lanes when the match starts.</summary>
	public bool AutoAssignLanes { get; set; } = true;
	/// <summary>
	/// Lane fill order. On dl_midtown Blue is the middle lane, Yellow and Purple (green on the
	/// minimap) the sides. One player per team goes to the first, two to the first two, and so on.
	/// </summary>
	public List<string> LanePriority { get; set; } = new() { "Blue", "Yellow", "Purple" };

	// ── Bonus events ───────────────────────────────────────────
	/// <summary>Start an extra event whenever one of <see cref="BonusTriggers"/> dies.</summary>
	public bool BonusOnBossKill { get; set; } = true;
	/// <summary>How long a bonus event lasts. It runs alongside the timed event and never repeats one that is running.</summary>
	public int BonusDurationSeconds { get; set; } = 180;
	/// <summary>Entity designer name -> what the announcement calls it.</summary>
	public Dictionary<string, string> BonusTriggers { get; set; } = new() {
		["npc_boss_tier2"] = "Walker",
		["npc_super_neutral"] = "中路 Boss",
	};
	/// <summary>{reason} for bonus events started with chaos_bonus.</summary>
	public string ManualBonusReason { get; set; } = "管理员";

	// ── Events ─────────────────────────────────────────────────
	/// <summary>Per-event settings keyed by event id. Ids missing here fall back to their built-in defaults.</summary>
	public Dictionary<string, EventSettings> Events { get; set; } = DefaultEvents();

	// ability_shuffle
	/// <summary>Carry ability points spent during the shuffle back to the original abilities. Off by default: the originals come back exactly as they were.</summary>
	public bool ShuffleKeepUpgrades { get; set; } = false;
	/// <summary>A dealt ability comes upgraded the way its owner had it (the slot's unlock stays the receiver's). Off: upgrades follow the slot.</summary>
	public bool ShuffleDonorUpgrades { get; set; } = true;
	/// <summary>
	/// Extra non-ultimate abilities thrown into the pool besides those of the heroes in the match.
	/// Careful: an ability of a hero nobody plays may use resources the map never loaded, and the
	/// engine crashes on those (as werewolf form did before it was precached).
	/// </summary>
	public List<string> ShuffleExtraAbilities { get; set; } = new();
	/// <summary>Extra ultimates thrown into the pool; same caveat as <see cref="ShuffleExtraAbilities"/>.</summary>
	public List<string> ShuffleExtraUltimates { get; set; } = new();

	// legendary_item
	/// <summary>
	/// Street Brawl legendary items. Unknown names are dropped (and logged) on load,
	/// so a game update that renames one won't break the event.
	/// </summary>
	public Dictionary<string, string> LegendaryItems { get; set; } = new(DefaultLegendaries);
	private static readonly Dictionary<string, string> DefaultLegendaries = new() {
		// internal name                 -> name shown in chat
		["upgrade_infinite_rounds"]      = "Infinite Rounds",
		["upgrade_runed_gauntlets"]      = "Runed Gauntlets",
		["upgrade_cloak_of_opportunity"] = "Cloak of Opportunity",
		["upgrade_electric_slippers"]    = "Electric Slippers",
		["upgrade_eternal_gift"]         = "Eternal Gift",
		["upgrade_shadow_strike"]        = "Shadow Strike",
		["upgrade_mystical_piano"]       = "Mystical Piano",
		["upgrade_omnicharge_pendant"]   = "Omnicharge Signet",
		["upgrade_prism_blast"]          = "Prism Blast",
		["upgrade_shrink_ray"]           = "Shrink Ray",
		["upgrade_unstable_concoction"]  = "Unstable Concoction",
		["upgrade_celestial_guidance"]   = "Celestial Blessing",
		["upgrade_nullification_aura"]   = "Nullification Burst",
		["upgrade_icarus_wings"]         = "Seraphim Wings",
		["upgrade_shivas_bracelet"]      = "寒霜护符",
		["upgrade_patrons_blessing"]     = "秘术管道",
		["upgrade_eldritch_shot"]        = "Haunting Shot",
	};
	/// <summary>Independent of the timed event, which always rolls one item.</summary>
	public int WholeMatchLegendaryCount { get; set; } = 1;
	public bool? WholeMatchLegendaryEnhanced { get; set; }
	/// <summary>Give the enhanced version of the legendary item.</summary>
	public bool LegendaryEnhanced { get; set; } = false;
	/// <summary>Let players keep the item after the event ends instead of taking it back.</summary>
	public bool LegendaryKeepAfterEvent { get; set; } = false;

	// shrink
	public float ShrinkScale { get; set; } = 0.5f;
	/// <summary>Scale for the whole-match rule only. Zero uses the normal shrink setting.</summary>
	public float WholeMatchShrinkScale { get; set; }

	// rapid_stamina
	/// <summary>Seconds for stamina to go from empty to full.</summary>
	public float StaminaRefillSeconds { get; set; } = 1.5f;

	// stealth
	/// <summary>How long attacking keeps a player visible.</summary>
	public float StealthRevealSeconds { get; set; } = 1.5f;

	// werewolf / goo_ball
	/// <summary>Cast the borrowed ultimate for players whenever it isn't running, so they spend the event in it.</summary>
	public bool ForceUltimates { get; set; } = true;
	/// <summary>Seconds between a forced ultimate ending and the next cast.</summary>
	public float ForcedUltGapSeconds { get; set; } = 0.5f;

	// hotel
	/// <summary>Also swap everyone's ultimate for Hotel Guest. Off: they keep their own and get it as a hidden extra ability.</summary>
	public bool HotelSwapUltimate { get; set; } = false;
	/// <summary>Seconds a guest who walked out through the hotel's exit stays out before being checked in again.</summary>
	public float HotelRecheckSeconds { get; set; } = 2f;

	// ability_shuffle / hero_copy / werewolf / goo_ball / hotel
	/// <summary>
	/// Heroes whose abilities these events never take away or hand out. Solomon's chess pieces
	/// belong to his abilities: removing one makes his pieces vanish and crashed the server.
	/// </summary>
	public List<string> KitSwapExcludedHeroes { get; set; } = new();

	// lash_kit
	/// <summary>Cooldown in seconds of everyone's Lash abilities 1-3 during lash_kit (the ultimate keeps its own).</summary>
	public float LashCooldownSeconds { get; set; } = 0.5f;

	// hero_copy
	/// <summary>Random heroes precached each map for hero_copy, besides the heroes being played.</summary>
	public int HeroCopyPrecacheCount { get; set; } = 4;
	/// <summary>The hero hero_copy always picks (e.g. "hero_lash"); empty for a random one each time.</summary>
	public string HeroCopyHero { get; set; } = "";
	/// <summary>
	/// Per-slot overrides. In a whole-match mix with no base hero, empty slots keep each
	/// player's own abilities. With no overrides at all, the original random kit still applies.
	/// </summary>
	public List<string> HeroCopySlots { get; set; } = new() { "", "", "", "" };

	/// <summary>Whole-match limits in slot order, including the ultimate. Zero keeps the original timer.</summary>
	public float[] HeroCopyCooldowns { get; set; } = [];
	/// <summary>Pre-slot configs capped only the first three copied abilities.</summary>
	public float HeroCopyCooldownSeconds { get; set; }

	/// <summary>Whole-match loadouts for teams 2 and 3. Null keeps the original Plants vs Zombies rule.</summary>
	public TeamKit[]? TeamKits { get; set; }

	// melee_fists
	/// <summary>Silence modifiers to try in order; the game has no stand-alone one.</summary>
	public List<string> SilenceModifiers { get; set; } = new(DefaultSilenceModifiers);
	// Silences defined with nothing else in them (no slow, particles or values), per the game data.
	public static readonly string[] DefaultSilenceModifiers = [
		"ability_health_swap/modifier_citadel_silenced",
		"ability_warden_lock_down/modifier_citadel_silenced",
		"modifier_citadel_silenced",
	];

	// seraphim_wings / melee_fists
	public List<string> SeraphimItems { get; set; } = new() { "upgrade_icarus_wings" };
	/// <summary>
	/// Melee items in the game: upgrade_melee_charge (Melee Charge), upgrade_lifestrike_gauntlets
	/// (Melee Lifesteal), upgrade_melee_rebuttal (Rebuttal), upgrade_acolytes_glove (Spirit Strike),
	/// upgrade_boxing_glove (Lifestrike), upgrade_superacolytes_glove (Hex-Sealed Knuckles, disabled in the game),
	/// upgrade_spirit_snatch (Spirit Snatch), upgrade_crushing_fists, upgrade_runed_gauntlets.
	/// </summary>
	public List<string> MeleeItems { get; set; } = new() {
		"upgrade_melee_charge", "upgrade_crushing_fists", "upgrade_runed_gauntlets",
		"upgrade_lifestrike_gauntlets", "upgrade_melee_rebuttal", "upgrade_boxing_glove",
		"upgrade_acolytes_glove", "upgrade_spirit_snatch",
	};
	/// <summary>Give melee_fists' items as their enhanced versions.</summary>
	public bool MeleeItemsEnhanced { get; set; } = true;
	/// <summary>Silence everyone during melee_fists.</summary>
	public bool MeleeSilence { get; set; } = true;
	/// <summary>Disarm everyone (no guns) during melee_fists.</summary>
	public bool MeleeDisarm { get; set; } = true;

	// plants_zombies
	/// <summary>Cooldown in seconds of the zombies' handed-out abilities (Grasping Hands, Borrowed Decree).</summary>
	public float PvzZombieCooldownSeconds { get; set; } = 10f;
	/// <summary>Cooldown (charge recharge) in seconds of the plants' Mini Turret.</summary>
	public float PvzTurretCooldownSeconds { get; set; } = 0.5f;
	/// <summary>Cooldown in seconds of the plants' Spectral Wall.</summary>
	public float PvzPlantCooldownSeconds { get; set; } = 2f;
	/// <summary>Unused since cooldowns became fixed; kept so older config files load without a warning.</summary>
	public float PvzCooldownScale { get; set; } = 0.5f;

	// giants_tiny: ability values for the two sides (enhanced item values from the Deadworks database).
	/// <summary>Colossus side. Base item: 35/35 resist, 1.2 model scale; enhanced adds +10 resist, +0.2 scale.</summary>
	public Dictionary<string, float> GiantValues { get; set; } = new() {
		["BuffBulletResist"] = 45f,
		["BuffTechResist"] = 45f,
		["BonusMeleeDamagePercent"] = 30f,
		["ModelScaleGrowth"] = 1.4f,
		// The item also slows nearby enemies (24% move, -22% dash); off here for balance.
		["SlowPercent"] = 0f,
		["GroundDashReductionPercent"] = 0f,
		// The item's passive stats (its intrinsic modifier), given only above 0. The item: +25% base health, +15% weapon damage.
		["BonusBaseHealth"] = 0f,
		["BaseAttackDamagePercent"] = 0f,
	};
	/// <summary>Tiny team only. Movement and fire rate are independent of the model scale.</summary>
	public Dictionary<string, float> TinyValues { get; set; } = new() {
		// In the game's units: its "m" values are meters × 39.37 (7 m/s here; plain 7 was 0.18 m/s).
		["BonusMoveSpeed"] = 275.6f,
		["BonusFireRate"] = 40f,
		["ModelScaleGrowth"] = 0.35f,
	};

	// rift_troopers
	/// <summary>Apply the game's own rift trooper buff (citadel_koth_cashin/kothtrooper). The values below are used only if the game refuses it.</summary>
	public bool RiftUseGameBuff { get; set; } = true;
	// The game's level-1 rift buff, emulated: +100% health, +100% damage, x1.57 size, 30% spirit / 25% melee resist.
	public float RiftHealthMult { get; set; } = 2f;
	public float RiftDamageMult { get; set; } = 2f;
	public float RiftScale { get; set; } = 1.57f;
	public float RiftSpiritResist { get; set; } = 30f;
	public float RiftMeleeResist { get; set; } = 25f;
	/// <summary>Unused: new troopers are always buffed once they've landed. Kept so older config files load without a warning.</summary>
	public bool RiftScaleNewTroopers { get; set; } = true;

	// rejuv_stones
	public int RejuvCount { get; set; } = 6;
	/// <summary>Minimum distance between two stones, in game units (the map is roughly 20000 across).</summary>
	public float RejuvMinSpacing { get; set; } = 2500f;
	/// <summary>Lift above the navmesh point so the pickup doesn't spawn inside the floor.</summary>
	public float RejuvHeightOffset { get; set; } = 32f;
	/// <summary>Remove stones nobody picked up when the event ends.</summary>
	public bool RejuvRemoveOnEnd { get; set; } = true;
	public string RejuvEntity { get; set; } = "citadel_item_pickup_rejuv";

	// sinners_sacrifice
	/// <summary>How many Sinner's Sacrifices to spawn.</summary>
	public int SinnersCount { get; set; } = 30;
	/// <summary>Minimum distance between two of them, in game units.</summary>
	public float SinnersMinSpacing { get; set; } = 1000f;
	/// <summary>Buffs a light / heavy melee success drops while the event runs (the game's own counts come back after).</summary>
	public int SinnersLightBuffs { get; set; } = 1;
	public int SinnersHeavyBuffs { get; set; } = 4;
	/// <summary>Extra souls for the hit that breaks one, on top of what the game pays. 0 = only the game's payout.</summary>
	public int SinnersBonusSouls { get; set; } = 0;
	/// <summary>Souls each vault gives. 0 = the game's own vault reward (155, +1.08% per minute of match time).</summary>
	public int SinnersGold { get; set; } = 0;
	/// <summary>Multiplier on the game's vault reward when SinnersGold is 0.</summary>
	public float SinnersGoldScale { get; set; } = 2f;

	public EventSettings GetEvent(string id, EventSettings fallback) =>
		Events.TryGetValue(id, out var s) ? s : fallback;

	// Missing entries in older configs retain their built-in defaults. Do not build the
	// entire defaults table on every lookup (including reads of the active event).
	private Dictionary<string, EventSettings>? _fallbackEvents;
	internal EventSettings SettingsFor(string id) {
		if (Events.TryGetValue(id, out var entry)) return entry;
		return (_fallbackEvents ??= DefaultEvents()).GetValueOrDefault(id) ?? new() { Title = id };
	}

	public static Dictionary<string, EventSettings> DefaultEvents() => new() {
		["ability_shuffle"] = new() { Title = "技能大乱炖", Description = "所有人的技能被随机打乱!" },
		["legendary_item"] = new() { Title = "传说降临", Description = "每人获得一件随机传说物品!" },
		["werewolf"] = new() { Title = "狼人之夜", Description = "所有人的大招变成 Silver 的狼人变身，一变就是整个事件!" },
		["goo_ball"] = new() { Title = "魔液滚滚", Description = "所有人的大招变成魔液的滚球，按大招开滚，一直滚到事件结束!" },
		["hotel"] = new() { Title = "欢迎入住", Description = "所有人都被关进了 Doorman 的酒店!" },
		["hero_copy"] = new() { Title = "千人一面", Description = "所有人都在用 {hero} 的技能!" },
		["lash_kit"] = new() { Title = "鞭笞时刻", Description = "所有人都变成满级 Lash 的技能组，除大招外冷却只有 0.5 秒!" },
		["shrink"] = new() { Title = "缩小药水", Description = "所有人缩小了!" },
		["enhanced_shop"] = new() { Title = "加强商店", Description = "本轮购买的物品全部为加强版!" },
		["corrupted_shop"] = new() { Title = "异化商店", Description = "本轮购买的物品全部为异化版!" },
		["rejuv_stones"] = new() { Title = "复活石雨", Description = "地图上随机出现了 6 个复活石!" },
		["no_cooldown"] = new() { Title = "技能无限", Description = "普通主动技能冷却 0.1 秒，部分效果持续到事件结束或被解除。" },
		["rift_troopers"] = new() { Title = "裂隙大军", Description = "双方兵线全部变成裂隙兵!" },
		["rapid_stamina"] = new() { Title = "耐力速回", Description = "耐力恢复速度大幅提升!" },
		["stealth"] = new() { Title = "隐身对决", Description = "暗影突袭：近身不显形，隐身近战吸取双抗。" },
		["seraphim_wings"] = new() { Title = "炽天使降临", Description = "所有人获得炽天使之翼!" },
		["item_effects"] = new() { Title = "物品效果", Description = "整局带着选定物品的效果" },
		["melee_fists"] = new() { Title = "铁拳时刻", Description = "只能用拳头了：物品换成全套加强版近战装备，同时被沉默和缴械!" },
		["plants_zombies"] = new() { Title = "植物大战僵尸", Description = "{hero}！僵尸技能冷却 10 秒，植物炮台 0.5 秒、灵体墙 2 秒!" },
		["giants_tiny"] = new() { Title = "巨人国与小人国", Description = "{hero}!" },
		["duplicate_items"] = new() { Title = "重复购买", Description = "在商店或己方泉水打开商店，右键已有商品再买一件，左键出售。" },
		["sinners_sacrifice"] = new() { Title = "迷失者狂欢", Description = "地图上出现 30 个满充能的迷失者抉择：重击拿走全部魂魄和 4 个增益，轻击拿一个增益!" },
		["all_flex_slots"] = new() { Title = "槽位全开", Description = "双方弹性槽位全部解锁，直到本局结束!" },
		["friendly_fire"] = new() { Enabled = false, Title = "背刺时刻", Description = "队友伤害已开启，小心身边的人!" },
	};

	public void Validate() {
		// Version 2: the default interval went from 3 to 2 minutes.
		if (ConfigVersion < 2) {
			if (IntervalSeconds == 180) IntervalSeconds = 120;
			ConfigVersion = 2;
		}
		// Version 3: all_flex_slots is back in the pool (it was shipped switched off).
		if (ConfigVersion < 3) {
			if (Events.TryGetValue("all_flex_slots", out var flex)) flex.Enabled = true;
			ConfigVersion = 3;
		}
		// Version 4: the default interval went from 2 minutes to 90 s.
		if (ConfigVersion < 4) {
			if (IntervalSeconds == 120) IntervalSeconds = 90;
			ConfigVersion = 4;
		}
		// Version 5: plants_zombies cooldowns are fixed (10 s / 2 s) instead of halved.
		if (ConfigVersion < 5) {
			if (Events.TryGetValue("plants_zombies", out var pvz) && pvz.Description == "{hero}！技能冷却减半!")
				pvz.Description = DefaultEvents()["plants_zombies"].Description;
			// Hex-Sealed Knuckles is disabled in the game now, so only 8 melee items exist.
			MeleeItems.Remove("upgrade_superacolytes_glove");
			if (SilenceModifiers.SequenceEqual(["modifier_citadel_silenced", "ability_health_swap/modifier_citadel_silenced", "ability_nano_shadow_step/modifier_citadel_silenced"]))
				SilenceModifiers = new(DefaultSilenceModifiers);
			ConfigVersion = 5;
		}
		// Version 6: the rift emulation uses the game's level-1 rift numbers.
		if (ConfigVersion < 6) {
			if (RiftDamageMult == 1.5f) RiftDamageMult = 2f;
			if (RiftScale == 1.3f) RiftScale = 1.57f;
			ConfigVersion = 6;
		}
		// Version 7: Solomon joins kit swaps (his pieces are cleared first); hotel recheck 5 -> 2 s.
		if (ConfigVersion < 7) {
			if (KitSwapExcludedHeroes.SequenceEqual(["hero_chessmaster"])) KitSwapExcludedHeroes.Clear();
			if (HotelRecheckSeconds == 5f) HotelRecheckSeconds = 2f;
			ConfigVersion = 7;
		}
		// Version 8: 30 Sinner's Sacrifices instead of 20.
		if (ConfigVersion < 8) {
			if (SinnersCount == 20) SinnersCount = 30;
			if (SinnersMinSpacing == 1200f) SinnersMinSpacing = 1000f;
			if (Events.TryGetValue("sinners_sacrifice", out var sinners) && sinners.Description.StartsWith("地图上出现 20 个"))
				sinners.Description = DefaultEvents()["sinners_sacrifice"].Description;
			ConfigVersion = 8;
		}
		// Version 9: ShuffleKeepUpgrades is off by default now.
		if (ConfigVersion < 9) {
			ShuffleKeepUpgrades = false;
			ConfigVersion = 9;
		}
		// Version 10: the plants' Mini Turret got its own cooldown (0.5 s); the description says so.
		if (ConfigVersion < 10) {
			if (Events.TryGetValue("plants_zombies", out var pvz) && pvz.Description == "{hero}！僵尸技能冷却 10 秒，植物技能冷却 2 秒!")
				pvz.Description = DefaultEvents()["plants_zombies"].Description;
			ConfigVersion = 10;
		}
		// Before 0.5 the default listed Haunting Scream under Haunting Shot's name.
		if (LegendaryItems.Remove("upgrade_haunting_scream", out var label) && label == "Haunting Shot")
			LegendaryItems.TryAdd("upgrade_eldritch_shot", label);
		else if (label != null)
			LegendaryItems["upgrade_haunting_scream"] = label;

		// Only expand the exact previous default pool. Respect custom inclusions and bans.
		if (LegendaryItems.Count == 15 && DefaultLegendaries
			.Where(kv => kv.Key is not ("upgrade_shivas_bracelet" or "upgrade_patrons_blessing"))
			.All(kv => LegendaryItems.GetValueOrDefault(kv.Key) == kv.Value))
			LegendaryItems = new(DefaultLegendaries);
		WholeMatchLegendaryCount = Math.Clamp(WholeMatchLegendaryCount, 1, Math.Max(1, LegendaryItems.Count));

		if (FirstEventDelaySeconds < 1) FirstEventDelaySeconds = 1;
		if (IntervalSeconds < 10) IntervalSeconds = 10;
		if (ShrinkScale <= 0.05f) ShrinkScale = 0.05f;
		if (UnseenEventBoost < 1) UnseenEventBoost = 1;
		if (Events.TryGetValue("enhanced_shop", out var enhanced) && enhanced.Title == "黄金商店") enhanced.Title = "加强商店";
		// Entries written by hand or by the Chaoslock app may carry only Enabled/Weight.
		var defaults = DefaultEvents();
		foreach (var (id, e) in Events) {
			if (!defaults.TryGetValue(id, out var d)) continue;
			if (string.IsNullOrEmpty(e.Title)) e.Title = d.Title;
			if (string.IsNullOrEmpty(e.Description) || (id == "no_cooldown" &&
				e.Description is "指定技能和物品保留冷却，效果不限时。其他主动技能冷却 0.1 秒。" or "技能冷却只有 0.1 秒，增益也不会消失!" or "技能冷却只有 0.1 秒，增益不会消失"))
				e.Description = d.Description;
		}
		if (RejuvCount < 1) RejuvCount = 1;
		SinnersCount = Math.Clamp(SinnersCount, 1, 100);
		SinnersLightBuffs = Math.Clamp(SinnersLightBuffs, 0, 10);
		SinnersGoldScale = Math.Clamp(SinnersGoldScale, 0.1f, 20f);
		SinnersHeavyBuffs = Math.Clamp(SinnersHeavyBuffs, 0, 10);
		if (SinnersMinSpacing < 0) SinnersMinSpacing = 0;
		if (BonusDurationSeconds < 10) BonusDurationSeconds = 10;
		WarmupSeconds = Math.Clamp(WarmupSeconds, 0, 600);
		if (StaminaRefillSeconds < 0.05f) StaminaRefillSeconds = 0.05f;
		PvzZombieCooldownSeconds = Math.Clamp(PvzZombieCooldownSeconds, 0.1f, 600f);
		LashCooldownSeconds = Math.Clamp(LashCooldownSeconds, 0.1f, 600f);
		PvzPlantCooldownSeconds = Math.Clamp(PvzPlantCooldownSeconds, 0.1f, 600f);
		PvzTurretCooldownSeconds = Math.Clamp(PvzTurretCooldownSeconds, 0.1f, 600f);
		if (ForcedUltGapSeconds < 0) ForcedUltGapSeconds = 0;
		HeroCopyPrecacheCount = Math.Clamp(HeroCopyPrecacheCount, 0, 20);
		HeroCopySlots = (HeroCopySlots ?? new()).Concat(Enumerable.Repeat("", 4)).Take(4).Select(h => h ?? "").ToList();
		static float Cap(float seconds) => float.IsFinite(seconds) && seconds > 0 ? Math.Clamp(seconds, 0.1f, 600f) : 0f;
		bool partialCopy = string.IsNullOrEmpty(HeroCopyHero) && HeroCopySlots.Any(h => h.Length > 0);
		HeroCopyCooldowns = HeroCopyCooldowns is { Length: 4 } caps ? caps.Select(Cap).ToArray()
			: Enumerable.Range(0, 4).Select(i => i < 3 && (!partialCopy || HeroCopySlots[i].Length > 0)
				? Cap(HeroCopyCooldownSeconds) : 0f).ToArray();
		if (TeamKits is [not null, not null]) {
			foreach (var team in TeamKits) {
				team.Slots = Enumerable.Range(0, 4).Select(i => team.Slots?.ElementAtOrDefault(i) ?? "").ToArray();
				team.Cooldowns = Enumerable.Range(0, 4).Select(i => Cap(team.Cooldowns?.ElementAtOrDefault(i) ?? 0f)).ToArray();
			}
		} else TeamKits = null;
		if (StealthRevealSeconds < 0) StealthRevealSeconds = 0;
		if (RiftHealthMult <= 0) RiftHealthMult = 1;
		if (RiftDamageMult < 0) RiftDamageMult = 1;
		if (RiftScale <= 0.05f) RiftScale = 1;
		RiftSpiritResist = Math.Clamp(RiftSpiritResist, 0f, 100f);
		RiftMeleeResist = Math.Clamp(RiftMeleeResist, 0f, 100f);
		if (RejuvMinSpacing < 0) RejuvMinSpacing = 0;
		foreach (var e in Events.Values)
			if (e.Weight < 0) e.Weight = 0;
	}
}

/// <summary>Each slot borrows a hero's ability at that same index. Empty slots keep the player's own ability.</summary>
public sealed class TeamKit {
	public string[] Slots { get; set; } = ["", "", "", ""];
	/// <summary>Cooldown and recharge caps for all four slots, in seconds. Zero leaves the timer alone.</summary>
	public float[] Cooldowns { get; set; } = new float[4];
}

/// <summary>
/// One item for a custom mode, on a team: the item itself handed out (<see cref="Give"/>), and/or
/// its active use's buff kept on all match (<see cref="Modifier"/>, with values).
/// </summary>
public sealed class ItemEffect {
	/// <summary>The item, e.g. "upgrade_colossus".</summary>
	public string Item { get; set; } = "";
	/// <summary>Hand the item out (it can't be sold; taken back when the match ends).</summary>
	public bool Give { get; set; }
	public bool Enhanced { get; set; }
	public bool Corrupted { get; set; }
	/// <summary>
	/// The handed-out item's intrinsic modifier (e.g. "upgrade_clip_size/modifier_intrinsic_base"),
	/// replaced by one with <see cref="Stats"/> when those are set; empty to leave it as the game has it.
	/// </summary>
	public string Passive { get; set; } = "";
	/// <summary>All the passive's values, in the game's units.</summary>
	public Dictionary<string, float> Stats { get; set; } = new();
	/// <summary>The buff its active use puts on the player, kept on all match, e.g. "upgrade_colossus/modifier_colossus_active"; empty for none.</summary>
	public string Modifier { get; set; } = "";
	/// <summary>0 for both teams, 2 for 隐王, 3 for 源祖.</summary>
	public int Team { get; set; }
	/// <summary>The modifier's values (the item's ability properties), overriding the item's own.</summary>
	public Dictionary<string, float> Values { get; set; } = new();
}
