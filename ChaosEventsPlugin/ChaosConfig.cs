using DeadworksManaged.Api;

namespace ChaosEventsPlugin;

public class EventSettings {
	public bool Enabled { get; set; } = true;
	/// <summary>Relative chance of being picked. 0 disables the event.</summary>
	public int Weight { get; set; } = 10;
	public string Title { get; set; } = "";
	public string Description { get; set; } = "";
}

public class ChaosConfig : IConfig {
	public int ConfigVersion { get; set; } = 1;

	// ── Scheduling ─────────────────────────────────────────────
	/// <summary>Start the event cycle automatically when the match enters GameInProgress.</summary>
	public bool AutoStart { get; set; } = true;
	/// <summary>Seconds after the match starts before the first event.</summary>
	public int FirstEventDelaySeconds { get; set; } = 120;
	/// <summary>Seconds between events. Each event lasts until the next one replaces it.</summary>
	public int IntervalSeconds { get; set; } = 180;
	/// <summary>Seconds of "event incoming" warning before each event. 0 disables the warning.</summary>
	public int WarningSeconds { get; set; } = 10;
	/// <summary>Never pick the same event twice in a row (when more than one is enabled).</summary>
	public bool AvoidRepeat { get; set; } = true;

	// ── Presentation ───────────────────────────────────────────
	/// <summary>Title of the center-screen warning and end notices (the name is historical; nothing goes to chat).</summary>
	public string ChatPrefix { get; set; } = "[随机事件]";
	public string WarningText { get; set; } = "随机事件将在 {seconds} 秒后降临!";
	public string EndText { get; set; } = "事件「{title}」结束";
	public string AnnounceSound { get; set; } = "Mystical.Piano.AOE.Warning";
	/// <summary>Announcement title for the timed event. {title} is the event's title.</summary>
	public string EventTitleFormat { get; set; } = "{title}";
	/// <summary>Announcement title for a bonus event. {reason} is what died, {title} the event.</summary>
	public string BonusTitleFormat { get; set; } = "{reason}被击倒！额外事件：{title}";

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
	/// <summary>Carry ability points spent during the shuffle back to the original abilities (and vice versa).</summary>
	public bool ShuffleKeepUpgrades { get; set; } = true;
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
	public Dictionary<string, string> LegendaryItems { get; set; } = new() {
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
		["upgrade_eldritch_shot"]        = "Haunting Shot",
	};
	/// <summary>Give the enhanced version of the legendary item.</summary>
	public bool LegendaryEnhanced { get; set; } = false;
	/// <summary>Let players keep the item after the event ends instead of taking it back.</summary>
	public bool LegendaryKeepAfterEvent { get; set; } = false;

	// werewolf
	/// <summary>Werewolf form crashes the server on heroes other than Silver; it only runs when this is set.</summary>
	public bool WerewolfExperimental { get; set; } = false;
	/// <summary>Modifier applied to everyone. Silver's ultimate form.</summary>
	public string WerewolfModifier { get; set; } = "ability_werewolf_transformation/werewolf";

	// shrink
	public float ShrinkScale { get; set; } = 0.5f;

	// no_cooldown
	/// <summary>
	/// "cap": the game's citadel_ability_cooldown_max caps every cooldown (default, cheap).
	/// "reset": the plugin resets ability cooldowns every tick, for if the cap needs sv_cheats.
	/// </summary>
	public string NoCooldownMode { get; set; } = "cap";
	/// <summary>Longest any cooldown may be during the event, in "cap" mode.</summary>
	public float NoCooldownCapSeconds { get; set; } = 0.1f;
	/// <summary>"reset" mode: also reset active items (Unstable Concoction, Refresher, ...), not just abilities.</summary>
	public bool NoCooldownIncludeItems { get; set; } = false;

	// rapid_stamina
	/// <summary>Seconds for stamina to go from empty to full.</summary>
	public float StaminaRefillSeconds { get; set; } = 1.5f;

	// stealth
	/// <summary>How long attacking keeps a player visible.</summary>
	public float StealthRevealSeconds { get; set; } = 1.5f;

	// seraphim_wings / melee_fists
	public List<string> SeraphimItems { get; set; } = new() { "upgrade_icarus_wings" };
	public List<string> MeleeItems { get; set; } = new() { "upgrade_crushing_fists", "upgrade_runed_gauntlets" };

	// rift_troopers
	public float RiftHealthMult { get; set; } = 2f;
	public float RiftDamageMult { get; set; } = 1.5f;
	public float RiftScale { get; set; } = 1.3f;

	// rejuv_stones
	public int RejuvCount { get; set; } = 6;
	/// <summary>Minimum distance between two stones, in game units (the map is roughly 20000 across).</summary>
	public float RejuvMinSpacing { get; set; } = 2500f;
	/// <summary>Lift above the navmesh point so the pickup doesn't spawn inside the floor.</summary>
	public float RejuvHeightOffset { get; set; } = 32f;
	/// <summary>Remove stones nobody picked up when the event ends.</summary>
	public bool RejuvRemoveOnEnd { get; set; } = true;
	public string RejuvEntity { get; set; } = "citadel_item_pickup_rejuv";

	public EventSettings GetEvent(string id, EventSettings fallback) =>
		Events.TryGetValue(id, out var s) ? s : fallback;

	public static Dictionary<string, EventSettings> DefaultEvents() => new() {
		["ability_shuffle"] = new() { Title = "技能大乱炖", Description = "所有人的技能被随机打乱!" },
		["legendary_item"] = new() { Title = "传说降临", Description = "每人获得一件随机传说物品!" },
		["werewolf"] = new() { Enabled = false, Title = "狼人之夜", Description = "所有人化身狼人!" },
		["shrink"] = new() { Title = "缩小药水", Description = "所有人缩小了!" },
		["enhanced_shop"] = new() { Title = "黄金商店", Description = "本轮购买的物品全部为加强版!" },
		["corrupted_shop"] = new() { Title = "异化商店", Description = "本轮购买的物品全部为异化版!" },
		["rejuv_stones"] = new() { Title = "复活石雨", Description = "地图上随机出现了 6 个复活石!" },
		["no_cooldown"] = new() { Title = "技能无限", Description = "技能没有冷却，增益也不会消失!" },
		["rift_troopers"] = new() { Title = "裂隙大军", Description = "双方兵线全部变成裂隙兵!" },
		["rapid_stamina"] = new() { Title = "耐力速回", Description = "耐力恢复速度大幅提升!" },
		["stealth"] = new() { Title = "隐身对决", Description = "所有人隐身，攻击时会短暂显形!" },
		["seraphim_wings"] = new() { Title = "炽天使降临", Description = "所有人获得炽天使之翼!" },
		["melee_fists"] = new() { Title = "铁拳时刻", Description = "所有人获得粉碎重拳和符文拳套!" },
		["all_flex_slots"] = new() { Title = "槽位全开", Description = "双方弹性槽位全部解锁，直到本局结束!" },
		["friendly_fire"] = new() { Title = "背刺时刻", Description = "队友伤害已开启，小心身边的人!" },
	};

	// ── Diagnostics ────────────────────────────────────────────
	/// <summary>Log shop traffic (see PurchaseProbe). Same as running chaos_debug on.</summary>
	public bool DebugPurchases { get; set; } = false;

	public void Validate() {
		// Before 0.5 the default listed Haunting Scream under Haunting Shot's name.
		if (LegendaryItems.Remove("upgrade_haunting_scream", out var label) && label == "Haunting Shot")
			LegendaryItems.TryAdd("upgrade_eldritch_shot", label);
		else if (label != null)
			LegendaryItems["upgrade_haunting_scream"] = label;

		if (FirstEventDelaySeconds < 1) FirstEventDelaySeconds = 1;
		if (IntervalSeconds < 10) IntervalSeconds = 10;
		if (WarningSeconds < 0) WarningSeconds = 0;
		if (WarningSeconds >= IntervalSeconds) WarningSeconds = IntervalSeconds / 2;
		if (WarningSeconds >= FirstEventDelaySeconds) WarningSeconds = Math.Max(0, FirstEventDelaySeconds - 1);
		if (ShrinkScale <= 0.05f) ShrinkScale = 0.05f;
		if (RejuvCount < 1) RejuvCount = 1;
		if (BonusDurationSeconds < 10) BonusDurationSeconds = 10;
		if (StaminaRefillSeconds < 0.05f) StaminaRefillSeconds = 0.05f;
		if (NoCooldownCapSeconds < 0.01f) NoCooldownCapSeconds = 0.01f;
		if (StealthRevealSeconds < 0) StealthRevealSeconds = 0;
		if (RiftHealthMult <= 0) RiftHealthMult = 1;
		if (RiftDamageMult < 0) RiftDamageMult = 1;
		if (RiftScale <= 0.05f) RiftScale = 1;
		if (RejuvMinSpacing < 0) RejuvMinSpacing = 0;
		foreach (var e in Events.Values)
			if (e.Weight < 0) e.Weight = 0;
	}
}
