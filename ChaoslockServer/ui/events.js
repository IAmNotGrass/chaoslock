// The plugin's events, as the app shows them. Ids match the plugin's; titles match its defaults.
// cat only groups and colours them: abilities (brass), items and shop (patina), battlefield (copper).
// rule: whether the event can run for a whole match as a mode's rule — true, "soon" (needs
// plugin work first: one-shot spawns that would have to repeat), or false.
window.ChaosEvents = [
	{ id: "ability_shuffle", title: "技能大乱炖", cat: "ability", rule: "soon", desc: "所有人的技能按槽位随机打乱" },
	{ id: "werewolf", title: "狼人之夜", cat: "ability", rule: false, desc: "大招变成满级的 Silver 狼人变身，持续整个事件" },
	{ id: "goo_ball", title: "魔液滚滚", cat: "ability", rule: false, desc: "大招变成满级的魔液滚球，一直滚到事件结束" },
	{ id: "hotel", title: "欢迎入住", cat: "ability", rule: false, desc: "所有人都被关进 Doorman 的酒店" },
	{ id: "hero_copy", title: "千人一面", cat: "ability", rule: true, desc: "所有人用同一位英雄的技能组" },
	{ id: "lash_kit", title: "鞭笞时刻", cat: "ability", rule: true, desc: "满级 Lash 技能组，除大招外冷却 0.5 秒" },
	{ id: "plants_zombies", title: "植物大战僵尸", cat: "ability", rule: true, desc: "一队僵尸、一队植物，技能冷却固定" },
	{ id: "no_cooldown", title: "技能无限", cat: "ability", rule: true, desc: "技能冷却只有 0.1 秒，增益不会消失" },
	{ id: "rapid_stamina", title: "耐力速回", cat: "ability", rule: true, desc: "耐力恢复速度大幅提升" },
	{ id: "legendary_item", title: "传说降临", cat: "item", rule: true, desc: "每人获得一件随机传说物品" },
	{ id: "enhanced_shop", title: "加强商店", cat: "item", rule: true, desc: "购买的物品全部为加强版" },
	{ id: "corrupted_shop", title: "异化商店", cat: "item", rule: true, desc: "购买的物品全部为异化版" },
	{ id: "duplicate_items", title: "重复购买", cat: "item", rule: true, desc: "打开商店，点击重购窗口里的已有物品再买一件" },
	{ id: "melee_fists", title: "铁拳时刻", cat: "item", rule: true, desc: "全套加强版近战装备，同时被沉默和缴械" },
	{ id: "seraphim_wings", title: "炽天使降临", cat: "item", rule: true, desc: "所有人获得炽天使之翼" },
	{ id: "all_flex_slots", title: "槽位全开", cat: "item", rule: true, desc: "双方弹性槽位全部解锁" },
	{ id: "giants_tiny", title: "巨人国与小人国", cat: "world", rule: true, desc: "一队变成巨人，另一队变成小人" },
	{ id: "shrink", title: "缩小药水", cat: "world", rule: true, desc: "所有人缩小" },
	{ id: "rejuv_stones", title: "复活石雨", cat: "world", rule: "soon", desc: "地图上随机出现 6 个复活石" },
	{ id: "sinners_sacrifice", title: "迷失者狂欢", cat: "world", rule: "soon", desc: "全图 30 个满充能的迷失者抉择" },
	{ id: "rift_troopers", title: "裂隙大军", cat: "world", rule: true, desc: "双方兵线全部变成裂隙兵" },
	{ id: "stealth", title: "隐身对决", cat: "world", rule: true, desc: "所有人隐身，攻击时短暂显形" },
];

window.ChaosCategories = {
	ability: { title: "技能", label: "ABILITIES" },
	item: { title: "物品与商店", label: "ITEMS" },
	world: { title: "战场", label: "BATTLEFIELD" },
};

// Heroes hero_copy can be set to: id, Chinese name (the game's own), English name.
window.ChaosHeroes = [
	["hero_artist", "阿紫", "Violet"],
	["hero_astro", "哈雷黛", "Holliday"],
	["hero_atlas", "亚伯兰", "Abrams"],
	["hero_baba", "婆婆", "Baba"],
	["hero_bebop", "比波普", "Bebop"],
	["hero_bookworm", "佩吉", "Paige"],
	["hero_chessmaster", "所罗门", "Solomon"],
	["hero_chrono", "悖论", "Paradox"],
	["hero_deadpack", "空骨丹尼", "Deadman Danny"],
	["hero_doorman", "门侍", "The Doorman"],
	["hero_drifter", "孤猎", "Drifter"],
	["hero_dynamo", "奇能", "Dynamo"],
	["hero_familiar", "雷姆", "Rem"],
	["hero_fencer", "阿波罗", "Apollo"],
	["hero_forge", "麦金妮", "McGinnis"],
	["hero_frank", "维克多", "Victor"],
	["hero_ghost", "盖斯特夫人", "Lady Geist"],
	["hero_gigawatt", "柒", "Seven"],
	["hero_haze", "岚梦", "Haze"],
	["hero_hornet", "薇妲", "Vindicta"],
	["hero_inferno", "炽焱", "Infernus"],
	["hero_kelvin", "开尔文", "Kelvin"],
	["hero_lash", "劳什", "Lash"],
	["hero_magician", "无双魔术师", "Sinclair"],
	["hero_mirage", "蜃景", "Mirage"],
	["hero_nano", "卡厉可", "Calico"],
	["hero_necro", "格瑞墓", "Graves"],
	["hero_nurse", "亥芮护士", "Nurse Harrow"],
	["hero_orion", "灰爪", "Grey Talon"],
	["hero_priest", "诛邪者", "Venator"],
	["hero_punkgoat", "比利", "Billy"],
	["hero_ratking", "鼠王", "Rat King"],
	["hero_shiv", "希弗", "Shiv"],
	["hero_slork", "海魇", "Fathom"],
	["hero_synth", "口袋", "Pocket"],
	["hero_tengu", "青藤", "Ivy"],
	["hero_trapper", "陷阱师", "Trapper"],
	["hero_unicorn", "赛凌", "Celeste"],
	["hero_vampirebat", "米娜", "Mina"],
	["hero_viper", "蝰邪", "Vyper"],
	["hero_viscous", "魔液", "Viscous"],
	["hero_warden", "沃督", "Warden"],
	["hero_werewolf", "西尔芙", "Silver"],
	["hero_wraith", "灵魅", "Wraith"],
	["hero_wrecker", "破坏王", "Wrecker"],
	["hero_yamato", "大和", "Yamato"],
	["hero_krill", "莫克双雄", "Mo & Krill"],
];

// melee_fists' items, with the game's Chinese names.
window.ChaosMeleeItems = [
	["upgrade_melee_charge", "近战蓄力"],
	["upgrade_crushing_fists", "粉碎重拳"],
	["upgrade_runed_gauntlets", "符文手套"],
	["upgrade_lifestrike_gauntlets", "近战疗法"],
	["upgrade_melee_rebuttal", "对等还击"],
	["upgrade_boxing_glove", "生命打击"],
	["upgrade_acolytes_glove", "大伤元气"],
	["upgrade_spirit_snatch", "元灵收割"],
];

// Settings of rules that have some (a mode's params), and their defaults (the plugin's).
window.ChaosRuleParams = {
	melee_fists: { items: window.ChaosMeleeItems.map(i => i[0]), enhanced: true, silence: true, disarm: true },
	plants_zombies: { zombie: 10, turret: 0.5, wall: 2 },
	lash_kit: { cooldown: 0.5 },
	hero_copy: { hero: "" },
	stealth: { reveal: 1.5 },
};

// Where the game keeps the pictures the UI shows (inside game/citadel/pak01_dir.vpk), from the
// game's own data: items' m_strShopIconLarge, heroes' m_strIconImageSmall. The app reads them from
// the player's Deadlock install at run time (game-image/<path>); none ship with Chaoslock.
window.ChaosGameImages = {
	upgrade_melee_charge: "panorama/images/items/weapon/melee_charge_psd.vtex_c",
	upgrade_crushing_fists: "panorama/images/items/weapon/crushing_fists_psd.vtex_c",
	upgrade_runed_gauntlets: "panorama/images/items/brawl/runed_gauntlets_psd.vtex_c",
	upgrade_lifestrike_gauntlets: "panorama/images/items/vitality/melee_lifesteal_psd.vtex_c",
	upgrade_melee_rebuttal: "panorama/images/items/vitality/rebuttal_psd.vtex_c",
	upgrade_boxing_glove: "panorama/images/items/vitality/lifestrike_psd.vtex_c",
	upgrade_acolytes_glove: "panorama/images/items/spirit/spirit_strike_psd.vtex_c",
	upgrade_spirit_snatch: "panorama/images/items/spirit/spirit_snatch_psd.vtex_c",
	// The shop's mark on an enhanced item (CitadelModIcon's #Enhanced).
	enhanced_arrow: "panorama/images/shop/enhanced_arrow_png.vtex_c",
	hero_artist: "panorama/images/heroes/artist_sm_psd.vtex_c",
	hero_astro: "panorama/images/heroes/astro_sm_psd.vtex_c",
	hero_atlas: "panorama/images/heroes/bull_sm_psd.vtex_c",
	hero_baba: "panorama/images/heroes/baba_sm_psd.vtex_c",
	hero_bebop: "panorama/images/heroes/bebop_sm_psd.vtex_c",
	hero_bookworm: "panorama/images/heroes/bookworm_sm_psd.vtex_c",
	hero_chessmaster: "panorama/images/heroes/chessmaster_sm_psd.vtex_c",
	hero_chrono: "panorama/images/heroes/chrono_sm_psd.vtex_c",
	hero_deadpack: "panorama/images/heroes/deadpack_sm_psd.vtex_c",
	hero_doorman: "panorama/images/heroes/doorman_sm_psd.vtex_c",
	hero_drifter: "panorama/images/heroes/drifter_sm_psd.vtex_c",
	hero_dynamo: "panorama/images/heroes/sumo_sm_psd.vtex_c",
	hero_familiar: "panorama/images/heroes/familiar_sm_psd.vtex_c",
	hero_fencer: "panorama/images/heroes/fencer_sm_psd.vtex_c",
	hero_forge: "panorama/images/heroes/engineer_sm_psd.vtex_c",
	hero_frank: "panorama/images/heroes/frank_sm_psd.vtex_c",
	hero_ghost: "panorama/images/heroes/spectre_sm_psd.vtex_c",
	hero_gigawatt: "panorama/images/heroes/gigawatt_sm_psd.vtex_c",
	hero_haze: "panorama/images/heroes/haze_sm_psd.vtex_c",
	hero_hornet: "panorama/images/heroes/hornet_sm_png.vtex_c",
	hero_inferno: "panorama/images/heroes/inferno_sm_psd.vtex_c",
	hero_kelvin: "panorama/images/heroes/kelvin_sm_psd.vtex_c",
	hero_lash: "panorama/images/heroes/lash_sm_psd.vtex_c",
	hero_magician: "panorama/images/heroes/magician_sm_psd.vtex_c",
	hero_mirage: "panorama/images/heroes/mirage_sm_psd.vtex_c",
	hero_nano: "panorama/images/heroes/nano_sm_psd.vtex_c",
	hero_necro: "panorama/images/heroes/necro_sm_psd.vtex_c",
	hero_nurse: "panorama/images/heroes/nurse_sm_psd.vtex_c",
	hero_orion: "panorama/images/heroes/archer_sm_psd.vtex_c",
	hero_priest: "panorama/images/heroes/priest_sm_psd.vtex_c",
	hero_punkgoat: "panorama/images/heroes/punkgoat_sm_psd.vtex_c",
	hero_ratking: "panorama/images/heroes/ratking_sm_psd.vtex_c",
	hero_shiv: "panorama/images/heroes/shiv_sm_psd.vtex_c",
	hero_slork: "panorama/images/heroes/slork_sm_psd.vtex_c",
	hero_synth: "panorama/images/heroes/synth_sm_psd.vtex_c",
	hero_tengu: "panorama/images/heroes/tengu_sm_psd.vtex_c",
	hero_trapper: "panorama/images/heroes/trapper_sm_psd.vtex_c",
	hero_unicorn: "panorama/images/heroes/unicorn_sm_psd.vtex_c",
	hero_vampirebat: "panorama/images/heroes/vampirebat_sm_psd.vtex_c",
	hero_viper: "panorama/images/heroes/kali_sm_psd.vtex_c",
	hero_viscous: "panorama/images/heroes/viscous_sm_psd.vtex_c",
	hero_warden: "panorama/images/heroes/warden_sm_psd.vtex_c",
	hero_werewolf: "panorama/images/heroes/werewolf_sm_psd.vtex_c",
	hero_wraith: "panorama/images/heroes/wraith_sm_psd.vtex_c",
	hero_wrecker: "panorama/images/heroes/wrecker_sm_psd.vtex_c",
	hero_yamato: "panorama/images/heroes/yamato_sm_psd.vtex_c",
	hero_krill: "panorama/images/heroes/digger_sm_psd.vtex_c",
};

// Events that can't run together (the plugin's own conflict table).
window.ChaosConflicts = [
	["enhanced_shop", "corrupted_shop"],
	["ability_shuffle", "werewolf", "goo_ball", "hotel", "hero_copy", "plants_zombies", "lash_kit"],
	["shrink", "giants_tiny"],
	["melee_fists", "duplicate_items"],
	["melee_fists", "legendary_item", "seraphim_wings", "stealth"],
	["no_cooldown", "werewolf", "goo_ball"],
];

// Modes that ship with the app. A mode: rules that hold all match, the random event cycle,
// bonus events on boss kills, and match settings. A new custom mode starts from ChaosNewMode
// (nothing on: a normal match) or as a copy of another mode.
(() => {
	const pool = {};
	for (const e of window.ChaosEvents) pool[e.id] = { enabled: true, weight: 10 };
	const mode = (id, title, desc, rules, random) => ({
		id, title, desc, builtIn: true, rules,
		random: { on: random, interval: 90, first: 120, boost: 3, pool: structuredClone(pool) },
		params: structuredClone(window.ChaosRuleParams),
		bonus: { on: random, duration: 180 },
		match: { warmup: 45, lockHeroes: true, intro: true, duplicateHeroes: false },
	});
	window.ChaosNewMode = (id, title) => ({ ...mode(id, title, "", [], false), builtIn: false });
	window.ChaosBuiltinModes = [
		mode("chaos", "随机事件", "正常对局，每 90 秒随机一个事件，打倒 Boss 还会触发额外事件。", [], true),
		mode("enhanced", "加强商店", "整局买到的都是加强版物品，其余和正常对局一样。", ["enhanced_shop"], false),
		mode("corrupted", "异化商店", "整局买到的 T3、T4 物品都是异化版，强力但有代价。", ["corrupted_shop"], false),
		mode("firepower", "火力全开", "技能几乎没有冷却，耐力飞快恢复，弹性槽位全开。", ["no_cooldown", "rapid_stamina", "all_flex_slots"], false),
		mode("fists", "铁拳", "只能用拳头：全套近战装备，沉默加缴械。", ["melee_fists"], false),
		mode("pvz", "植物大战僵尸", "一队当僵尸、一队当植物，整局对抗。", ["plants_zombies"], false),
		mode("lash", "全员 Lash", "所有人都是满级 Lash 技能组，小技能冷却极短。", ["lash_kit"], false),
		mode("copy", "千人一面", "所有人用同一位英雄的技能组，默认每次随机。", ["hero_copy"], false),
		mode("giants", "巨人与小人", "一队巨人一队小人，整局不变。", ["giants_tiny"], false),
		mode("stealth", "隐身对决", "所有人隐身，开火时才会短暂显形。", ["stealth"], false),
	];
})();
