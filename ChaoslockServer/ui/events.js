const tx = globalThis.window?.ChaosLang?.text ?? ((s, ...args) => typeof s === "string" ? s : String.raw({ raw: s }, ...args));
// The plugin's events, as the app shows them. Ids match the plugin's; titles match its defaults.
// cat only groups and colours them: abilities (brass), items and shop (patina), battlefield (copper).
// rule: whether the event can run for a whole match as a mode's rule — true, "soon" (needs
// plugin work first: one-shot spawns that would have to repeat), or false.
window.ChaosEvents = [
	{ id: "ability_shuffle", title: tx("技能大乱炖"), cat: "ability", rule: "soon", desc: tx("所有人的技能按槽位随机打乱") },
	{ id: "werewolf", title: tx("狼人之夜"), cat: "ability", rule: false, desc: tx("大招变成满级的 Silver 狼人变身，持续整个事件") },
	{ id: "goo_ball", title: tx("魔液滚滚"), cat: "ability", rule: false, desc: tx("大招变成满级的魔液滚球，一直滚到事件结束") },
	{ id: "hotel", title: tx("欢迎入住"), cat: "ability", rule: false, desc: tx("所有人都被关进 Doorman 的酒店") },
	{ id: "hero_copy", title: tx("千人一面"), cat: "ability", rule: true, desc: tx("所有人用同一位英雄的技能组") },
	{ id: "lash_kit", title: tx("鞭笞时刻"), cat: "ability", rule: true, desc: tx("满级 Lash 技能组，除大招外冷却 0.5 秒") },
	{ id: "plants_zombies", title: tx("植物大战僵尸"), cat: "ability", rule: true, desc: tx("一队僵尸、一队植物，技能冷却固定") },
	{ id: "no_cooldown", title: tx("技能无限"), cat: "ability", rule: true, desc: tx("普通主动技能冷却 0.1 秒，变身和防御强化持续到事件结束，部分效果跨事件保留") },
	{ id: "rapid_stamina", title: tx("耐力速回"), cat: "ability", rule: true, desc: tx("耐力恢复速度大幅提升") },
	{ id: "legendary_item", title: tx("传说降临"), cat: "item", rule: true, desc: tx("每人获得一件随机传说物品") },
	{ id: "enhanced_shop", title: tx("加强商店"), cat: "item", rule: true, desc: tx("购买的物品全部为加强版") },
	{ id: "corrupted_shop", title: tx("异化商店"), cat: "item", rule: true, desc: tx("购买的物品全部为异化版") },
	{ id: "duplicate_items", title: tx("重复购买"), cat: "item", rule: true, desc: tx("在商店或己方泉水，右键已有商品再买一件，左键出售") },
	{ id: "melee_fists", title: tx("铁拳时刻"), cat: "item", rule: true, desc: tx("全套加强版近战装备，同时被沉默和缴械") },
	{ id: "seraphim_wings", title: tx("炽天使降临"), cat: "item", rule: true, desc: tx("所有人获得炽天使之翼") },
	{ id: "all_flex_slots", title: tx("槽位全开"), cat: "item", rule: true, desc: tx("双方弹性槽位全部解锁") },
	{ id: "giants_tiny", title: tx("巨人国与小人国"), cat: "world", rule: true, desc: tx("一队变成巨人，另一队变成小人") },
	{ id: "shrink", title: tx("缩小药水"), cat: "world", rule: true, desc: tx("所有人缩小") },
	{ id: "rejuv_stones", title: tx("复活石雨"), cat: "world", rule: "soon", desc: tx("地图上随机出现 6 个复活石") },
	{ id: "sinners_sacrifice", title: tx("迷失者狂欢"), cat: "world", rule: "soon", desc: tx("全图生成 30 个满充能的迷失者抉择，未打碎的留到本局结束") },
	{ id: "rift_troopers", title: tx("裂隙大军"), cat: "world", rule: true, desc: tx("双方兵线全部变成裂隙兵") },
	{ id: "stealth", title: tx("隐身对决"), cat: "world", rule: true, desc: tx("暗影突袭，无显隐距离，隐身近战吸取双抗") },
];

window.ChaosCategories = {
	ability: { title: tx("技能"), label: "ABILITIES" },
	item: { title: tx("物品与商店"), label: "ITEMS" },
	world: { title: tx("战场"), label: "BATTLEFIELD" },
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
	legendary_item: { count: 1, enhanced: false },
	melee_fists: { items: window.ChaosMeleeItems.map(i => i[0]), enhanced: true, silence: true, disarm: true },
	plants_zombies: { zombie: 10, turret: 0.5, wall: 2 },
	lash_kit: { cooldown: 0.5 },
	// hero: everyone's hero ("" random each time); slots: per ability slot, another hero whose
	// ability in that slot is given instead ("" follows the hero).
	hero_copy: { hero: "", slots: ["", "", "", ""], cooldowns: [0, 0, 0, 0] },
	shrink: { scale: 0.5 },
	stealth: { reveal: 1.5 },
	// The items' own values for the two sides (the plugin's GiantValues / TinyValues); Colossus's
	// passive stats are given only above 0.
	giants_tiny: {
		giant: { BuffBulletResist: 45, BuffTechResist: 45, BonusMeleeDamagePercent: 30, ModelScaleGrowth: 1.4, SlowPercent: 0, GroundDashReductionPercent: 0, BonusBaseHealth: 0, BaseAttackDamagePercent: 0 },
		tiny: { BonusMoveSpeed: 7, BonusFireRate: 40, ModelScaleGrowth: 0.35 },
	},
};

// The items giants_tiny is made of, with the game's own numbers to show beside the
// mode's (scripts/abilities.vdata: m_mapAbilityProperties; enhanced = the item's first
// m_vecAbilityUpgrades). values: [setting, label, unit, game, enhanced, step, min, max]; extras: the
// item's other effects the host can give or leave out (same shape); toggles: [setting, text] given or
// not; fixed: what can't be separated from the effect; active: the item's own use, not used here.
window.ChaosEffectItems = {
	upgrade_colossus: {
		name: "巨人",
		values: [
			["BuffBulletResist", "子弹抗性", "%", 35, 45, 1, 0, 90],
			["BuffTechResist", "元灵抗性", "%", 35, 45, 1, 0, 90],
			["BonusMeleeDamagePercent", "近战伤害", "%", 30, 30, 5, 0, 300],
			["ModelScaleGrowth", "体型", "×", 1.2, 1.4, 0.05, 1, 3],
			["SlowPercent", "14 米内敌人移速降低", "%", 24, 24, 1, 0, 90],
			["GroundDashReductionPercent", "14 米内敌人冲刺距离", "%", -22, -22, 1, -90, 0],
		],
		extras: [
			["BonusBaseHealth", "基础生命值", "%", 25, 40, 5, 5, 300],
			["BaseAttackDamagePercent", "武器伤害", "%", 15, 15, 5, 5, 200],
		],
		active: ["主动使用，持续 7 秒，冷却 37 秒（加强版 30 秒）"],
	},
	upgrade_shrink_ray: {
		name: "缩小射线",
		values: [
			["BonusMoveSpeed", "移动速度", "米/秒", 5, 7, 0.5, 0, 20],
			["BonusFireRate", "射速", "%", 20, 40, 5, 0, 200],
			["ModelScaleGrowth", "体型", "×", 0.5, 0.35, 0.05, 0.1, 1],
		],
		active: ["对自己或 40 米内的队友使用，持续 60 秒，冷却 30 秒（加强版 15 秒）"],
	},

};

// Where the game keeps the pictures the UI shows (inside game/citadel/pak01_dir.vpk), from the
// game's own data: items' m_strShopIconLarge, heroes' m_strIconImageSmall. The app reads them from
// the player's Deadlock install at run time (game-image/<path>); none ship with Chaoslock.
window.ChaosGameImages = {
	patron_amber: "panorama/images/npcs/patron_hiddenking_psd.vtex_c",
	patron_sapphire: "panorama/images/npcs/patron_archmother_psd.vtex_c",
	upgrade_melee_charge: "panorama/images/items/weapon/melee_charge_psd.vtex_c",
	upgrade_crushing_fists: "panorama/images/items/weapon/crushing_fists_psd.vtex_c",
	upgrade_runed_gauntlets: "panorama/images/items/brawl/runed_gauntlets_psd.vtex_c",
	upgrade_lifestrike_gauntlets: "panorama/images/items/vitality/melee_lifesteal_psd.vtex_c",
	upgrade_melee_rebuttal: "panorama/images/items/vitality/rebuttal_psd.vtex_c",
	upgrade_boxing_glove: "panorama/images/items/vitality/lifestrike_psd.vtex_c",
	upgrade_acolytes_glove: "panorama/images/items/spirit/spirit_strike_psd.vtex_c",
	upgrade_spirit_snatch: "panorama/images/items/spirit/spirit_snatch_psd.vtex_c",
	upgrade_colossus: "panorama/images/items/vitality/colossus_psd.vtex_c",
	upgrade_shrink_ray: "panorama/images/items/brawl/shrink_ray_psd.vtex_c",
	// The shop's mark on an enhanced item (CitadelModIcon's #Enhanced).
	enhanced_arrow: "panorama/images/shop/enhanced_arrow_png.vtex_c",
	// ... and its frame round a corrupted item.
	corrupted_frame: "panorama/images/shop/corrupted_items/item_frame_corrupted_psd.vtex_c",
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

// Each hero's abilities in slots 1-3 and the ultimate (the plugin's HeroKits.cs), and each ability's
// Chinese name and icon, from the game's data: generated by tools/ability-table.py.
window.ChaosHeroKits = {
	hero_artist: ["ability_artist_homingbrush", "ability_artist_rollingprojectile", "ability_artist_tether", "ability_artist_bamboogrove"],
	hero_astro: ["ability_explosive_barrel", "ability_bounce_pad", "ability_crackshot", "ability_gravity_lasso"],
	hero_atlas: ["citadel_ability_bull_heal", "citadel_ability_bull_charge", "citadel_ability_passive_beefy", "citadel_ability_bull_leap"],
	hero_baba: ["ability_baba_bubbling_brew", "ability_baba_bench_run", "ability_baba_hexing_brew", "ability_baba_ultimate_2"],
	hero_bebop: ["citadel_ability_uppercut", "citadel_ability_sticky_bomb", "citadel_ability_hook", "citadel_ability_bebop_laser_beam"],
	hero_bookworm: ["ability_bookworm_dragonfire", "ability_bookworm_knightbarrier", "ability_bookworm_aoemagic", "ability_bookworm_knightcharge"],
	hero_chessmaster: ["ability_chessmaster_throwbishop", "ability_chessmaster_knightbuff", "ability_chessmaster_forkpiece", "ability_chessmaster_queen"],
	hero_chrono: ["citadel_ability_chrono_pulse_grenade", "citadel_ability_chrono_time_wall", "citadel_ability_chrono_kinetic_carbine", "citadel_ability_chrono_swap"],
	hero_deadpack: ["ability_deadpack_chargeblast", "ability_deadpack_rocketeer", "ability_deadpack_flamethrower", "ability_deadpack_ultimate"],
	hero_doorman: ["ability_doorman_bomb", "ability_doorman_doorway", "ability_doorman_luggage_cart", "ability_doorman_hotel"],
	hero_drifter: ["drifter_blood_blast", "drifter_shadow_mark", "ability_drifter_hunger", "drifter_darkness"],
	hero_dynamo: ["citadel_ability_stomp", "citadel_ability_void_sphere", "citadel_ability_nikuman", "citadel_ability_self_vacuum"],
	hero_familiar: ["ability_familiar_ability02", "ability_familiar_attach", "ability_familiar_helpinghands", "ability_familiar_ability01"],
	hero_fencer: ["ability_fencer_throwblade", "ability_fencer_riposte", "ability_fencer_lunge", "ability_fencer_ultimate"],
	hero_forge: ["citadel_ability_shieldedsentry", "citadel_ability_mobile_resupply", "citadel_ability_fissure_wall", "citadel_ability_rocket_barrage"],
	hero_frank: ["ability_frank_shocktarget2", "ability_frank_selfzap", "ability_frank_painaura", "ability_frank_revive"],
	hero_ghost: ["ability_blood_bomb", "ability_life_drain", "ability_blood_shards", "ability_health_swap"],
	hero_gigawatt: ["citadel_ability_lightning_ball", "citadel_ability_static_charge", "ability_power_surge", "citadel_ability_storm_cloud"],
	hero_haze: ["ability_sleep_dagger", "ability_smoke_bomb", "ability_stacking_damage", "ability_bullet_flurry"],
	hero_hornet: ["citadel_ability_hornet_chain", "citadel_ability_hornet_leap", "citadel_ability_hornet_sting", "citadel_ability_hornet_snipe"],
	hero_inferno: ["ability_incendiary_projectile", "ability_flame_dash", "ability_afterburn", "ability_fire_bomb"],
	hero_kelvin: ["ability_ice_grenade", "ability_icepath", "ability_icebeam", "ability_ice_dome"],
	hero_lash: ["citadel_ability_lash_down_strike", "citadel_ability_lash", "ability_lash_flog", "citadel_ability_lash_ultimate"],
	hero_magician: ["ability_magician_magicbolt", "ability_magician_cloneturret", "ability_magician_animalhexarea", "ability_magician_copyult"],
	hero_mirage: ["mirage_fire_beetles", "mirage_tornado", "mirage_sand_phantom", "mirage_teleport"],
	hero_nano: ["ability_nano_clustergrenade", "ability_nano_dash", "ability_nano_catform", "ability_nano_shadow_pulse"],
	hero_necro: ["ability_necro_hauntingskull", "ability_necro_zombiewall", "ability_necro_fear", "ability_necro_gravestone"],
	hero_nurse: ["ability_nurse_leech_therapy", "ability_nurse_adrenaline_rush", "ability_nurse_healing_needles", "ability_nurse_fear"],
	hero_orion: ["ability_charged_shot", "ability_power_jump", "ability_immobilize_trap", "ability_guided_arrow"],
	hero_priest: ["ability_priest_flashbang", "ability_priest_knockback", "ability_priest_beartrap", "ability_priest_weaponswap"],
	hero_punkgoat: ["ability_punkgoat_ult", "ability_punkgoat_goatflip", "ability_punkgoat_blasted", "ability_punkgoat_tether"],
	hero_ratking: ["ability_ratking_scrap_grenade", "ability_ratking_ratnibble", "ability_ratking_ratarmor", "ability_ratking_standard_bearer"],
	hero_shiv: ["citadel_ability_shiv_dagger", "citadel_ability_shiv_dash", "citadel_ability_shiv_defer_damage", "citadel_ability_shiv_killing_blow"],
	hero_slork: ["fathom_scalding_spray", "fathom_breach", "fathom_reefdweller_harpoon", "fathom_lurkers_ambush"],
	hero_synth: ["synth_barrage", "synth_plasma_flux", "synth_pulse", "synth_affliction"],
	hero_tengu: ["citadel_ability_tengu_urn", "citadel_ability_tangotether", "citadel_ability_tengu_stone_form", "citadel_ability_tengu_airlift"],
	hero_trapper: ["ability_trapper_poisonjar", "ability_trapper_webwall", "ability_trapper_spidershield", "ability_trapper_spiderwave"],
	hero_unicorn: ["ability_unicorn_radiantblast", "ability_unicorn_prismaticguard", "ability_unicorn_luminousstrike", "ability_unicorn_dazzlingorb"],
	hero_vampirebat: ["ability_vampirebat_steallife", "ability_vampirebat_batblink", "ability_vampirebat_lovebites", "ability_vampirebat_batswarm"],
	hero_viper: ["ability_viper_debuffdagger", "ability_viper_venom", "ability_viper_snakedash", "ability_viper_petrifybola"],
	hero_viscous: ["viscous_goo_grenade", "viscous_restorative_goo", "viscous_telepunch", "viscous_goo_bowling_ball"],
	hero_warden: ["ability_warden_crowd_control", "ability_warden_high_alert", "ability_warden_lock_down", "ability_warden_riot_protocol"],
	hero_werewolf: ["ability_werewolf_unloadgun", "ability_werewolf_kickflip", "ability_werewolf_netshot", "ability_werewolf_transformation"],
	hero_wraith: ["citadel_ability_card_toss", "citadel_ability_projectmind", "citadel_ability_wraith_rapidfire", "citadel_ability_psychic_lift"],
	hero_wrecker: ["citadel_ability_wrecker_bouldergrenade", "ability_wrecker_salvage", "ability_scrap_blast", "citadel_ability_wrecker_garbage_suck"],
	hero_yamato: ["citadel_ability_power_slash", "citadel_ability_flying_strike", "citadel_ability_healing_slash", "citadel_ability_infinity_slash"],
	hero_krill: ["ability_intimidate", "ability_burrow", "ability_throw_sand", "ability_ult_combo"],
};
window.ChaosAbilities = {
	ability_artist_homingbrush: ["浓墨重彩", "panorama/images/hud/abilities/artist/artist_livingink_psd.vtex_c", 22],
	ability_artist_rollingprojectile: ["行云流水", "panorama/images/hud/abilities/artist/artist_brush_psd.vtex_c", 23],
	ability_artist_tether: ["静物", "panorama/images/hud/abilities/artist/artist_portrait_psd.vtex_c", 35],
	ability_artist_bamboogrove: ["点墨成境", "panorama/images/hud/abilities/artist/artist_landscape_psd.vtex_c", 180],
	ability_explosive_barrel: ["火药桶", "panorama/images/hud/abilities/astro/holliday_powder_keg_psd.vtex_c", 28],
	ability_bounce_pad: ["弹跳垫", "panorama/images/hud/abilities/astro/holliday_bounce_pad_psd.vtex_c", 41],
	ability_crackshot: ["神枪手", "panorama/images/hud/abilities/astro/holliday_crackshot_psd.vtex_c", 20],
	ability_gravity_lasso: ["元灵套索", "panorama/images/hud/abilities/astro/holliday_spirit_lasso_psd.vtex_c", 130],
	citadel_ability_bull_heal: ["生命汲取", "panorama/images/hud/abilities/bull_drain_psd.vtex_c", 42],
	citadel_ability_bull_charge: ["冲锋陷阵", "panorama/images/hud/abilities/bull_charge_psd.vtex_c", 33],
	citadel_ability_passive_beefy: ["顽胄韧甲", "panorama/images/hud/abilities/bull_beef_psd.vtex_c", 0],
	citadel_ability_bull_leap: ["撼天动地", "panorama/images/hud/abilities/bull_jump_psd.vtex_c", 215],
	ability_baba_bubbling_brew: ["丝液", "panorama/images/hud/abilities/baba/threadsap_psd.vtex_c", 26],
	ability_baba_bench_run: ["长腿老妪", "panorama/images/hud/abilities/baba/strafing_run_psd.vtex_c", 30],
	ability_baba_hexing_brew: ["婆婆泡茶", "panorama/images/hud/abilities/baba/teapot_brew_psd.vtex_c", 28],
	ability_baba_ultimate_2: ["喂鸟", "panorama/images/hud/abilities/baba/pigeon_launcher_psd.vtex_c", 150],
	citadel_ability_uppercut: ["爆炸勾拳", "panorama/images/hud/abilities/bebop/bebop_uppercut_psd.vtex_c", 22],
	citadel_ability_sticky_bomb: ["粘性炸弹", "panorama/images/hud/abilities/bebop/bebop_sticky_bomb_psd.vtex_c", 18],
	citadel_ability_hook: ["抓钩臂", "panorama/images/hud/abilities/bebop/bebop_hook_psd.vtex_c", 23],
	citadel_ability_bebop_laser_beam: ["超级光束", "panorama/images/hud/abilities/bebop/bebop_hyper_beam_psd.vtex_c", 120],
	ability_bookworm_dragonfire: ["书龙", "panorama/images/hud/abilities/bookworm/bookworm_dragon_psd.vtex_c", 33],
	ability_bookworm_knightbarrier: ["主角护体", "panorama/images/hud/abilities/bookworm/bookworm_defendandfight_psd.vtex_c", 28],
	ability_bookworm_aoemagic: ["迷人读物", "panorama/images/hud/abilities/bookworm/bookworm_blindinglight_psd.vtex_c", 30],
	ability_bookworm_knightcharge: ["集结冲锋", "panorama/images/hud/abilities/bookworm/bookworm_charge_psd.vtex_c", 210],
	ability_chessmaster_throwbishop: ["摆放象", "panorama/images/hud/abilities/chess/chessmaster_bishop_psd.vtex_c", 12],
	ability_chessmaster_knightbuff: ["王翼马", "panorama/images/hud/abilities/chess/chessmaster_knight_psd.vtex_c", 25],
	ability_chessmaster_forkpiece: ["车阵", "panorama/images/hud/abilities/chess/chessmaster_rook_psd.vtex_c", 33],
	ability_chessmaster_queen: ["出后", "panorama/images/hud/abilities/chess/chessmaster_queen_psd.vtex_c", 240],
	citadel_ability_chrono_pulse_grenade: ["脉冲手雷", "panorama/images/hud/abilities/chrono/chrono_time_bomb_psd.vtex_c", 32],
	citadel_ability_chrono_time_wall: ["时间之墙", "panorama/images/hud/abilities/chrono/chrono_time_wall_psd.vtex_c", 25],
	citadel_ability_chrono_kinetic_carbine: ["动力卡宾枪", "panorama/images/hud/abilities/duo/duo_attack_psd.vtex_c", 28],
	citadel_ability_chrono_swap: ["悖论置换", "panorama/images/hud/abilities/chrono/chrono_swap_psd.vtex_c", 95],
	ability_deadpack_chargeblast: ["林鸮齐射", "panorama/images/hud/abilities/deadpack/deadpack_salvo_psd.vtex_c", 26],
	ability_deadpack_rocketeer: ["奇美拉1型", "panorama/images/hud/abilities/deadpack/deadpack_chimera_psd.vtex_c", 21],
	ability_deadpack_flamethrower: ["抛洒燃料", "panorama/images/hud/abilities/deadpack/deadpack_thermalmass_psd.vtex_c", 22],
	ability_deadpack_ultimate: ["致命成交", "panorama/images/hud/abilities/deadpack/deadpack_flight_psd.vtex_c", 135],
	ability_doorman_bomb: ["呼叫铃", "panorama/images/hud/abilities/doorman/doorman_bell_psd.vtex_c", 18],
	ability_doorman_doorway: ["任意门", "panorama/images/hud/abilities/doorman/doorman_doorway_psd.vtex_c", 45],
	ability_doorman_luggage_cart: ["行李车", "panorama/images/hud/abilities/doorman/doorman_luggagetrolley_psd.vtex_c", 30],
	ability_doorman_hotel: ["酒店宾客", "panorama/images/hud/abilities/doorman/doorman_elevator_psd.vtex_c", 140],
	drifter_blood_blast: ["撕裂", "panorama/images/hud/abilities/drifter/drifter_claw_psd.vtex_c", 16],
	drifter_shadow_mark: ["潜行印记", "panorama/images/hud/abilities/drifter/drifter_stalkersmark_psd.vtex_c", 26],
	ability_drifter_hunger: ["腥气", "panorama/images/hud/abilities/drifter/drifter_thehunger_psd.vtex_c", 0],
	drifter_darkness: ["永恒之夜", "panorama/images/hud/abilities/drifter/darkness_psd.vtex_c", 145],
	citadel_ability_stomp: ["动能脉冲", "panorama/images/hud/abilities/sumo/sumo_stomp_psd.vtex_c", 26],
	citadel_ability_void_sphere: ["量子闪现", "panorama/images/hud/abilities/sumo/sumo_quantum_psd.vtex_c", 20],
	citadel_ability_nikuman: ["回春极光", "panorama/images/hud/abilities/sumo/sumo_pork_bun_psd.vtex_c", 48],
	citadel_ability_self_vacuum: ["奇点", "panorama/images/hud/abilities/sumo/sumo_vacuum_psd.vtex_c", 250],
	ability_familiar_ability02: ["枕头大战", "panorama/images/hud/abilities/familiar/familiar_pillow_psd.vtex_c", 25],
	ability_familiar_attach: ["紧跟同伴", "panorama/images/hud/abilities/familiar/familiar_tag_along_psd.vtex_c", 40],
	ability_familiar_helpinghands: ["小小帮手", "panorama/images/hud/abilities/familiar/familiar_helpers_psd.vtex_c", 0],
	ability_familiar_ability01: ["小睡片刻", "panorama/images/hud/abilities/familiar/familiar_sleep_psd.vtex_c", 200],
	ability_fencer_throwblade: ["脱战符文", "panorama/images/hud/abilities/fencer/fencer_sigil_psd.vtex_c", 11],
	ability_fencer_riposte: ["还击", "panorama/images/hud/abilities/fencer/fencer_riposte_psd.vtex_c", 20],
	ability_fencer_lunge: ["无瑕突进", "panorama/images/hud/abilities/fencer/fencer_lungingstab_psd.vtex_c", 30],
	ability_fencer_ultimate: ["见证精彩", "panorama/images/hud/abilities/fencer/fencer_ult_psd.vtex_c", 145],
	citadel_ability_shieldedsentry: ["迷你炮塔", "panorama/images/hud/abilities/engineer_turret_psd.vtex_c", 18],
	citadel_ability_mobile_resupply: ["疗伤幽灵", "panorama/images/hud/abilities/engineer_resupply_psd.vtex_c", 50],
	citadel_ability_fissure_wall: ["幻影屏障", "panorama/images/hud/abilities/engineer_fissure_2_psd.vtex_c", 50],
	citadel_ability_rocket_barrage: ["重炮轰击", "panorama/images/hud/abilities/engineer_rockets_psd.vtex_c", 200],
	ability_frank_shocktarget2: ["疼痛蓄积", "panorama/images/hud/abilities/frank/frank_pain_battery_psd.vtex_c", 2],
	ability_frank_selfzap: ["快速启动", "panorama/images/hud/abilities/frank/frank_jump_start_psd.vtex_c", 30],
	ability_frank_painaura: ["苦楚灵氲", "panorama/images/hud/abilities/frank/frank_aura_of_suffering_psd.vtex_c", 2],
	ability_frank_revive: ["骇然复苏", "panorama/images/hud/abilities/frank/frank_shocking_reanimation_psd.vtex_c", 240],
	ability_blood_bomb: ["精华炸弹", "panorama/images/hud/abilities/spectre/blood_bomb_psd.vtex_c", 14],
	ability_life_drain: ["生命吸取", "panorama/images/hud/abilities/spectre/life_drain_psd.vtex_c", 34],
	ability_blood_shards: ["怨念", "panorama/images/hud/abilities/spectre/geist_dagger_psd.vtex_c", 6],
	ability_health_swap: ["灵魂互换", "panorama/images/hud/abilities/spectre/blood_exchange_psd.vtex_c", 220],
	citadel_ability_lightning_ball: ["球状闪电", "panorama/images/hud/abilities/giga_ball_psd.vtex_c", 26],
	citadel_ability_static_charge: ["静态电荷", "panorama/images/hud/abilities/giga_static_psd.vtex_c", 42],
	ability_power_surge: ["澎湃电力", "panorama/images/hud/abilities/giga_chain_psd.vtex_c", 50],
	citadel_ability_storm_cloud: ["雷霆风暴", "panorama/images/hud/abilities/giga_storm_psd.vtex_c", 205],
	ability_sleep_dagger: ["沉睡匕首", "panorama/images/hud/abilities/haze/haze_sleep_dagger_psd.vtex_c", 30],
	ability_smoke_bomb: ["烟雾弹", "panorama/images/hud/abilities/haze/haze_smoke_bomb_psd.vtex_c", 33],
	ability_stacking_damage: ["锁定", "panorama/images/hud/abilities/haze/haze_fixation_psd.vtex_c", 0],
	ability_bullet_flurry: ["子弹之舞", "panorama/images/hud/abilities/haze/haze_bullet_flurry_psd.vtex_c", 165],
	citadel_ability_hornet_chain: ["钉桩", "panorama/images/hud/abilities/hornet/vindicta_stake_psd.vtex_c", 40],
	citadel_ability_hornet_leap: ["飞行", "panorama/images/hud/abilities/hornet/vindicta_flight_psd.vtex_c", 42],
	citadel_ability_hornet_sting: ["渡鸦仆使", "panorama/images/hud/abilities/hornet/hornet_crow_psd.vtex_c", 32],
	citadel_ability_hornet_snipe: ["狙击", "panorama/images/hud/abilities/hornet/hornet_assassinate_psd.vtex_c", 55],
	ability_incendiary_projectile: ["凝固汽油弹", "panorama/images/hud/abilities/inferno_molotov_psd.vtex_c", 25],
	ability_flame_dash: ["烈焰冲刺", "panorama/images/hud/abilities/inferno_dash_psd.vtex_c", 38],
	ability_afterburn: ["复燃", "panorama/images/hud/abilities/inferno_deflect_psd.vtex_c", 0],
	ability_fire_bomb: ["震荡燃烧", "panorama/images/hud/abilities/inferno_bomb_psd.vtex_c", 190],
	ability_ice_grenade: ["冰霜手雷", "panorama/images/hud/abilities/kelvin/freezing_grenade_psd.vtex_c", 30],
	ability_icepath: ["冰封路径", "panorama/images/hud/abilities/kelvin/ice_path_psd.vtex_c", 50],
	ability_icebeam: ["极寒光束", "panorama/images/hud/abilities/kelvin/ice_beam_psd.vtex_c", 29],
	ability_ice_dome: ["冰冻庇护", "panorama/images/hud/abilities/kelvin/frozen_shelter_psd.vtex_c", 190],
	citadel_ability_lash_down_strike: ["震撼大地", "panorama/images/hud/abilities/lash/lash_death_slam_psd.vtex_c", 18],
	citadel_ability_lash: ["鞭长可及", "panorama/images/hud/abilities/lash/lash_lash_psd.vtex_c", 35],
	ability_lash_flog: ["鞭笞", "panorama/images/hud/abilities/lash/lash_flog_psd.vtex_c", 26],
	citadel_ability_lash_ultimate: ["死亡猛击", "panorama/images/hud/abilities/lash/lash_counter_lash_psd.vtex_c", 170],
	ability_magician_magicbolt: ["乱心雷矢", "panorama/images/hud/abilities/magician/magician_magicbolt_psd.vtex_c", 24],
	ability_magician_cloneturret: ["幽灵助手", "panorama/images/hud/abilities/magician/magician_cloneturret_psd.vtex_c", 40],
	ability_magician_animalhexarea: ["诡兔咒术", "panorama/images/hud/abilities/magician/magician_animalcurse_psd.vtex_c", 26],
	ability_magician_copyult: ["模仿大师", "panorama/images/hud/abilities/magician/magician_copyult_psd.vtex_c", 85],
	mirage_fire_beetles: ["烈焰圣甲虫", "panorama/images/hud/abilities/mirage/mirage_fire_beetles_psd.vtex_c", 35],
	mirage_tornado: ["尘卷风", "panorama/images/hud/abilities/mirage/mirage_tornado_psd.vtex_c", 36],
	mirage_sand_phantom: ["镇尼之印", "panorama/images/hud/abilities/mirage/mirage_sand_phantom_psd.vtex_c", 2.75],
	mirage_teleport: ["旅行者", "panorama/images/hud/abilities/mirage/mirage_teleport_psd.vtex_c", 140],
	ability_nano_clustergrenade: ["阴郁炸弹", "panorama/images/hud/abilities/nano/nano_clustergrenade_psd.vtex_c", 14],
	ability_nano_dash: ["跃进爪击", "panorama/images/hud/abilities/nano/nano_dash_psd.vtex_c", 13],
	ability_nano_catform: ["艾娃", "panorama/images/hud/abilities/nano/nano_catform_psd.vtex_c", 30],
	ability_nano_shadow_pulse: ["重返阴影", "panorama/images/hud/abilities/nano/nano_shadow_pulse_psd.vtex_c", 115],
	ability_necro_hauntingskull: ["故人之罐", "panorama/images/hud/abilities/necro/necro_skull_psd.vtex_c", 0],
	ability_necro_zombiewall: ["束缚之爪", "panorama/images/hud/abilities/necro/necro_hands_psd.vtex_c", 34],
	ability_necro_fear: ["精华转移", "panorama/images/hud/abilities/necro/necro_siphon_psd.vtex_c", 0],
	ability_necro_gravestone: ["代行敕令", "panorama/images/hud/abilities/necro/necro_gravestone_psd.vtex_c", 140],
	ability_nurse_leech_therapy: ["水蛭疗法", "panorama/images/hud/abilities/nurse/leech_psd.vtex_c", 30],
	ability_nurse_adrenaline_rush: ["污浊蒸汽", "panorama/images/hud/abilities/nurse/nurse_vapors_psd.vtex_c", 40],
	ability_nurse_healing_needles: ["疗伤针头", "panorama/images/hud/abilities/nurse/needle_psd.vtex_c", 0],
	ability_nurse_fear: ["恐惧潜伏", "panorama/images/hud/abilities/nurse/medicine_bag_psd.vtex_c", 200],
	ability_charged_shot: ["蓄力射击", "panorama/images/hud/abilities/archer/archer_charged_shot_psd.vtex_c", 17],
	ability_power_jump: ["箭雨", "panorama/images/hud/abilities/archer/archer_power_jump_psd.vtex_c", 25],
	ability_immobilize_trap: ["伏灵陷阱", "panorama/images/hud/abilities/archer/imobolize_trap_psd.vtex_c", 34],
	ability_guided_arrow: ["遥控夜枭", "panorama/images/hud/abilities/archer/archer_guided_arrow_psd.vtex_c", 125],
	ability_priest_flashbang: ["祝圣榴弹", "panorama/images/hud/abilities/priest/priest_grenade_psd.vtex_c", 25],
	ability_priest_knockback: ["重创一击", "panorama/images/hud/abilities/priest/priest_shotgun_psd.vtex_c", 20],
	ability_priest_beartrap: ["六角陷阱", "panorama/images/hud/abilities/priest/priest_trap_psd.vtex_c", 28],
	ability_priest_weaponswap: ["主的愤怒", "panorama/images/hud/abilities/priest/priest_crossbow_psd.vtex_c", 160],
	ability_punkgoat_ult: ["向下猛击", "panorama/images/hud/abilities/punkgoat/goat_sigilslam_psd.vtex_c", 35],
	ability_punkgoat_goatflip: ["暴动之羊", "panorama/images/hud/abilities/punkgoat/goat_risingram_psd.vtex_c", 32],
	ability_punkgoat_blasted: ["烂醉", "panorama/images/hud/abilities/punkgoat/goat_blasted_psd.vtex_c", 25],
	ability_punkgoat_tether: ["锁链囚徒", "panorama/images/hud/abilities/punkgoat/goat_chaingang_psd.vtex_c", 175],
	ability_ratking_scrap_grenade: ["废料手雷", "panorama/images/hud/abilities/ratking/ratking_grenade_psd.vtex_c", 26],
	ability_ratking_ratnibble: ["鼠群", "panorama/images/hud/abilities/ratking/ratking_swarm_psd.vtex_c", 24],
	ability_ratking_ratarmor: ["皇家鼠甲", "panorama/images/hud/abilities/ratking/ratking_shield_psd.vtex_c", 22],
	ability_ratking_standard_bearer: ["统治，拉塔尼亚！", "panorama/images/hud/abilities/ratking/ratking_flag_psd.vtex_c", 180],
	citadel_ability_shiv_dagger: ["尖锋短刀", "panorama/images/hud/abilities/shiv/shiv_toss_psd.vtex_c", 16],
	citadel_ability_shiv_dash: ["一网打尽", "panorama/images/hud/abilities/shiv/shiv_flash_psd.vtex_c", 16],
	citadel_ability_shiv_defer_damage: ["缓伤之法", "panorama/images/hud/abilities/shiv/shiv_bloodletting_psd.vtex_c", 25],
	citadel_ability_shiv_killing_blow: ["乘胜追击", "panorama/images/hud/abilities/shiv/shiv_killing_blow_psd.vtex_c", 145],
	fathom_scalding_spray: ["灼热飞浪", "panorama/images/hud/abilities/slork/slork_scald_psd.vtex_c", 40],
	fathom_breach: ["纵身跃击", "panorama/images/hud/abilities/tokamak/tokamak_dying_star_psd.vtex_c", 22],
	fathom_reefdweller_harpoon: ["礁栖猎叉", "panorama/images/hud/abilities/haze/haze_sleep_dagger_psd.vtex_c", 30],
	fathom_lurkers_ambush: ["潜影伏击", "panorama/images/hud/abilities/slork/slork_invis_psd.vtex_c", 50],
	synth_barrage: ["弹幕", "panorama/images/hud/abilities/synth/synth_barrage_psd.vtex_c", 32],
	synth_plasma_flux: ["飞行斗篷", "panorama/images/hud/abilities/synth/synth_plasma_flux_psd.vtex_c", 26],
	synth_pulse: ["提箱遁形", "panorama/images/hud/abilities/synth/synth_pulse_psd.vtex_c", 17],
	synth_affliction: ["痛苦", "panorama/images/hud/abilities/synth/synth_affliction_psd.vtex_c", 170],
	citadel_ability_tengu_urn: ["纠缠荆棘", "panorama/images/hud/abilities/tengu/tengu_storm_flask_psd.vtex_c", 32],
	citadel_ability_tangotether: ["葛根连结", "panorama/images/hud/abilities/tengu/tengu_tether_psd.vtex_c", 37],
	citadel_ability_tengu_stone_form: ["石像形态", "panorama/images/hud/abilities/tengu/tengu_stone_form_psd.vtex_c", 40],
	citadel_ability_tengu_airlift: ["空投", "panorama/images/hud/abilities/tengu/tengu_lightning_crash_psd.vtex_c", 100],
	ability_trapper_poisonjar: ["缓速毒瓶", "panorama/images/hud/abilities/trapper/trapper_poison_jar_psd.vtex_c", 30],
	ability_trapper_webwall: ["盘丝设困", "panorama/images/hud/abilities/trapper/trapper_web_wall_psd.vtex_c", 40],
	ability_trapper_spidershield: ["虫障", "panorama/images/hud/abilities/trapper/trapper_spider_shield_psd.vtex_c", 30],
	ability_trapper_spiderwave: ["灵异爬虫", "panorama/images/hud/abilities/trapper/trapper_spider_wave_psd.vtex_c", 160],
	ability_unicorn_radiantblast: ["吞噬光芒", "panorama/images/hud/abilities/unicorn/unicorn_flare_psd.vtex_c", 20],
	ability_unicorn_prismaticguard: ["炫目戏法", "panorama/images/hud/abilities/unicorn/unicorn_shield_psd.vtex_c", 38],
	ability_unicorn_luminousstrike: ["明辉匕首", "panorama/images/hud/abilities/unicorn/unicorn_luminousflux_psd.vtex_c", 33],
	ability_unicorn_dazzlingorb: ["耀光奇迹", "panorama/images/hud/abilities/unicorn/unicorn_orb_psd.vtex_c", 170],
	ability_vampirebat_steallife: ["挥伞", "panorama/images/hud/abilities/vampirebat/vampirebat_rake_psd.vtex_c", 16],
	ability_vampirebat_batblink: ["绯红蝠影", "panorama/images/hud/abilities/vampirebat/vampirebat_sanguine_retreat_psd.vtex_c", 32],
	ability_vampirebat_lovebites: ["爱的轻啮", "panorama/images/hud/abilities/vampirebat/vampirebat_love_bites_psd.vtex_c", 0],
	ability_vampirebat_batswarm: ["夜晚霸主", "panorama/images/hud/abilities/vampirebat/vampirebat_nox_nostra_psd.vtex_c", 150],
	ability_viper_debuffdagger: ["突刺匕首", "panorama/images/hud/abilities/viper/viper_debuffdagger_psd.vtex_c", 10],
	ability_viper_venom: ["危险蛇毒", "panorama/images/hud/abilities/viper/viper_venom_psd.vtex_c", 28],
	ability_viper_snakedash: ["蛇影疾行", "panorama/images/hud/abilities/viper/viper_snakedash_psd.vtex_c", 0],
	ability_viper_petrifybola: ["石化飞索", "panorama/images/hud/abilities/viper/viper_petrifybola_psd.vtex_c", 115],
	viscous_goo_grenade: ["爆汁魔球", "panorama/images/hud/abilities/viscous/viscous_goo_ball_psd.vtex_c", 26],
	viscous_restorative_goo: ["复元立方", "panorama/images/hud/abilities/viscous/viscous_restorative_goo_psd.vtex_c", 42],
	viscous_telepunch: ["绿水神拳", "panorama/images/hud/abilities/viscous/viscous_goo_punch_psd.vtex_c", 24],
	viscous_goo_bowling_ball: ["浓浆滚滚", "panorama/images/hud/abilities/viscous/viscous_goo_sphere_psd.vtex_c", 150],
	ability_warden_crowd_control: ["炼金瓶", "panorama/images/hud/abilities/warden/warden_crowd_control_psd.vtex_c", 12],
	ability_warden_high_alert: ["意志力", "panorama/images/hud/abilities/warden/warden_high_alert_psd.vtex_c", 40],
	ability_warden_lock_down: ["束缚之言", "panorama/images/hud/abilities/warden/warden_lock_down_psd.vtex_c", 34],
	ability_warden_riot_protocol: ["屹立不倒", "panorama/images/hud/abilities/warden/warden_riot_protocol_psd.vtex_c", 180],
	ability_werewolf_unloadgun: ["火力凶猛", "panorama/images/hud/abilities/werewolf/werewolf_slamfire_psd.vtex_c", 25],
	ability_werewolf_kickflip: ["狼爪飞踢", "panorama/images/hud/abilities/werewolf/werewolf_jumpback_psd.vtex_c", 21],
	ability_werewolf_netshot: ["缠结兽索", "panorama/images/hud/abilities/werewolf/werewolf_bola_psd.vtex_c", 23],
	ability_werewolf_transformation: ["狼人咒缚", "panorama/images/hud/abilities/werewolf/werewolf_lycancurse_psd.vtex_c", 60],
	citadel_ability_card_toss: ["卡牌戏法", "panorama/images/hud/abilities/wraith_card_trick_psd.vtex_c", 0.6],
	citadel_ability_projectmind: ["心灵投射", "panorama/images/hud/abilities/wraith_teleport_psd.vtex_c", 50],
	citadel_ability_wraith_rapidfire: ["全自动", "panorama/images/hud/abilities/wraith_aura_psd.vtex_c", 45],
	citadel_ability_psychic_lift: ["念力", "panorama/images/hud/abilities/wraith_lift_psd.vtex_c", 150],
	citadel_ability_wrecker_bouldergrenade: ["破坏球", "panorama/images/hud/abilities/wrecker/wrecking_ball_psd.vtex_c", 31],
	ability_wrecker_salvage: ["灰飞烟灭", "panorama/images/hud/abilities/wrecker/salvage_psd.vtex_c", 12.5],
	ability_scrap_blast: ["生物爆破", "panorama/images/hud/abilities/wrecker/scrap_blast_psd.vtex_c", 64],
	citadel_ability_wrecker_garbage_suck: ["过载冲击", "panorama/images/hud/abilities/mirage/mirage_sunfire_cataclysm_psd.vtex_c", 130],
	citadel_ability_power_slash: ["剑客无情", "panorama/images/hud/abilities/yamato/yamato_power_slash_psd.vtex_c", 12],
	citadel_ability_flying_strike: ["飞跃斩击", "panorama/images/hud/abilities/yamato/yamato_flying_strike_psd.vtex_c", 36],
	citadel_ability_healing_slash: ["绯色狂刃", "panorama/images/hud/abilities/yamato/yamato_crimson_slash_psd.vtex_c", 16],
	citadel_ability_infinity_slash: ["暗影变身术", "panorama/images/hud/abilities/yamato/yamato_blinding_steel_psd.vtex_c", 160],
	ability_intimidate: ["蔑视", "panorama/images/hud/abilities/grappler/grappler_regen_psd.vtex_c", 13],
	ability_burrow: ["钻地", "panorama/images/hud/abilities/grappler/grappler_spin_psd.vtex_c", 40],
	ability_throw_sand: ["沙暴", "panorama/images/hud/abilities/grappler/grappler_throw_sand_psd.vtex_c", 40],
	ability_ult_combo: ["连招", "panorama/images/hud/abilities/grappler/grappler_combo_psd.vtex_c", 150],
};

// The shop's items in its order (window.ChaosItems: name, cat, tier (5: legendary), icon, corrupt;
// passive: its intrinsic modifier, whose stats [setting, label, unit, game, enhanced, corrupted] a
// mode can change; fixed: what can't be ([label, value])), and the active items whose effect a custom mode can keep on all match
// (window.ChaosItemEffects: the buff and its values: [setting, label, unit, game, enhanced], "m":
// meters; special: what it does that isn't a value; debuff: put on the chosen team). Both generated
// by tools/item-effects.py from the game's data.
window.ChaosItems = {
	upgrade_close_range: {"name": "近身决斗", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/close_quarters_psd.vtex_c", "corrupt": false, "passive": "upgrade_close_range/modifier_intrinsic_base", "stats": [["CloseRangeBonusDamageRange", "近程", "米", 15.0, 15.0, 15.0], ["CloseRangeBonusWeaponPower", "武器伤害", "%", 20.0, 35.0, 20.0], ["MeleeResistPercent", "近战抗性", "%", 20.0, 30.0, 20.0]], "fixed": []},
	upgrade_clip_size: {"name": "扩容弹匣", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/basic_magazine_psd.vtex_c", "corrupt": false, "passive": "upgrade_clip_size/modifier_intrinsic_base", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 30.0, 60.0, 30.0], ["BaseAttackDamagePercent", "武器伤害", "%", 8.0, 8.0, 8.0]], "fixed": []},
	upgrade_headshot_booster: {"name": "头弹奖励", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/headshot_booster_psd.vtex_c", "corrupt": false, "passive": "upgrade_headshot_booster/modifier_headshot_booster_watcher", "stats": [["BonusHealth", "额外生命值", "", 30.0, 30.0, 30.0]], "fixed": [["头弹额外伤害", "45"], ["触发几率", "100%"]]},
	upgrade_high_velocity_mag: {"name": "高速弹", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/high_velocity_rounds_psd.vtex_c", "corrupt": false, "passive": "upgrade_high_velocity_mag/modifier_regenerating_bullet_shield", "stats": [["BonusBulletSpeedPercent", "子弹速度", "%", 45.0, 90.0, 45.0], ["BaseAttackDamagePercent", "武器伤害", "%", 8.0, 23.0, 8.0]], "fixed": []},
	upgrade_non_player_bonus: {"name": "猎怪弹", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/monster_rounds_psd.vtex_c", "corrupt": false, "passive": "upgrade_non_player_bonus/modifier_intrinsic_base", "stats": [["NonPlayerBonusWeaponPower", "对非英雄角色的武器伤害", "%", 25.0, 60.0, 25.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.0, 2.0, 1.0], ["NonPlayerBulletResist", "对非英雄角色的子弹抗性", "%", 25.0, 60.0, 25.0]], "fixed": []},
	upgrade_rapid_rounds: {"name": "快手连发", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/rapid_rounds_psd.vtex_c", "corrupt": false, "passive": "upgrade_rapid_rounds/modifier_intrinsic_base", "stats": [["BonusFireRate", "射速", "%", 9.0, 24.0, 9.0]], "fixed": []},
	upgrade_medic_bullets: {"name": "疗愈子弹", "cat": "weapon", "tier": 1, "icon": "panorama/images/items/weapon/restorative_shot_psd.vtex_c", "corrupt": false, "passive": "upgrade_medic_bullets/modifier_regenerating_bullet_shield", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 6.0, 6.0, 6.0]], "fixed": [["半径", "1米"], ["触发几率", "100%"], ["来自英雄的治疗", "50"], ["来自非英雄角色/光球的治疗", "20"]]},
	upgrade_active_reload: {"name": "高速装填", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/active_reload_psd.vtex_c", "corrupt": false, "passive": "upgrade_active_reload/modifier_intrinsic_base", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 20.0, 30.0, 20.0]], "fixed": [["子弹吸取生命", "16%"], ["射速", "25%"], ["移动速度", "0.75米"]]},
	upgrade_fleetfoot_boots: {"name": "轻盈飞步", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/fleetfoot_psd.vtex_c", "corrupt": false, "passive": "upgrade_fleetfoot_boots/modifier_intrinsic_base", "stats": [["MoveWhileShootingSpeedPenaltyReductionPercent", "开火时移速惩罚减少", "%", 100.0, 100.0, 100.0], ["MoveWhileZoomedSpeedPenaltyReductionPercent", "开镜时移速惩罚减少", "%", 100.0, 100.0, 100.0], ["SlideScale", "滑行距离", "%", 35.0, 35.0, 35.0], ["BulletResist", "子弹抗性", "%", 6.0, 18.0, 6.0], ["BaseAttackDamagePercent", "武器伤害", "%", 6.0, 6.0, 6.0]], "fixed": [["冷却", "16秒"], ["持续时间", "5秒"]]},
	upgrade_intensifying_clip: {"name": "火力渐升", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/intensifying_magazine_psd.vtex_c", "corrupt": false, "passive": "upgrade_intensifying_clip/modifier_intrinsic_base", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 20.0, 60.0, 20.0]], "fixed": [["最高伤害所需时间", "2.5秒"], ["最高武器伤害", "45%"]]},
	upgrade_kinetic_sash: {"name": "动能冲刺", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/kinetic_dash_psd.vtex_c", "corrupt": false, "passive": "upgrade_kinetic_sash/modifier_kinetic_sash", "stats": [["Stamina", "耐力", "", 1.0, 2.0, 1.0], ["StaminaCooldownReduction", "耐力恢复加快", "%", 12.0, 26.0, 12.0]], "fixed": [["射速", "25%"], ["弹药", "6"]]},
	upgrade_long_range: {"name": "远击威力", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/long_range_psd.vtex_c", "corrupt": false, "passive": "upgrade_long_range/modifier_intrinsic_base", "stats": [["LongRangeBonusWeaponPower", "武器伤害", "%", 40.0, 70.0, 40.0], ["LongRangeBonusWeaponPowerMinRange", "最小距离", "米", 15.0, 15.0, 15.0], ["BonusAttackRangePercent", "武器衰减距离", "%", 8.0, 16.0, 8.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.75, 0.75, 0.75]], "fixed": []},
	upgrade_melee_charge: {"name": "近战蓄力", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/melee_charge_psd.vtex_c", "corrupt": false, "passive": "upgrade_melee_charge/modifier_melee_charge", "stats": [["BulletResist", "子弹抗性", "%", 6.0, 18.0, 6.0], ["MeleeDistanceScale", "近战重击距离", "%", 50.0, 80.0, 50.0], ["BonusMeleeDamagePercent", "近战伤害", "%", 10.0, 10.0, 10.0]], "fixed": [["额外重击伤害", "25%"]]},
	upgrade_crackshot: {"name": "秘术射击", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/mystic_shot_psd.vtex_c", "corrupt": false, "passive": "upgrade_crackshot/crackshot_stats", "stats": [["SpiritPower", "元灵力量", "", 7.0, 21.0, 7.0]], "fixed": [["半径", "1米"], ["触发几率", "100%"], ["最大频率", "1秒"], ["元灵伤害", "40"]]},
	upgrade_pristine_emblem: {"name": "先发强袭", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/opening_rounds_psd.vtex_c", "corrupt": false, "passive": "upgrade_pristine_emblem/modifier_intrinsic_base", "stats": [["BonusBulletSpeedPercent", "子弹速度", "%", 60.0, 105.0, 60.0], ["BaseAttackDamagePercent", "武器伤害", "%", 8.0, 23.0, 8.0], ["TechPower", "元灵力量", "", 7.0, 25.0, 7.0]], "fixed": [["武器伤害", "25%"]]},
	upgrade_rechargingbullets: {"name": "能量迸发", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/recharging_rounds_psd.vtex_c", "corrupt": false, "passive": "upgrade_rechargingbullets/modifier_rechargingbullets", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 20.0, 50.0, 20.0], ["BaseAttackDamagePercent", "武器伤害", "%", 10.0, 40.0, 10.0]], "fixed": [["伤害临界值", "200"], ["时间范围", "3.5秒"]]},
	upgrade_slowing_bullets: {"name": "减速弹", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/slowing_bullets_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["移动速度", "24%"], ["冲刺距离", "-20%"], ["减速持续时间", "3.5秒"]]},
	upgrade_tech_defense_shredders: {"name": "碎灵子弹", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/spirit_shredder_bullets_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["减益持续时间", "8秒"], ["元灵吸取生命", "10%"]]},
	upgrade_split_shot: {"name": "裂光射击", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/split_shot_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "27秒"], ["加成持续时间", "12秒"], ["每叠加一层的武器伤害", "8%"], ["最大叠加层数", "5"]]},
	upgrade_weapon_backstabber: {"name": "追猎", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/backstabber_psd.vtex_c", "corrupt": false, "passive": "upgrade_weapon_backstabber/modifier_backstabber_watcher", "stats": [["BonusHealth", "额外生命值", "", 50.0, 50.0, 50.0]], "fixed": [["每秒伤害", "17"], ["子弹抗性", "-6%"], ["减益持续时间", "5秒"], ["移动速度", "1.5米"], ["脚步声距离", "-50%"]]},
	upgrade_blitz_bullets: {"name": "迅捷突击", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/swift_striker_psd.vtex_c", "corrupt": false, "passive": "upgrade_blitz_bullets/modifier_intrinsic_base", "stats": [["BonusFireRate", "射速", "%", 20.0, 35.0, 20.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.75, 4.75, 0.75]], "fixed": []},
	upgrade_titan_round: {"name": "巨型弹匣", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/titanic_magazine_psd.vtex_c", "corrupt": false, "passive": "upgrade_titan_round/modifier_intrinsic_base", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 100.0, 170.0, 100.0], ["BaseAttackDamagePercent", "武器伤害", "%", 14.0, 32.0, 14.0]], "fixed": []},
	upgrade_headshot_booster2: {"name": "头弹弱防", "cat": "weapon", "tier": 2, "icon": "panorama/images/items/weapon/weakening_headshot_psd.vtex_c", "corrupt": false, "passive": "upgrade_headshot_booster2/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 60.0, 185.0, 60.0]], "fixed": [["子弹抗性", "-12%"], ["减益持续时间", "12秒"]]},
	upgrade_thermal_detonator: {"name": "炼金之火", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/alchemical_fire_psd.vtex_c", "corrupt": true, "passive": "upgrade_thermal_detonator/modifier_intrinsic_base", "stats": [["SpiritPower", "元灵力量", "", 10.0, 25.0, 30.0]], "fixed": [["冷却", "30秒"], ["持续时间", "5秒"], ["每秒伤害", "45"], ["最高每秒伤害", "95"], ["半径", "10米"], ["子弹抗性", "-7%"]]},
	upgrade_bulletshredimbue: {"name": "弹道附魔", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/alchemical_seal_psd.vtex_c", "corrupt": true, "passive": "upgrade_bulletshredimbue/modifier_bulletshredimbue_watcher", "stats": [["TechRangeMultiplier", "技能距离", "%", 22.0, 37.0, 40.0], ["TechRadiusMultiplier", "半径", "%", 22.0, 37.0, 40.0]], "fixed": [["每层叠加的武器伤害", "20%"], ["非英雄武器伤害", "5%"], ["非英雄叠加次数上限", "8"]]},
	upgrade_berserker: {"name": "狂战士", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/berserker_psd.vtex_c", "corrupt": true, "passive": "upgrade_berserker/modifier_berserker", "stats": [["BulletResist", "子弹抗性", "%", 8.0, 16.0, 20.0]], "fixed": [["持续时间", "10秒"], ["受到伤害转化成层数", "120"], ["每层叠加的武器伤害", "7%"], ["最大叠加层数", "10"]]},
	upgrade_blood_tribute: {"name": "殷红贡礼", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/blood_tribute_psd.vtex_c", "corrupt": true, "passive": "upgrade_blood_tribute/modifier_intrinsic_base", "stats": [["InnateStatusResistancePercent", "减益抗性", "%", 8.0, 8.0, 16.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 4.0, 12.0, 10.0]], "fixed": [["生命流失", "50/秒"]]},
	upgrade_burst_fire: {"name": "健步疾射", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/burst_fire_psd.vtex_c", "corrupt": true, "passive": "upgrade_burst_fire/modifier_intrinsic_base", "stats": [["SlideScale", "滑行距离", "%", 50.0, 100.0, 90.0], ["BonusFireRate", "射速", "%", 10.0, 24.0, 20.0]], "fixed": [["射速", "32%"], ["移动速度", "1.25米"]]},
	upgrade_non_player_bonus_sacrifice: {"name": "特异供奉", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/cultist_sacrifice_psd.vtex_c", "corrupt": true, "passive": "upgrade_non_player_bonus_sacrifice/modifier_intrinsic_base", "stats": [["NonPlayerBonusWeaponPower", "对非英雄角色的武器伤害", "%", 30.0, 60.0, 75.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 2.0, 8.0], ["NonPlayerBulletResist", "对非英雄角色的子弹抗性", "%", 30.0, 60.0, 50.0]], "fixed": [["冷却", "270秒"], ["持续时间", "160秒"], ["额外魂魄", "170%"], ["额外生命值", "50"], ["武器伤害", "10%"], ["额外技能充能数", "1"], ["技能距离", "12%"], ["半径", "12%"]]},
	upgrade_reinforcing_casings: {"name": "层层防御", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/escalating_resilience_psd.vtex_c", "corrupt": true, "passive": "upgrade_reinforcing_casings/modifier_reinforcing_casings", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 18.0, 18.0, 50.0], ["BonusHealth", "额外生命值", "", 75.0, 200.0, 275.0], ["BonusClipSizePercent", "最大弹药量", "%", 35.0, 65.0, 90.0]], "fixed": [["最大子弹抗性", "30%"], ["每层叠加的子弹抗性", "2%"], ["叠加持续时间", "24秒"]]},
	upgrade_express_shot: {"name": "疾速射击", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/express_shot_psd.vtex_c", "corrupt": true, "passive": "upgrade_express_shot/express_shot_stats", "stats": [["BonusBulletSpeedPercent", "子弹速度", "%", 60.0, 105.0, 120.0], ["BaseAttackDamagePercent", "武器伤害", "%", 8.0, 23.0, 30.0]], "fixed": [["消耗的额外弹药", "2"]]},
	upgrade_headhunter: {"name": "猎头", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/headhunter_psd.vtex_c", "corrupt": true, "passive": "upgrade_headhunter/modifier_headhunter_watcher", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 5.0, 5.0, 20.0], ["BonusHealth", "额外生命值", "", 50.0, 50.0, 250.0]], "fixed": [["头弹额外伤害", "75"], ["每次头弹治疗量", "4%"], ["移动速度", "1.75米"], ["加速持续时间", "3秒"], ["触发几率", "100%"]]},
	upgrade_dps_aura: {"name": "英雄光环", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/heroic_aura_psd.vtex_c", "corrupt": true, "passive": "upgrade_dps_aura/modifier_intrinsic_base", "stats": [["BonusSprintSpeed", "疾跑速度", "米", 1.5, 1.5, 3.0]], "fixed": [["冷却", "22秒"], ["持续时间", "7秒"], ["半径", "35米"], ["激活半径", "35米"], ["子弹抗性", "17%"]]},
	upgrade_hollow_point_rounds: {"name": "空尖弹", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/hollow_point_psd.vtex_c", "corrupt": true, "passive": "upgrade_hollow_point_rounds/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 4.5, 4.5, 10.0], ["BonusHealth", "额外生命值", "", 125.0, 275.0, 300.0]], "fixed": [["武器伤害", "35%"], ["子弹抗性", "-10%"], ["减益持续时间", "8秒"]]},
	upgrade_bullet_armor_reduction_aura: {"name": "猎人光环", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/hunters_aura_psd.vtex_c", "corrupt": true, "passive": "upgrade_bullet_armor_reduction_aura/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 100.0, 225.0, 300.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.75, 3.75, 5.0]], "fixed": [["半径", "15米"], ["子弹抗性", "-10%"], ["射速", "15%"]]},
	upgrade_close_quarter_combat: {"name": "近身猛击", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/point_blank_psd.vtex_c", "corrupt": true, "passive": "upgrade_close_quarter_combat/modifier_close_range_proc", "stats": [["CloseRangeBonusWeaponPower", "武器伤害", "%", 50.0, 80.0, 100.0], ["CloseRangeBonusDamageRange", "近程", "米", 15.0, 15.0, 15.0], ["MeleeResistPercent", "近战抗性", "%", 30.0, 60.0, 70.0], ["BonusHealth", "额外生命值", "", 75.0, 225.0, 250.0]], "fixed": [["移动速度", "20%"], ["减速持续时间", "2.5秒"]]},
	upgrade_cloaking_device_active: {"name": "来去无踪", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/shadow_weave_psd.vtex_c", "corrupt": true, "passive": "upgrade_cloaking_device_active/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 5.0, 25.0, 12.0], ["BonusSprintSpeed", "疾跑速度", "米", 2.0, 2.0, 2.5]], "fixed": [["冷却", "37秒"], ["持续时间", "13秒"], ["淡出时间", "0.6秒"], ["隐身疾跑速度", "5米"], ["有效半径", "20米"], ["伏击持续时间", "5秒"], ["全额伏击所需时间", "6秒"], ["伏击武器伤害", "50%"], ["伏击元灵力量", "25"]]},
	upgrade_sharpshooter: {"name": "弹无虚发", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/sharp_shooter_psd.vtex_c", "corrupt": true, "passive": "upgrade_sharpshooter/modifier_intrinsic_base", "stats": [["LongRangeBonusWeaponPower", "武器伤害", "%", 60.0, 100.0, 100.0], ["LongRangeBonusWeaponPowerMinRange", "最小距离", "米", 15.0, 15.0, 15.0], ["BonusAttackRangePercent", "武器衰减距离", "%", 18.0, 28.0, 28.0], ["BonusZoomPercent", "武器放大", "%", 25.0, 25.0, 30.0], ["BonusMoveSpeed", "移动速度", "米", -0.7, -0.7, -0.7], ["BonusSprintSpeed", "疾跑速度", "米", 1.0, 1.0, 4.0], ["BonusBulletSpeedPercent", "子弹速度", "%", 60.0, 105.0, 120.0], ["BaseAttackDamagePercent", "武器伤害", "%", 10.0, 25.0, 30.0]], "fixed": []},
	upgrade_spellslinger_headshots: {"name": "元灵撕裂", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/spellslinger_headshots_psd.vtex_c", "corrupt": true, "passive": "upgrade_spellslinger_headshots/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 75.0, 75.0, 250.0]], "fixed": [["最大频率", "2秒"], ["最大叠加层数", "4"], ["元灵吸取生命", "10%"], ["元灵抗性", "-7%"], ["减益持续时间", "8秒"]]},
	upgrade_chain_lightning: {"name": "特斯拉弹", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/tesla_bullets_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["最大频率", "0.2秒"], ["电击伤害", "33"], ["跳跃时伤害", "33"], ["跳跃半径", "8米"], ["触发几率", "15%"], ["最大跳跃数", "4"]]},
	upgrade_toxic_bullets: {"name": "毒弹", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/toxic_bullets_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["流失生命伤害", "1.9%每秒伤害"], ["受疗量", "-40%"], ["受疗量", "-40%"]]},
	upgrade_weighted_shots: {"name": "重压射击", "cat": "weapon", "tier": 3, "icon": "panorama/images/items/weapon/weighted_shots_psd.vtex_c", "corrupt": true, "passive": "upgrade_weighted_shots/weighted_shots_intrinsic", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 30.0, 65.0, 70.0], ["StatusResistancePercent", "减益抗性", "%", 22.0, 32.0, 45.0], ["StaminaCooldownReduction", "耐力恢复加快", "%", -14.0, -14.0, -14.0], ["BonusMoveSpeed", "移动速度", "米", -0.5, -0.5, -0.5]], "fixed": [["移动速度", "24%"], ["冲刺距离", "-20%"], ["减速持续时间", "3.5秒"]]},
	upgrade_aprounds: {"name": "穿甲弹", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/armor_piercing_rounds_psd.vtex_c", "corrupt": true, "passive": "upgrade_aprounds/modifier_intrinsic_base", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 8.0, 38.0, 40.0]], "fixed": [["触发几率", "60%"]]},
	upgrade_capacitor: {"name": "积雷电容", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/capacitor_psd.vtex_c", "corrupt": true, "passive": "upgrade_capacitor/modifier_intrinsic_base", "stats": [["BonusFireRate", "射速", "%", 5.0, 20.0, 20.0]], "fixed": [["冷却", "40秒"], ["最大频率", "0.2秒"], ["电击伤害", "37"], ["跳跃时伤害", "37"], ["跳跃半径", "10米"], ["触发几率", "20%"], ["最大跳跃数", "6"], ["伤害", "100"], ["最大移动速度", "60%"], ["减速持续时间", "3秒"]]},
	upgrade_banshee_slugs: {"name": "头弹破防", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/crippling_headshot_psd.vtex_c", "corrupt": true, "passive": "upgrade_banshee_slugs/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 125.0, 275.0, 350.0]], "fixed": [["子弹抗性", "-16%"], ["元灵抗性", "-16%"], ["受疗量", "-40%"], ["受疗量", "-40%"], ["减益持续时间", "12秒"]]},
	upgrade_crushing_fists: {"name": "粉碎重拳", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/crushing_fists_psd.vtex_c", "corrupt": true, "passive": "upgrade_crushing_fists/modifier_melee_charge", "stats": [["BulletResist", "子弹抗性", "%", 12.0, 24.0, 25.0], ["MeleeDistanceScale", "近战重击距离", "%", 60.0, 100.0, 100.0], ["BonusMeleeDamagePercent", "近战伤害", "%", 22.0, 37.0, 40.0]], "fixed": [["额外重击伤害", "25%"], ["最大叠加层数", "6"], ["减益持续时间", "8秒"], ["眩晕时间", "0.75秒"], ["弹药", "15%"], ["近战重击加成", "2倍"], ["子弹抗性", "-5%"]]},
	upgrade_fervor: {"name": "狂乱", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/frenzy_psd.vtex_c", "corrupt": true, "passive": "upgrade_fervor/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 160.0, 285.0, 400.0], ["BonusFireRate", "射速", "%", 15.0, 15.0, 25.0], ["BulletLifestealPercent", "子弹吸取生命", "%", 10.0, 10.0, 25.0]], "fixed": [["生命临界值", "50%"], ["移动速度", "4米"], ["射速", "40%"], ["减益抗性", "40%"]]},
	upgrade_glass_cannon: {"name": "玻璃大炮", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/glass_cannon_psd.vtex_c", "corrupt": true, "passive": "upgrade_glass_cannon/modifier_glass_cannon_intrinstic", "stats": [["MaxHealthLossPercent", "最大生命值", "%", -13.0, -13.0, -13.0], ["BaseAttackDamagePercent", "武器伤害", "%", 85.0, 145.0, 155.0]], "fixed": [["每次击败额外弹药", "2"], ["每次击败获得射速", "7%"], ["最大叠加层数", "8"], ["移动速度", "30%"], ["减速持续时间", "3秒"]]},
	upgrade_critshot: {"name": "幸运一击", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/lucky_shot_psd.vtex_c", "corrupt": true, "passive": "upgrade_critshot/modifier_crit_shot", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 30.0, 70.0, 75.0]], "fixed": [["半径", "1米"], ["触发几率", "25%"], ["额外武器伤害", "100%"]]},
	upgrade_ricochet: {"name": "跳弹射击", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/ricochet_psd.vtex_c", "corrupt": true, "passive": "upgrade_ricochet/modifier_ricochet_proc", "stats": [["BonusFireRate", "射速", "%", 18.0, 43.0, 40.0]], "fixed": [["反弹伤害", "65%"], ["反弹范围", "13米"]]},
	upgrade_proc_silence: {"name": "沉默子弹", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/silencer_psd.vtex_c", "corrupt": true, "passive": "upgrade_proc_silence/modifier_citadel_silence_proc_watcher", "stats": [["TechResist", "元灵抗性", "%", 12.0, 27.0, 26.0]], "fixed": [["元灵伤害降低", "-25%"], ["沉默持续时间", "2.5秒"], ["减益持续时间", "6秒"], ["免疫持续时间", "10秒"]]},
	upgrade_enchanted_holsters: {"name": "施术之手", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/spell_slinger_psd.vtex_c", "corrupt": true, "passive": "upgrade_enchanted_holsters/modifier_enchanted_holsters_watcher", "stats": [["CooldownReduction", "技能冷却时间减少", "%", 5.0, 13.0, 18.0]], "fixed": [["射速", "11%"], ["装填时间", "-10%"], ["增益持续时间", "18秒"], ["最大叠加层数", "6"]]},
	upgrade_tech_overflow: {"name": "元灵漫溢", "cat": "weapon", "tier": 4, "icon": "panorama/images/items/weapon/spiritual_overflow_psd.vtex_c", "corrupt": true, "passive": "upgrade_tech_overflow/modifier_intrinsic_base", "stats": [["BonusAbilityDurationPercent", "技能持续时间", "%", 13.0, 28.0, 18.0], ["AbilityLifestealPercentHero", "元灵吸血", "%", 15.0, 30.0, 20.0], ["BonusHealth", "额外生命值", "", 90.0, 170.0, 175.0], ["TechPower", "元灵力量", "", 8.0, 17.0, 14.0]], "fixed": [["射速", "25%"], ["元灵力量", "30"], ["元灵吸取生命", "10%"]]},
	upgrade_eldritch_shot: {"name": "灵异子弹", "cat": "weapon", "tier": 5, "icon": "panorama/images/items/brawl/eldritch_shot_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["半径", "1米"], ["触发几率", "100%"], ["最大频率", "1秒"], ["子弹半径", "1.5米"], ["减益持续时间", "4秒"], ["当前生命值伤害", "10%"], ["伤害损失", "-40%"], ["受疗量", "-40%"], ["受疗量", "-40%"], ["移动速度", "32%"], ["冲刺距离", "-36%"]]},
	upgrade_infinite_rounds: {"name": "无限弹匣", "cat": "weapon", "tier": 5, "icon": "panorama/images/items/brawl/infinite_rounds_psd.vtex_c", "corrupt": false, "passive": "upgrade_infinite_rounds/modifier_intrinsic_base", "stats": [["BonusFireRate", "射速", "%", 35.0, 55.0, 35.0]], "fixed": [["触发几率", "65%"]]},
	upgrade_runed_gauntlets: {"name": "符文手套", "cat": "weapon", "tier": 5, "icon": "panorama/images/items/brawl/runed_gauntlets_psd.vtex_c", "corrupt": false, "passive": "upgrade_runed_gauntlets/modifier_runed_gauntlets", "stats": [["MeleeDistanceScale", "近战重击距离", "%", 150.0, 200.0, 150.0], ["MeleeResistPercent", "近战抗性", "%", 50.0, 65.0, 50.0], ["BonusMeleeDamagePercent", "近战伤害", "%", 30.0, 30.0, 30.0]], "fixed": [["最低减少", "4秒"], ["击中时减少冷却时间", "16%"]]},
	upgrade_health: {"name": "额外生命", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/extra_health_psd.vtex_c", "corrupt": false, "passive": "upgrade_health/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 210.0, 325.0, 210.0]], "fixed": []},
	upgrade_endurance: {"name": "加速回复", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/extra_regen_psd.vtex_c", "corrupt": false, "passive": "upgrade_endurance/modifier_intrinsic_base", "stats": [["BonusHealthRegen", "生命恢复", "", 2.5, 11.5, 2.5], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.5, 1.5, 1.5]], "fixed": []},
	upgrade_improved_stamina: {"name": "耐力补给", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/extra_stamina_psd.vtex_c", "corrupt": false, "passive": "upgrade_improved_stamina/modifier_intrinsic_base", "stats": [["Stamina", "耐力", "", 1.0, 2.0, 1.0], ["StaminaCooldownReduction", "耐力恢复加快", "%", 12.0, 26.0, 12.0]], "fixed": []},
	upgrade_grit: {"name": "刚毅", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/grit_psd.vtex_c", "corrupt": false, "passive": "upgrade_grit/modifier_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.0, 11.0, 1.0]], "fixed": [["冷却", "60秒"], ["屏障", "200"], ["屏障持续时间", "4秒"]]},
	upgrade_health_stimpak: {"name": "治疗仪式", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/healing_rite_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "70秒"], ["总生命值恢复", "300"], ["恢复持续时间", "20秒"], ["疾跑速度", "2米"]]},
	upgrade_lifestrike_gauntlets: {"name": "近战疗法", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/melee_lifesteal_psd.vtex_c", "corrupt": false, "passive": "upgrade_lifestrike_gauntlets/modifier_lifestrike_gauntlets", "stats": [["BonusMeleeDamagePercent", "近战伤害", "%", 12.0, 24.0, 12.0]], "fixed": [["近战命中时获得的治疗", "100"]]},
	upgrade_melee_rebuttal: {"name": "对等还击", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/rebuttal_psd.vtex_c", "corrupt": false, "passive": "upgrade_melee_rebuttal/modifier_rebuttal_watcher", "stats": [["ParryCooldownReduction", "格挡冷却", "秒", 1.25, 1.75, 1.25], ["MeleeResistPercent", "近战抗性", "%", 18.0, 40.0, 18.0], ["BonusHealth", "额外生命值", "", 75.0, 225.0, 75.0]], "fixed": [["增益持续时间", "6秒"], ["转化为治疗的格挡伤害量", "100%"]]},
	upgrade_sprint_booster: {"name": "疾跑靴", "cat": "vitality", "tier": 1, "icon": "panorama/images/items/vitality/sprint_boots_psd.vtex_c", "corrupt": false, "passive": "upgrade_sprint_booster/modifier_intrinsic_base", "stats": [["BonusSprintSpeed", "疾跑速度", "米", 2.0, 14.0, 2.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 10.0, 2.0]], "fixed": []},
	upgrade_regenerating_bullet_shield: {"name": "战斗背心", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/battle_vest_psd.vtex_c", "corrupt": false, "passive": "upgrade_regenerating_bullet_shield/modifier_intrinsic_base", "stats": [["BulletResist", "子弹抗性", "%", 18.0, 30.0, 18.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 3.0, 6.0, 3.0]], "fixed": [["武器伤害", "22%"], ["射速", "7%"]]},
	upgrade_vampire: {"name": "子弹回复", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/bullet_lifesteal_psd.vtex_c", "corrupt": false, "passive": "upgrade_vampire/modifier_intrinsic_base", "stats": [["BulletLifestealPercent", "子弹吸取生命", "%", 15.0, 31.0, 15.0], ["BonusHealth", "额外生命值", "", 90.0, 210.0, 90.0], ["BaseAttackDamagePercent", "武器伤害", "%", 10.0, 10.0, 10.0]], "fixed": []},
	upgrade_debuff_reducer: {"name": "减益缩短", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/debuff_reducer_psd.vtex_c", "corrupt": false, "passive": "upgrade_debuff_reducer/modifier_intrinsic_base", "stats": [["StatusResistancePercent", "减益抗性", "%", 25.0, 40.0, 25.0], ["BonusHealth", "额外生命值", "", 90.0, 90.0, 90.0]], "fixed": []},
	upgrade_magic_shield: {"name": "附魔师纹章", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/enchanters_emblem_psd.vtex_c", "corrupt": false, "passive": "upgrade_magic_shield/modifier_citadel_magic_shield_spirit_buff", "stats": [["TechResist", "元灵抗性", "%", 18.0, 31.0, 18.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 5.0, 2.0]], "fixed": [["技能冷却时间减少", "5%"]]},
	upgrade_cardio_calibrator: {"name": "疾速不怠", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/enduring_speed_psd.vtex_c", "corrupt": false, "passive": "upgrade_cardio_calibrator/modifier_intrinsic_base", "stats": [["BonusMoveSpeed", "移动速度", "米", 2.0, 4.0, 2.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 10.0, 2.0], ["SlowResistancePercent", "减速抗性", "%", 25.0, 55.0, 25.0]], "fixed": []},
	upgrade_guardian_ward: {"name": "护卫结界", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/guardian_ward_psd.vtex_c", "corrupt": false, "passive": "upgrade_guardian_ward/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.5, 1.5, 1.5]], "fixed": [["冷却", "60秒"], ["增益持续时间", "6秒"], ["移动速度", "2.75米"]]},
	upgrade_healbane: {"name": "不治魔咒", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/healbane_psd.vtex_c", "corrupt": false, "passive": "upgrade_healbane/modifier_intrinsic_decay", "stats": [["TechPower", "元灵力量", "", 7.0, 18.0, 7.0]], "fixed": [["受疗量", "-35%"], ["受疗量", "-35%"], ["击败英雄时获得治疗", "170"]]},
	upgrade_healing_booster: {"name": "治疗强化", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/healing_booster_psd.vtex_c", "corrupt": false, "passive": "upgrade_healing_booster/modifier_intrinsic_base", "stats": [["HealAmpCastPercent", "治疗量", "%", 20.0, 35.0, 20.0], ["HealAmpRegenPercent", "生命回复增强", "%", 20.0, 35.0, 20.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 2.0, 2.0]], "fixed": []},
	upgrade_vex_barrier: {"name": "应急屏障", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/reactive_barrier_psd.vtex_c", "corrupt": false, "passive": "upgrade_vex_barrier/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.0, 1.0, 1.0]], "fixed": []},
	upgrade_restorative_locket: {"name": "疗愈护符", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/restorative_locket_psd.vtex_c", "corrupt": false, "passive": "upgrade_restorative_locket/modifier_intrinsic_base", "stats": [["TechResist", "元灵抗性", "%", 8.0, 18.0, 8.0]], "fixed": [["冷却", "20秒"], ["半径", "32米"], ["每层叠加治疗量", "16"], ["最大叠加层数", "25"], ["最高耐力恢复", "3"]]},
	upgrade_return_fire: {"name": "回应射击", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/return_fire_psd.vtex_c", "corrupt": false, "passive": "upgrade_return_fire/modifier_intrinsic_base", "stats": [["BulletResist", "子弹抗性", "%", 10.0, 26.0, 10.0]], "fixed": [["冷却", "23秒"], ["持续时间", "6.5秒"]]},
	upgrade_health_stealing_magic: {"name": "元灵吸收", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/spirit_lifesteal_psd.vtex_c", "corrupt": false, "passive": "upgrade_health_stealing_magic/modifier_intrinsic_base", "stats": [["AbilityLifestealPercentHero", "元灵吸血", "%", 15.0, 29.0, 15.0], ["BonusHealth", "额外生命值", "", 90.0, 170.0, 90.0], ["TechPower", "元灵力量", "", 8.0, 17.0, 8.0]], "fixed": []},
	upgrade_spirit_bubble: {"name": "元灵防护", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/spirit_shielding_psd.vtex_c", "corrupt": false, "passive": "upgrade_spirit_bubble/modifier_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.5, 5.5, 2.5]], "fixed": [["时间范围", "3.5秒"], ["伤害临界值", "225"], ["屏障", "300"], ["屏障持续时间", "8秒"], ["元灵抗性", "15%"]]},
	upgrade_trophy_collector: {"name": "寻猎季节", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/trophy_collector_psd.vtex_c", "corrupt": false, "passive": "upgrade_trophy_collector/modifier_intrinsic_base", "stats": [["NonPlayerBonusWeaponPower", "对非英雄角色的武器伤害", "%", -15.0, -15.0, -15.0], ["BonusSprintSpeed", "疾跑速度", "米", 2.0, 14.0, 2.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 8.0, 2.0]], "fixed": [["每分钟收集的魂魄", "16"], ["最大叠加层数", "16"]]},
	upgrade_weapon_shielding: {"name": "武器防护", "cat": "vitality", "tier": 2, "icon": "panorama/images/items/vitality/weapon_shielding_psd.vtex_c", "corrupt": false, "passive": "upgrade_weapon_shielding/modifier_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.5, 5.5, 2.5]], "fixed": [["时间范围", "4秒"], ["伤害临界值", "250"], ["屏障", "300"], ["屏障持续时间", "8秒"], ["子弹抗性", "18%"]]},
	upgrade_improved_bullet_armor: {"name": "子弹坚甲", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/bullet_resilience_psd.vtex_c", "corrupt": true, "passive": "upgrade_improved_bullet_armor/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 5.0, 5.0, 20.0]], "fixed": [["子弹抗性", "35%"]]},
	upgrade_counterspell: {"name": "法术反制", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/counterspell_psd.vtex_c", "corrupt": true, "passive": "upgrade_counterspell/modifier_counterspell_watcher", "stats": [["BonusHealth", "额外生命值", "", 50.0, 200.0, 250.0], ["SpiritPowerInnate", "元灵力量", "", 5.0, 5.0, 22.0]], "fixed": [["元灵力量", "20"], ["移动速度", "1.75米"], ["增益持续时间", "6秒"], ["法术格挡持续时间", "0.8秒"]]},
	upgrade_reduce_debuff_duration: {"name": "驱散魔法", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/debuff_remover_psd.vtex_c", "corrupt": true, "passive": "upgrade_reduce_debuff_duration/modifier_intrinsic_base", "stats": [["TechResist", "元灵抗性", "%", 10.0, 30.0, 22.0]], "fixed": [["冷却", "52秒"], ["移动速度", "2米"], ["增益持续时间", "3秒"], ["治疗量", "250"]]},
	upgrade_chonky: {"name": "坚毅之心", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/fortitude_psd.vtex_c", "corrupt": true, "passive": "upgrade_chonky/modifier_apex_watcher", "stats": [["BonusHealth", "额外生命值", "", 375.0, 750.0, 1000.0]], "fixed": [["恢复延迟", "10 秒"], ["最大生命值恢复", "2.25%"], ["移动速度", "1.5米"]]},
	upgrade_fury_trance: {"name": "怒意之潮", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/fury_trance_psd.vtex_c", "corrupt": true, "passive": "upgrade_fury_trance/modifier_intrinsic_base", "stats": [["BulletLifestealPercent", "子弹吸取生命", "%", 15.0, 43.0, 36.0], ["BonusHealth", "额外生命值", "", 100.0, 210.0, 250.0], ["BaseAttackDamagePercent", "武器伤害", "%", 10.0, 10.0, 22.0]], "fixed": [["冷却", "18秒"], ["持续时间", "6.5秒"], ["射速", "32%"], ["元灵抗性", "40%"]]},
	upgrade_health_nova: {"name": "治疗之环", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/healing_nova_psd.vtex_c", "corrupt": true, "passive": "upgrade_health_nova/modifier_intrinsic_base", "stats": [["SpiritPower", "元灵力量", "", 8.0, 8.0, 30.0]], "fixed": [["冷却", "60秒"], ["总生命值恢复", "325"], ["恢复持续时间", "2秒"], ["灵氲半径", "18米"]]},
	upgrade_boxing_glove: {"name": "生命打击", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/lifestrike_psd.vtex_c", "corrupt": true, "passive": "upgrade_boxing_glove/modifier_boxing_glove", "stats": [["BonusMeleeDamagePercent", "近战伤害", "%", 16.0, 26.0, 40.0], ["BonusHealth", "额外生命值", "", 125.0, 250.0, 300.0]], "fixed": [["移动速度", "48%"], ["减速持续时间", "2.5秒"], ["近战命中时获得的治疗", "120"], ["近战击中治疗", "35%"]]},
	upgrade_rocket_booster: {"name": "升空飞跃", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/majestic_leap_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["冷却", "45秒"], ["打断冷却", "5秒"], ["空中控制", "100%"], ["空中控制", "50%"], ["移动速度", "32%"], ["减速持续时间", "2.5秒"], ["屏障", "200"], ["屏障持续时间", "8秒"]]},
	upgrade_metal_skin: {"name": "铜皮铁骨", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/metal_skin_psd.vtex_c", "corrupt": true, "passive": "upgrade_metal_skin/modifier_intrinsic_base", "stats": [["BulletResist", "子弹抗性", "%", 12.0, 17.0, 33.0]], "fixed": [["冷却", "24秒"], ["持续时间", "5秒"], ["重力比例", "20%"]]},
	upgrade_rescue_beam: {"name": "营救光束", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/rescue_beam_psd.vtex_c", "corrupt": true, "passive": "upgrade_rescue_beam/modifier_intrinsic_base", "stats": [["BonusSprintSpeed", "疾跑速度", "米", 0.75, 0.75, 3.0], ["TechRangeMultiplier", "技能距离", "%", 6.0, 26.0, 18.0], ["TechRadiusMultiplier", "半径", "%", 6.0, 26.0, 18.0]], "fixed": [["冷却", "60秒"], ["治疗量", "20%"], ["治疗间隔", "0.2秒"]]},
	upgrade_tech_purge: {"name": "元灵护体", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/spirit_resilience_psd.vtex_c", "corrupt": true, "passive": "upgrade_tech_purge/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 3.0, 3.0, 18.0]], "fixed": [["元灵抗性", "30%"]]},
	upgrade_superior_stamina: {"name": "跑酷大师", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/stamina_mastery_psd.vtex_c", "corrupt": true, "passive": "upgrade_superior_stamina/modifier_intrinsic_base", "stats": [["Stamina", "耐力", "", 2.0, 4.0, 4.0], ["StaminaCooldownReduction", "耐力恢复加快", "%", 18.0, 33.0, 45.0], ["AirMoveIncreasePercent", "空中跳跃/冲刺距离", "%", 23.0, 63.0, 50.0]], "fixed": []},
	upgrade_veil_walker: {"name": "穿幕行者", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/veil_walker_psd.vtex_c", "corrupt": true, "passive": "upgrade_veil_walker/modifier_veil_walker_watcher", "stats": [["SpiritPower", "元灵力量", "", 6.0, 31.0, 21.0], ["BonusHealth", "额外生命值", "", 125.0, 125.0, 300.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.0, 12.0, 2.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 0.0, 8.0, 3.0]], "fixed": [["淡出时间", "0.25秒"], ["有效半径", "20米"], ["隐身持续时间", "8秒"], ["移动速度", "3.5米"]]},
	upgrade_warp_stone: {"name": "传送石", "cat": "vitality", "tier": 3, "icon": "panorama/images/items/vitality/warp_stone_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["冷却", "16秒"], ["子弹抗性", "30%"], ["加成持续时间", "6秒"]]},
	upgrade_cheat_death: {"name": "幸免于难", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/cheat_death_psd.vtex_c", "corrupt": true, "passive": "upgrade_cheat_death/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 200.0, 200.0, 500.0], ["BulletResist", "子弹抗性", "%", 15.0, 15.0, 25.0]], "fixed": [["击败免疫持续时间", "4.5秒"], ["伤害降幅", "-60%"], ["受疗量", "-60%"], ["受疗量", "-60%"]]},
	upgrade_colossus: {"name": "巨人", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/colossus_psd.vtex_c", "corrupt": true, "passive": "upgrade_colossus/modifier_colossus_intrinsic", "stats": [["BonusBaseHealth", "基础生命值", "%", 25.0, 40.0, 35.0], ["BaseAttackDamagePercent", "武器伤害", "%", 15.0, 15.0, 30.0]], "fixed": [["冷却", "37秒"], ["持续时间", "7秒"], ["半径", "14米"], ["模型比例", "20%"]]},
	upgrade_divine_barrier: {"name": "神圣屏障", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/divine_barrier_psd.vtex_c", "corrupt": true, "passive": "upgrade_divine_barrier/modifier_intrinsic_base", "stats": [["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.5, 1.5, 10.0]], "fixed": [["冷却", "55秒"], ["增益持续时间", "6秒"], ["屏障", "600"], ["移动速度", "2.75米"]]},
	upgrade_diviners_kevlar: {"name": "金刚宝衫", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/diviners_kevlar_psd.vtex_c", "corrupt": true, "passive": "upgrade_diviners_kevlar/modifier_diviners_kevlar", "stats": [["BonusAbilityDurationPercent", "技能持续时间", "%", 15.0, 30.0, 30.0], ["UltimateCooldownReduction", "终极技能冷却时间减少", "%", 10.0, 10.0, 15.0]], "fixed": [["屏障", "1000"], ["增益持续时间", "20秒"]]},
	upgrade_healbuff: {"name": "治疗律动", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/healing_tempo_psd.vtex_c", "corrupt": true, "passive": "upgrade_healbuff/modifier_healbuff", "stats": [["HealAmpCastPercent", "治疗量", "%", 25.0, 35.0, 45.0], ["HealAmpRegenPercent", "生命回复增强", "%", 25.0, 35.0, 25.0], ["TechResist", "元灵抗性", "%", 10.0, 20.0, 15.0], ["BonusHealthRegen", "生命恢复", "", 6.0, 12.0, 10.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 4.0, 4.0, 10.0]], "fixed": [["射速", "35%"], ["增益持续时间", "7秒"], ["移动速度", "1.25米"]]},
	upgrade_auto_cleanse: {"name": "不屈之志", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/indomitable_psd.vtex_c", "corrupt": true, "passive": "upgrade_auto_cleanse/modifier_intrinsic_base", "stats": [["BulletResist", "子弹抗性", "%", 10.0, 24.0, 15.0], ["TechResist", "元灵抗性", "%", 10.0, 24.0, 15.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 2.0, 2.0, 8.0]], "fixed": [["冷却时间减少", "20秒"]]},
	upgrade_infuser: {"name": "灵力灌注", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/infuser_psd.vtex_c", "corrupt": true, "passive": "upgrade_infuser/modifier_intrinsic_base", "stats": [["AbilityLifestealPercentHeroPassive", "元灵吸取生命", "%", 15.0, 31.0, 22.0], ["TechResist", "元灵抗性", "%", 10.0, 20.0, 15.0], ["BonusHealth", "额外生命值", "", 100.0, 150.0, 200.0], ["TechPower", "元灵力量", "", 8.0, 8.0, 22.0]], "fixed": [["冷却", "30秒"], ["持续时间", "7秒"]]},
	upgrade_inhibitor: {"name": "抑制术", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/inhibitor_psd.vtex_c", "corrupt": true, "passive": "upgrade_inhibitor/modifier_inhibitor_proc", "stats": [["BonusHealth", "额外生命值", "", 150.0, 275.0, 450.0], ["BaseAttackDamagePercent", "武器伤害", "%", 10.0, 30.0, 25.0]], "fixed": [["减益持续时间", "5秒"], ["伤害损失", "-30%"], ["受疗量", "-40%"], ["受疗量", "-40%"]]},
	upgrade_juggernaut: {"name": "破阵之势", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/juggernaut_psd.vtex_c", "corrupt": true, "passive": "upgrade_juggernaut/juggernaut_intrinsic_modifier", "stats": [["MeleeResistPercent", "近战抗性", "%", 25.0, 40.0, 60.0], ["SlowResistancePercent", "减速抗性", "%", 50.0, 65.0, 75.0], ["BonusHealthRegen", "生命恢复", "", 15.0, 23.0, 23.0], ["BonusMoveSpeed", "移动速度", "米", 2.5, 6.0, 4.0]], "fixed": [["射速", "40%"], ["持续时间", "4秒"]]},
	upgrade_damage_recycler: {"name": "赤蟥", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/leech_psd.vtex_c", "corrupt": true, "passive": "upgrade_damage_recycler/modifier_intrinsic_base", "stats": [["AbilityLifestealPercentHero", "元灵吸血", "%", 30.0, 45.0, 52.0], ["BulletLifestealPercent", "子弹吸取生命", "%", 30.0, 45.0, 52.0], ["BonusHealth", "额外生命值", "", 180.0, 380.0, 400.0], ["BaseAttackDamagePercent", "武器伤害", "%", 12.0, 27.0, 35.0], ["TechPower", "元灵力量", "", 12.0, 27.0, 35.0]], "fixed": []},
	upgrade_phantom_strike: {"name": "幻影突袭", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/phantom_strike_psd.vtex_c", "corrupt": true, "passive": "upgrade_phantom_strike/modifier_intrinsic_base", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 15.0, 35.0, 35.0], ["TechPower", "元灵力量", "", 8.0, 30.0, 20.0]], "fixed": [["冷却", "35秒"], ["移动速度", "40%"], ["减速持续时间", "3秒"], ["撞击伤害", "75"]]},
	upgrade_deflecting_armor: {"name": "铁板重甲", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/plated_armor_psd.vtex_c", "corrupt": true, "passive": "upgrade_deflecting_armor/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 130.0, 130.0, 500.0]], "fixed": [["转向几率", "30%"], ["命中效果阻止几率", "50%"]]},
	upgrade_siphon_bullets: {"name": "虹吸弹", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/siphon_bullets_psd.vtex_c", "corrupt": true, "passive": "upgrade_siphon_bullets/modifier_siphon_bullets", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 15.0, 15.0, 40.0], ["BulletResist", "子弹抗性", "%", 10.0, 20.0, 20.0]], "fixed": [["最大叠加层数", "9999"], ["吸取持续时间", "17秒"], ["最大频率", "1.2秒"], ["英雄吸取生命", "2.5%"]]},
	upgrade_spellbreaker: {"name": "破咒护符", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/spellbreaker_psd.vtex_c", "corrupt": true, "passive": "upgrade_spellbreaker/modifier_spellbreaker", "stats": [["TechResist", "元灵抗性", "%", 18.0, 33.0, 30.0], ["StatusResistancePercent", "减益抗性", "%", 25.0, 40.0, 35.0], ["BonusHealth", "额外生命值", "", 90.0, 90.0, 250.0]], "fixed": [["伤害临界值", "175"], ["元灵伤害降低", "65%"]]},
	upgrade_unstoppable: {"name": "势不可挡", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/unstoppable_psd.vtex_c", "corrupt": true, "passive": "upgrade_unstoppable/unstoppable_modifier", "stats": [["StatusResistancePercent", "减益抗性", "%", 25.0, 40.0, 35.0], ["BonusHealth", "额外生命值", "", 125.0, 200.0, 300.0]], "fixed": [["冷却", "60秒"], ["持续时间", "5.5秒"]]},
	upgrade_surging_power: {"name": "疗愈爆发", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/vampiric_burst_psd.vtex_c", "corrupt": true, "passive": "upgrade_surging_power/modifier_intrinsic_base", "stats": [["BulletLifestealPercent", "子弹吸取生命", "%", 15.0, 31.0, 22.0], ["BulletResist", "子弹抗性", "%", 10.0, 20.0, 15.0], ["BonusHealth", "额外生命值", "", 100.0, 210.0, 175.0], ["BaseAttackDamagePercent", "武器伤害", "%", 10.0, 10.0, 19.0]], "fixed": [["冷却", "30秒"], ["持续时间", "5秒"], ["射速", "34%"], ["子弹吸取生命", "75%"], ["弹药", "75%"]]},
	upgrade_absorbing_armor: {"name": "巫师护甲", "cat": "vitality", "tier": 4, "icon": "panorama/images/items/vitality/witchmail_psd.vtex_c", "corrupt": true, "passive": "upgrade_absorbing_armor/modifier_item_bullet_armor", "stats": [["TechResist", "元灵抗性", "%", 22.0, 27.0, 35.0], ["TechPower", "元灵力量", "", 14.0, 40.0, 35.0]], "fixed": [["每次击中时的冷却时间减少", "4秒"], ["技能冷却时间减少", "7%"], ["伤害临界值", "75"]]},
	upgrade_celestial_guidance: {"name": "上界福佑", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/celestial_guidance_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "30秒"], ["最低治疗", "400"], ["治疗量", "60%"], ["半径", "999米"], ["增益持续时间", "6秒"]]},
	upgrade_cloak_of_opportunity: {"name": "机遇斗篷", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/cloak_of_opportunity_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["屏障", "500"], ["移动速度", "3米"], ["增益持续时间", "6秒"], ["势不可挡持续时间", "4秒"]]},
	upgrade_electric_slippers: {"name": "霹雳便鞋", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/electric_slippers_psd.vtex_c", "corrupt": false, "passive": "upgrade_electric_slippers/modifier_electric_slippers", "stats": [["Stamina", "耐力", "", 2.0, 4.0, 2.0], ["SlideScale", "滑行距离", "%", 80.0, 80.0, 80.0], ["SlideTurnScale", "滑铲转向", "%", 100.0, 100.0, 100.0]], "fixed": [["半径", "12米"], ["最大频率", "0.3秒"], ["伤害", "100"], ["滑行时闪避", "60"], ["滑行时射速", "60%"]]},
	upgrade_eternal_gift: {"name": "天赐之礼", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/eternal_gift_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["重生时间", "-70%"], ["增益频率", "2秒"]]},
	upgrade_nullification_aura: {"name": "否决爆发", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/nullification_aura_psd.vtex_c", "corrupt": false, "passive": "upgrade_nullification_aura/modifier_intrinsic_base", "stats": [["StatusResistancePercent", "减益抗性", "%", 40.0, 60.0, 40.0], ["BonusHealth", "额外生命值", "", 300.0, 600.0, 300.0]], "fixed": [["冷却", "18秒"], ["持续时间", "7秒"], ["终端半径", "20米"], ["伤害", "250"]]},
	upgrade_icarus_wings: {"name": "炽天使之翼", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/icarus_wings_psd.vtex_c", "corrupt": false, "passive": "upgrade_icarus_wings/modifier_icarus_wings", "stats": [["StaminaCooldownReduction", "耐力恢复加快", "%", 120.0, 150.0, 120.0], ["AirControlPercent", "空中控制", "%", 100.0, 100.0, 100.0], ["AirControlAccelPercent", "空中加速", "%", 50.0, 50.0, 50.0]], "fixed": [["空中时伤害", "40%"], ["空中时受到伤害", "-40%"], ["重力比例", "-70%"]]},
	upgrade_shadow_strike: {"name": "暗影突袭", "cat": "vitality", "tier": 5, "icon": "panorama/images/items/brawl/shadow_strike_psd.vtex_c", "corrupt": false, "passive": "upgrade_shadow_strike/modifier_intrinsic_base", "stats": [["Stamina", "耐力", "", 3.0, 4.0, 3.0], ["BonusHealth", "额外生命值", "", 350.0, 600.0, 350.0]], "fixed": [["淡出时间", "0.2秒"], ["抗性吸取", "40%"], ["每秒伤害", "125"], ["最大叠加层数", "1"], ["吸取持续时间", "6秒"]]},
	upgrade_extra_charge: {"name": "额外充能", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/extra_charge_psd.vtex_c", "corrupt": false, "passive": "upgrade_extra_charge/intrinsic", "stats": [["BonusAbilityCharges", "额外技能充能数", "", 1.0, 2.0, 1.0], ["BonusSpiritForChargedAbilities", "充能技能的额外元灵力量", "", 7.0, 14.0, 7.0]], "fixed": []},
	upgrade_improved_spirit: {"name": "灵力扩增", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/extra_spirit_psd.vtex_c", "corrupt": false, "passive": "upgrade_improved_spirit/modifier_intrinsic_base", "stats": [["TechPower", "元灵力量", "", 10.0, 20.0, 10.0]], "fixed": []},
	upgrade_goose_egg: {"name": "金鹅蛋", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/goose_egg_psd.vtex_c", "corrupt": false, "passive": "upgrade_goose_egg/modifier_intrinsic_base", "stats": [["OutgoingDamagePenaltyPercent", "伤害损失", "%", -12.0, 8.0, -12.0], ["BonusSprintSpeed", "疾跑速度", "米", 1.0, 6.0, 1.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.0, 11.0, 1.0]], "fixed": []},
	upgrade_magic_burst: {"name": "秘术爆发", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/mystic_burst_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["伤害", "40"], ["充能时间", "14秒"]]},
	upgrade_magic_reach: {"name": "秘术扩张", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/mystic_reach_psd.vtex_c", "corrupt": false, "passive": "upgrade_magic_reach/intrinsic", "stats": [["TechRangeMultiplier", "技能距离", "%", 20.0, 35.0, 20.0], ["TechRadiusMultiplier", "半径", "%", 20.0, 35.0, 20.0]], "fixed": []},
	upgrade_mystic_regeneration: {"name": "秘术愈疗", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/mystic_regen_psd.vtex_c", "corrupt": false, "passive": "upgrade_mystic_regeneration/modifier_base", "stats": [["BonusHealth", "额外生命值", "", 50.0, 200.0, 50.0]], "fixed": [["恢复", "4生命/秒"], ["恢复持续时间", "7秒"]]},
	upgrade_withering_whip: {"name": "锈蚀枪管", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/rusted_barrel_psd.vtex_c", "corrupt": false, "passive": "upgrade_withering_whip/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 60.0, 190.0, 60.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.5, 0.5, 0.5]], "fixed": [["冷却", "16秒"], ["持续时间", "5秒"], ["射速", "32%"], ["子弹抗性", "-8%"]]},
	upgrade_acolytes_glove: {"name": "大伤元气", "cat": "spirit", "tier": 1, "icon": "panorama/images/items/spirit/spirit_strike_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["元灵伤害", "40"]]},
	upgrade_arcane_surge: {"name": "秘法涌动", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/arcane_surge_psd.vtex_c", "corrupt": false, "passive": "upgrade_arcane_surge/modifier_arcane_surge", "stats": [["Stamina", "耐力", "", 1.0, 2.0, 1.0], ["StaminaCooldownReduction", "耐力恢复加快", "%", 12.0, 26.0, 12.0]], "fixed": [["技能持续时间", "15%"], ["元灵力量", "20"], ["半径", "12%"], ["技能距离", "12%"]]},
	upgrade_bullet_resist_shredder: {"name": "粉碎护甲", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/bullet_resist_shredder_psd.vtex_c", "corrupt": false, "passive": "upgrade_bullet_resist_shredder/modifier_bullet_armor_shredder_proc", "stats": [["BaseAttackDamagePercent", "武器伤害", "%", 9.0, 24.0, 9.0], ["BulletResist", "子弹抗性", "%", 9.0, 16.0, 9.0]], "fixed": [["子弹抗性", "-10%"]]},
	upgrade_cold_front: {"name": "冰天雪地", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/cold_front_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "25秒"], ["持续时间", "4秒"], ["终端半径", "10米"], ["移动速度", "48%"], ["伤害", "95"]]},
	upgrade_magic_tempo: {"name": "冷却压缩", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/improved_cooldown_psd.vtex_c", "corrupt": false, "passive": "upgrade_magic_tempo/modifier_intrinsic_base", "stats": [["CooldownReduction", "技能冷却时间减少", "%", 18.0, 28.0, 18.0]], "fixed": []},
	upgrade_arcane_extension: {"name": "余威回荡", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/duration_extender_psd.vtex_c", "corrupt": false, "passive": "upgrade_arcane_extension/intrinsic", "stats": [["BonusAbilityDurationPercent", "技能持续时间", "%", 22.0, 34.0, 22.0]], "fixed": []},
	upgrade_soaring_spirit: {"name": "灵力高涨", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/improved_spirit_psd.vtex_c", "corrupt": false, "passive": "upgrade_soaring_spirit/modifier_intrinsic_base", "stats": [["TechPower", "元灵力量", "", 18.0, 40.0, 18.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 1.5, 4.5, 1.5]], "fixed": [["额外生命值", "75"]]},
	upgrade_magic_slow: {"name": "秘术缓速", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/mystic_slow_psd.vtex_c", "corrupt": false, "passive": "upgrade_magic_slow/modifier_tech_resist_debuff_proc", "stats": [["BonusSprintSpeed", "疾跑速度", "米", 0.75, 1.75, 0.75], ["BonusHealth", "额外生命值", "", 50.0, 150.0, 50.0]], "fixed": [["移动速度", "24%"], ["冲刺距离", "-12%"]]},
	upgrade_magic_vulnerability: {"name": "秘术脆弱", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/mystic_vulnerability_psd.vtex_c", "corrupt": false, "passive": "upgrade_magic_vulnerability/modifier_intrinsic_base", "stats": [["TechResist", "元灵抗性", "%", 8.0, 16.0, 8.0]], "fixed": []},
	upgrade_quick_silver: {"name": "魔力装填", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/quicksilver_reload_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["射速", "10%"], ["增益持续时间", "12秒"], ["伤害", "44"], ["充能时间", "18秒"]]},
	upgrade_containment: {"name": "减速魔咒", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/slowing_hex_psd.vtex_c", "corrupt": false, "passive": "upgrade_containment/modifier_intrinsic_base", "stats": [["BonusSprintSpeed", "疾跑速度", "米", 0.5, 0.5, 0.5]], "fixed": [["冷却", "29秒"], ["持续时间", "3.5秒"], ["移动速度", "16%"], ["冲刺距离", "-26%"]]},
	upgrade_spirit_sap: {"name": "元灵衰竭", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/spirit_sap_psd.vtex_c", "corrupt": false, "passive": "upgrade_spirit_sap/spirit_sap_intrinsic_modifier", "stats": [["BonusHealth", "额外生命值", "", 50.0, 200.0, 50.0]], "fixed": [["冷却", "22秒"], ["持续时间", "12秒"], ["元灵抗性", "-9%"], ["元灵力量", "-30"]]},
	upgrade_suppressor: {"name": "元灵压制", "cat": "spirit", "tier": 2, "icon": "panorama/images/items/spirit/suppressor_psd.vtex_c", "corrupt": false, "passive": "upgrade_suppressor/modifier_suppressor_proc", "stats": [["BulletResist", "子弹抗性", "%", 8.0, 24.0, 8.0], ["TechPower", "元灵力量", "", 6.0, 18.0, 6.0]], "fixed": [["射速", "28%"]]},
	upgrade_rupture: {"name": "衰变", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/decay_psd.vtex_c", "corrupt": true, "passive": "upgrade_rupture/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 65.0, 155.0, 260.0], ["TechPower", "元灵力量", "", 8.0, 20.0, 30.0]], "fixed": [["冷却", "30秒"], ["持续时间", "12秒"], ["受疗量", "-55%"], ["受疗量", "-55%"], ["流失生命伤害", "1.95%每秒伤害"]]},
	upgrade_greater_withering_whip: {"name": "缴械魔咒", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/disarming_hex_psd.vtex_c", "corrupt": true, "passive": "upgrade_greater_withering_whip/modifier_intrinsic_base", "stats": [["BonusSprintSpeed", "疾跑速度", "米", 0.75, 0.75, 2.95], ["BonusHealth", "额外生命值", "", 75.0, 250.0, 250.0]], "fixed": [["冷却", "16秒"], ["持续时间", "4.25秒"]]},
	upgrade_tech_range: {"name": "强效扩张", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/greater_expansion_psd.vtex_c", "corrupt": true, "passive": "upgrade_tech_range/imbued", "stats": [["TechRangeMultiplier", "技能距离", "%", 30.0, 50.0, 50.0], ["TechRadiusMultiplier", "半径", "%", 30.0, 50.0, 50.0], ["TechResist", "元灵抗性", "%", 10.0, 20.0, 20.0]], "fixed": []},
	upgrade_target_stun: {"name": "天锤压顶", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/knockdown_psd.vtex_c", "corrupt": true, "passive": "upgrade_target_stun/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 75.0, 150.0, 225.0], ["TechRangeMultiplier", "技能距离", "%", 5.0, 11.0, 14.0], ["TechRadiusMultiplier", "半径", "%", 5.0, 11.0, 14.0]], "fixed": [["冷却", "35秒"], ["眩晕延迟", "2秒"], ["眩晕时间", "0.5秒"]]},
	upgrade_resonant_healing: {"name": "容光焕发", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/radiant_regeneration_psd.vtex_c", "corrupt": true, "passive": "upgrade_resonant_healing/modifier_base", "stats": [["BonusHealth", "额外生命值", "", 90.0, 200.0, 320.0]], "fixed": [["移动速度", "1.75米"], ["恢复", "4生命/秒"], ["恢复持续时间", "7秒"]]},
	upgrade_rapid_recharge: {"name": "火速充能", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/rapid_recharge_psd.vtex_c", "corrupt": true, "passive": "upgrade_rapid_recharge/intrinsic", "stats": [["BonusAbilityCharges", "额外技能充能数", "", 2.0, 4.0, 3.0], ["CooldownBetweenChargeReduction", "充能间隔缩短", "%", 30.0, 35.0, 50.0], ["CooldownReductionOnChargedAbilities", "充能技能的冷却时间减少", "%", 14.0, 29.0, 20.0], ["BonusSpiritForChargedAbilities", "充能技能的额外元灵力量", "", 14.0, 34.0, 25.0]], "fixed": []},
	upgrade_targeted_silence: {"name": "沉默之潮", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/silence_glyph_psd.vtex_c", "corrupt": true, "passive": "upgrade_targeted_silence/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 90.0, 165.0, 315.0]], "fixed": [["冷却", "42秒"], ["持续时间", "3秒"], ["伤害", "75"]]},
	upgrade_spirit_snatch: {"name": "元灵收割", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/spirit_snatch_psd.vtex_c", "corrupt": true, "passive": "upgrade_spirit_snatch/modifier_spirit_snatch", "stats": [["BonusMeleeDamagePercent", "近战伤害", "%", 7.0, 7.0, 25.0], ["BonusHealth", "额外生命值", "", 75.0, 75.0, 250.0]], "fixed": [["元灵伤害", "50"], ["元灵力量", "-25"]]},
	upgrade_cooldown_reduction: {"name": "超速冷却", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/superior_cooldown_psd.vtex_c", "corrupt": true, "passive": "upgrade_cooldown_reduction/modifier_intrinsic_base", "stats": [["CooldownReduction", "技能冷却时间减少", "%", 20.0, 30.0, 37.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 4.0, 10.0, 10.0]], "fixed": []},
	upgrade_imbued_duration_extender: {"name": "余威久久", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/superior_duration_psd.vtex_c", "corrupt": true, "passive": "upgrade_imbued_duration_extender/superior_duration_modifier", "stats": [["BonusAbilityDurationPercent", "技能持续时间", "%", 28.0, 40.0, 45.0], ["BulletResist", "子弹抗性", "%", 8.0, 16.0, 18.0]], "fixed": []},
	upgrade_magic_storm: {"name": "灵能涌动", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/surge_of_power_psd.vtex_c", "corrupt": true, "passive": "upgrade_magic_storm/modifier_magic_storm_watcher", "stats": [["ImbuedTechPower", "已加强技能元灵力量", "", 28.0, 60.0, 65.0]], "fixed": [["射速加成", "20%"], ["移动速度", "1.75米"], ["加速持续时间", "8秒"]]},
	upgrade_magic_shock: {"name": "重装克星", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/tankbuster_psd.vtex_c", "corrupt": true, "passive": "upgrade_magic_shock/modifier_tech_burst_proc", "stats": [["BonusHealth", "额外生命值", "", 50.0, 150.0, 125.0]], "fixed": [["当前生命值伤害", "7.5%"], ["伤害", "40"], ["充能时间", "14秒"]]},
	upgrade_tech_damage_pulse: {"name": "痛苦脉冲", "cat": "spirit", "tier": 3, "icon": "panorama/images/items/spirit/torment_pulse_psd.vtex_c", "corrupt": true, "passive": "upgrade_tech_damage_pulse/tech_pulse_auto_intrinsic", "stats": [["BonusHealth", "额外生命值", "", 100.0, 175.0, 250.0], ["MeleeResistPercent", "近战抗性", "%", 22.0, 22.0, 39.0]], "fixed": [["脉冲伤害", "25"], ["脉冲半径", "9米"]]},
	upgrade_arctic_blast: {"name": "极地冰暴", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/arctic_blast_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["冷却", "24秒"], ["终端半径", "16米"], ["移动速度", "48%"], ["减速持续时间", "4秒"], ["伤害", "175"], ["冻结持续时间", "1秒"]]},
	upgrade_boundless_spirit: {"name": "灵力无边", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/boundless_spirit_psd.vtex_c", "corrupt": true, "passive": "upgrade_boundless_spirit/modifier_intrinsic_base", "stats": [["TechPower", "元灵力量", "", 30.0, 30.0, 50.0], ["TechPowerPercent", "元灵力量", "%", 15.0, 25.0, 25.0], ["BonusHealth", "额外生命值", "", 75.0, 175.0, 200.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 4.0, 8.0, 8.0]], "fixed": []},
	upgrade_glitch: {"name": "天谴圣物", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/curse_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["冷却", "55秒"], ["持续时间", "3.25秒"], ["伤害损失", "-25%"]]},
	upgrade_ability_power_shard: {"name": "回音碎片", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/echo_shard_psd.vtex_c", "corrupt": true, "passive": "upgrade_ability_power_shard/modifier_intrinsic_base", "stats": [["TechResist", "元灵抗性", "%", 5.0, 10.0, 20.0], ["BulletResist", "子弹抗性", "%", 5.0, 10.0, 20.0]], "fixed": [["冷却", "30秒"], ["已加强技能冷却时间", "100%"]]},
	upgrade_escalating_exposure: {"name": "伤上加伤", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/escalating_exposure_psd.vtex_c", "corrupt": true, "passive": "upgrade_escalating_exposure/modifier_proc_watcher", "stats": [["TechResist", "元灵抗性", "%", 17.0, 25.0, 30.0]], "fixed": [["最大频率", "0.7秒"], ["每层元灵提升", "4.5%"], ["最大叠加层数", "12"]]},
	upgrade_self_bubble: {"name": "身躯虚化", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/ethereal_shift_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["冷却", "37秒"], ["持续时间", "4秒"], ["增益持续时间", "5秒"], ["元灵抗性", "30%"], ["元灵力量", "20"], ["漂浮速度", "2.5米"], ["移动速度", "3米"]]},
	upgrade_focus_lens: {"name": "聚焦透镜", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/focus_lens_psd.vtex_c", "corrupt": true, "passive": "upgrade_focus_lens/modifier_intrinsic_base", "stats": [["BonusFireRate", "射速", "%", 10.0, 30.0, 15.0]], "fixed": [["冷却", "40秒"], ["持续时间", "4.5秒"], ["结束后伤害", "35%"], ["元灵抗性", "-9%"], ["元灵力量", "-30"], ["抗性降低持续时间", "12秒"]]},
	upgrade_ultimate_burst: {"name": "雷鸣卷轴", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/lightning_scroll_psd.vtex_c", "corrupt": true, "passive": "upgrade_ultimate_burst/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 50.0, 150.0, 325.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.75, 5.75, 3.0]], "fixed": [["伤害", "150"], ["移动速度", "64%"], ["眩晕时间", "0.75秒"], ["造成效果前延迟", "3秒"], ["冲刺距离", "-12%"]]},
	upgrade_magic_carpet: {"name": "魔毯", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/magic_carpet_psd.vtex_c", "corrupt": true, "passive": "upgrade_magic_carpet/modifier_intrinsic_base", "stats": [["BonusAbilityDurationPercent", "技能持续时间", "%", 15.0, 30.0, 30.0], ["TechPower", "元灵力量", "", 14.0, 60.0, 30.0], ["BonusHealth", "额外生命值", "", 125.0, 125.0, 225.0]], "fixed": [["冷却", "32秒"], ["持续时间", "12秒"], ["召唤持续时间", "1.3秒"], ["空中控制", "25%"], ["重力比例", "-15%"]]},
	upgrade_ethereal_bullets: {"name": "水银重弹", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/mercurial_magnum_psd.vtex_c", "corrupt": true, "passive": "upgrade_ethereal_bullets/modifier_intrinsic_base", "stats": [["BonusClipSizePercent", "最大弹药量", "%", 20.0, 80.0, 60.0], ["TechPower", "元灵力量", "", 7.0, 22.0, 30.0]], "fixed": [["射速", "22%"], ["增益持续时间", "12秒"], ["伤害", "60"], ["装填的子弹数", "100%"], ["充能时间", "14秒"], ["基础子弹伤害", "20%"]]},
	upgrade_mystic_reverb: {"name": "秘术余波", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/mystic_reverb_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["半径", "16米"], ["元灵吸取生命", "8%"], ["移动速度", "32%"], ["最大生命值伤害", "10%"]]},
	upgrade_ability_refresher: {"name": "刷新环", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/refresher_psd.vtex_c", "corrupt": true, "passive": "", "stats": [], "fixed": [["冷却", "300秒"], ["元灵抗性", "14%"], ["子弹抗性", "15%"]]},
	upgrade_discord: {"name": "敌之灾患", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/scourge_psd.vtex_c", "corrupt": true, "passive": "upgrade_discord/modifier_intrinsic_base", "stats": [["BonusHealth", "额外生命值", "", 100.0, 225.0, 300.0]], "fixed": [["冷却", "35秒"], ["持续时间", "10秒"], ["每秒最大生命值", "2.3%"], ["灵氲半径", "10米"], ["元灵抗性", "40%"], ["减益抗性", "20%"]]},
	upgrade_spirit_burn: {"name": "元灵燃烧", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/spirit_burn_psd.vtex_c", "corrupt": true, "passive": "upgrade_spirit_burn/modifier_proc_watcher", "stats": [["TechRangeMultiplier", "技能距离", "%", 6.0, 18.0, 18.0], ["TechRadiusMultiplier", "半径", "%", 6.0, 18.0, 18.0]], "fixed": [["爆炸伤害", "50"], ["爆炸半径", "3米"], ["每秒伤害", "24"], ["减益持续时间", "7秒"], ["受疗量", "-70%"], ["受疗量", "-70%"], ["免疫持续时间", "20秒"]]},
	upgrade_transcendent_cooldown: {"name": "超凡冷却", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/transcendent_cooldown_psd.vtex_c", "corrupt": true, "passive": "upgrade_transcendent_cooldown/modifier_intrinsic_base", "stats": [["CooldownReduction", "技能冷却时间减少", "%", 25.0, 40.0, 37.0], ["ItemCooldownReduction", "物品冷却时间减少", "%", 25.0, 35.0, 40.0], ["OutOfCombatHealthRegen", "脱离战斗后恢复", "", 4.0, 14.0, 10.0]], "fixed": []},
	upgrade_aoe_root: {"name": "雷织漩涡", "cat": "spirit", "tier": 4, "icon": "panorama/images/items/spirit/vortex_web_psd.vtex_c", "corrupt": true, "passive": "upgrade_aoe_root/modifier_intrinsic_base", "stats": [["TechRangeMultiplier", "技能距离", "%", 8.0, 18.0, 20.0], ["TechRadiusMultiplier", "半径", "%", 8.0, 18.0, 20.0], ["BonusSprintSpeed", "疾跑速度", "米", 0.75, 9.75, 5.0]], "fixed": [["冷却", "42秒"], ["持续时间", "4秒"], ["捕获半径", "12米"], ["束缚持续时间", "0.5秒"], ["移动速度", "28%"], ["冲刺距离", "-36%"]]},
	upgrade_shivas_bracelet: {"name": "寒霜护符", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/frostbite_psd.vtex_c", "corrupt": false, "passive": "upgrade_shivas_bracelet/modifier_shivas_bracelet_watcher", "stats": [["ImbuedCooldownReduction", "已加强技能冷却时间减少", "%", 50.0, 65.0, 50.0], ["ImbuedTechPower", "已加强技能元灵力量", "", 70.0, 110.0, 70.0]], "fixed": [["伤害", "200"], ["冻结持续时间", "1秒"]]},
	upgrade_patrons_blessing: {"name": "秘术管道", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/patrons_blessing_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["半径", "25米"], ["技能距离", "40%"], ["半径", "40%"], ["技能冷却时间减少", "40%"], ["友军百分比", "50%"], ["治疗量", "700"], ["治疗半径", "35米"]]},
	upgrade_mystical_piano: {"name": "神秘钢琴", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/mystical_piano_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "23秒"], ["持续时间", "1.7秒"], ["眩晕延迟", "1.7秒"], ["眩晕时间", "2秒"], ["发呆持续时间", "2秒"], ["半径", "12米"]]},
	upgrade_omnicharge_pendant: {"name": "跃升之印", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/omnicharge_pendant_psd.vtex_c", "corrupt": false, "passive": "upgrade_omnicharge_pendant/modifier_intrinsic_base", "stats": [["CooldownBetweenChargeReduction", "充能间隔缩短", "%", 70.0, 75.0, 70.0], ["BonusSpiritForChargedAbilities", "充能技能的额外元灵力量", "", 50.0, 80.0, 50.0]], "fixed": [["非充能的技能", "2"]]},
	upgrade_prism_blast: {"name": "棱镜冲击", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/prism_blast_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "40秒"], ["持续时间", "6秒"], ["光束长度", "30米"], ["光束宽度", "2.9米"], ["每秒伤害", "270"], ["漂浮速度", "2.5米"]]},
	upgrade_shrink_ray: {"name": "缩小射线", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/shrink_ray_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "30秒"], ["缩小持续时间", "60秒"], ["模型比例", "-50%"]]},
	upgrade_unstable_concoction: {"name": "不稳定化合物", "cat": "spirit", "tier": 5, "icon": "panorama/images/items/brawl/unstable_concoction_psd.vtex_c", "corrupt": false, "passive": "", "stats": [], "fixed": [["冷却", "25秒"], ["持续时间", "4秒"], ["移动速度", "10米"], ["额外生命值", "3000"], ["武器伤害", "150%"], ["最大生命值伤害", "30%"], ["眩晕时间", "3秒"], ["半径", "22米"]]},
};
window.ChaosItemEffects = {
	upgrade_colossus: {"name": "巨人", "icon": "panorama/images/items/vitality/colossus_psd.vtex_c", "modifier": "upgrade_colossus/modifier_colossus_active", "values": [["BuffBulletResist", "子弹抗性", "%", 35.0, 45.0], ["BuffTechResist", "元灵抗性", "%", 35.0, 45.0], ["BonusMeleeDamagePercent", "近战伤害", "%", 30.0, 30.0], ["ModelScaleGrowth", "体型", "×", 1.2, 1.4], ["SlowPercent", "附近敌人减速", "%", 24.0, 24.0], ["GroundDashReductionPercent", "冲刺距离", "%", -22.0, -22.0]], "special": "", "debuff": false},
	upgrade_shrink_ray: {"name": "缩小射线", "icon": "panorama/images/items/brawl/shrink_ray_psd.vtex_c", "modifier": "upgrade_shrink_ray/modifier_shrink_ray", "values": [["BonusMoveSpeed", "移动速度", "m", 5.0, 7.0], ["BonusFireRate", "射速", "%", 20.0, 40.0], ["ModelScaleGrowth", "体型", "×", 0.5, 0.35]], "special": "", "debuff": false},
	upgrade_metal_skin: {"name": "铜皮铁骨", "icon": "panorama/images/items/vitality/metal_skin_psd.vtex_c", "modifier": "upgrade_metal_skin/modifier_citadel_metal_skin", "values": [["ActiveMoveSpeedPenalty", "移动速度", "m", -1.5, 5.0], ["GroundDashReductionPercent", "冲刺距离", "%", -20.0, 40.0]], "special": "免疫子弹伤害", "debuff": false},
	upgrade_unstoppable: {"name": "势不可挡", "icon": "panorama/images/items/vitality/unstoppable_psd.vtex_c", "modifier": "upgrade_unstoppable/modifier_unstoppable", "values": [], "special": "免疫控制效果", "debuff": false},
	upgrade_return_fire: {"name": "回应射击", "icon": "panorama/images/items/vitality/return_fire_psd.vtex_c", "modifier": "upgrade_return_fire/modifier_armor_return_fire", "values": [["BulletDamageReflectedPct", "反弹子弹伤害", "%", 65.0, 90.0], ["SpiritDamageReflectedPct", "反弹元灵伤害", "%", 25.0, 40.0]], "special": "把受到的伤害反弹给攻击者", "debuff": false},
	upgrade_dps_aura: {"name": "英雄光环", "icon": "panorama/images/items/weapon/heroic_aura_psd.vtex_c", "modifier": "upgrade_dps_aura/modifier_dps_aura_active", "values": [["BonusFireRate", "射速", "%", 26.0, 60.0], ["ActiveBonusMoveSpeed", "移动速度", "m", 2.25, 5.25]], "special": "35 米内的队友也有", "debuff": false},
	upgrade_silencer: {"name": "沉默子弹", "icon": "panorama/images/items/weapon/silencer_psd.vtex_c", "modifier": "upgrade_silencer/modifier_silencer_proc_active", "values": [["EMPDuration", "沉默时间", "秒", 2.0, 2.0]], "special": "子弹命中会沉默敌人", "debuff": false},
	upgrade_infuser: {"name": "灵力灌注", "icon": "panorama/images/items/vitality/infuser_psd.vtex_c", "modifier": "upgrade_infuser/modifier_infuser", "values": [["BonusSpirit", "元灵力量", "", 30.0, 60.0], ["AbilityLifestealPercentHero", "元灵吸血", "%", 75.0, 75.0]], "special": "", "debuff": false},
	upgrade_blood_tribute: {"name": "殷红贡礼", "icon": "panorama/images/items/weapon/blood_tribute_psd.vtex_c", "modifier": "upgrade_blood_tribute/modifier_blood_tribute", "values": [["BonusFireRate", "射速", "%", 35.0, 65.0], ["StatusResistancePercent", "减益抗性", "%", 35.0, 35.0], ["BonusMoveSpeed", "移动速度", "m", 2.0, 2.0]], "special": "", "debuff": false},
	upgrade_fleetfoot_boots: {"name": "轻盈飞步", "icon": "panorama/images/items/weapon/fleetfoot_psd.vtex_c", "modifier": "upgrade_fleetfoot_boots/modifier_fleetfoot_boots", "values": [["ActiveBonusMoveSpeed", "移动速度", "m", 3.0, 6.0], ["SlowResistancePercent", "减速抗性", "%", 40.0, 70.0]], "special": "", "debuff": false},
	upgrade_fury_trance: {"name": "怒意之潮", "icon": "panorama/images/items/vitality/fury_trance_psd.vtex_c", "modifier": "upgrade_fury_trance/modifier_fury_trance", "values": [["ActiveBonusMoveSpeed", "移动速度", "m", 1.5, 1.5], ["MoveWhileShootingSpeedPenaltyReductionPercent", "开火时移速惩罚减少", "%", 100.0, 100.0]], "special": "", "debuff": false},
	upgrade_celestial_guidance: {"name": "上界福佑", "icon": "panorama/images/items/brawl/celestial_guidance_psd.vtex_c", "modifier": "upgrade_celestial_guidance/modifier_celestial_guidance", "values": [["StaminaCooldownReduction", "耐力恢复加快", "%", 100.0, 100.0], ["BuffMoveSpeedBonus", "移动速度", "m", 5.0, 5.0]], "special": "", "debuff": false},
	upgrade_greater_withering_whip: {"name": "缴械魔咒", "icon": "panorama/images/items/spirit/disarming_hex_psd.vtex_c", "modifier": "upgrade_greater_withering_whip/upgrade_greater_withering_whip_debuff", "values": [["BulletArmorReduction", "子弹抗性", "%", -13.0, -20.0]], "special": "被缴械，不能开枪", "debuff": true},
	upgrade_targeted_silence: {"name": "沉默之潮", "icon": "panorama/images/items/spirit/silence_glyph_psd.vtex_c", "modifier": "upgrade_targeted_silence/modifier_citadel_silenced", "values": [], "special": "被沉默，不能放技能", "debuff": true},
};

// Events that can't run together (the plugin's own conflict table).
window.ChaosConflicts = [
	["enhanced_shop", "corrupted_shop"],
	["ability_shuffle", "werewolf", "goo_ball", "hotel", "hero_copy", "plants_zombies", "lash_kit"],
	["shrink", "giants_tiny"],
	["melee_fists", "duplicate_items"],
	["melee_fists", "legendary_item", "seraphim_wings"],
	["melee_fists", "stealth"],
	["no_cooldown", "werewolf", "goo_ball"],
];

// The editor works in terms of player choices. The plugin, old saves and
// timed event pool still use individual event IDs. Each option replaces
// only its own alternatives, e.g. a shop version never turns off rebuy.
window.ChaosRules = (() => {
	const groups = [
		{ key: "skills", title: tx("技能组"), cat: "ability", desc: tx("可换整套技能，也可逐个混搭，分别设置冷却上限"),
			options: { hero_copy: tx("全员共用"), plants_zombies: tx("按队分配") }, legacy: ["lash_kit"] },
		{ key: "no_cooldown", title: tx("技能冷却与增益"), cat: "ability", desc: tx("普通主动技能冷却上限 0.1 秒，指定引导、地形与强化可持续，刷新环和回音碎片保留原冷却") },
		{ key: "rapid_stamina", title: tx("耐力恢复"), cat: "ability", desc: tx("大幅加快全员耐力恢复") },
		{ key: "shop", title: tx("商店与背包"), cat: "item", desc: tx("不选版本就用原版，重购和槽位可独立开启"),
			options: { enhanced_shop: tx("加强版"), corrupted_shop: tx("异化版") },
			toggles: { duplicate_items: tx("重复购买"), all_flex_slots: tx("解锁弹性槽位") } },
		{ key: "legendary_item", title: tx("随机传说"), cat: "item", desc: tx("每人独立抽取传说物品") },
		// Only surface these when editing a saved preset that still uses them.
		{ key: "seraphim_wings", title: tx("炽天使之翼（旧版）"), cat: "item", existingOnly: true },
		{ key: "melee_fists", title: tx("近战套装（旧版）"), cat: "item", existingOnly: true },
		{ key: "size", title: tx("玩家体型"), cat: "world", desc: tx("全员统一缩小或放大，也可以让两队一大一小"),
			options: { shrink: tx("全员缩小"), giants_tiny: tx("两队不同") } },
		{ key: "stealth", title: tx("隐身与显形"), cat: "world", desc: tx("全员隐身，攻击或施放技能后短暂显形") },
		{ key: "rift_troopers", title: tx("兵线替换"), cat: "world", desc: tx("双方小兵全部换成裂隙兵") },
	];
	const byId = new Map();
	for (const g of groups) {
		g.ids = g.options ? [...Object.keys(g.options), ...Object.keys(g.toggles || {})] : [g.key];
		for (const id of [...g.ids, ...(g.legacy || [])]) byId.set(id, g);
	}
	const group = id => byId.get(id);
	const active = (m, g) => m.rules.filter(id => group(id) === g);
	const selected = m => [...new Set(m.rules.map(group).filter(Boolean))];
	const sameOption = (id, other) => {
		const g = group(id);
		return id === other || (g && g === group(other) && !g.toggles?.[id] && !g.toggles?.[other]);
	};
	const conflicts = (m, id) => m.rules.filter(other => !sameOption(id, other)
		&& window.ChaosConflicts.some(set => set.includes(id) && set.includes(other)));
	function choose(m, id) {
		const g = group(id);
		if (!g || g.existingOnly || !g.ids.includes(id) || conflicts(m, id).length) return;
		const index = m.rules.findIndex(other => sameOption(id, other));
		if (index < 0) m.rules.push(id);
		else m.rules.splice(index, 1, id);
		if (id === "plants_zombies" && !m.params.plants_zombies.teams) {
			// On a new team setup each player keeps any unassigned slots.
			const base = m.params.hero_copy;
			const side = () => ({
				slots: base.slots.map(slot => slot || base.hero),
				cooldowns: [...base.cooldowns],
			});
			m.params.plants_zombies.teams = [side(), side()];
		}
	}
	function chooseOption(m, g, value) {
		if (!g?.options) return;
		if (value === "") {
			m.rules = m.rules.filter(id => !Object.hasOwn(g.options, id));
			return;
		}
		const id = value === "grow" ? "shrink" : value;
		if (!Object.hasOwn(g.options, id) || conflicts(m, id).length) return;
		if (id === "shrink") sizeDirection(m, value === "grow");
		choose(m, id);
	}
	function remove(m, g) {
		m.rules = m.rules.filter(id => group(id) !== g);
	}
	function upgrade(m) {
		// Upgrade saved rules without changing the timed events.
		const i = m.rules.indexOf("lash_kit");
		if (i >= 0) {
			m.rules[i] = "hero_copy";
			Object.assign(m.params.hero_copy, { hero: "hero_lash", slots: ["", "", "", ""], cooldown: m.params.lash_kit.cooldown });
		}
		const copy = m.params.hero_copy;
		// Old shared caps never affected an untouched slot or the ultimate.
		if (copy.cooldown != null) {
			copy.cooldowns = copy.slots.map((h, k) => k < 3 && (h || !partialKit(copy)) ? copy.cooldown : 0);
		}
		delete copy.cooldown;
		delete copy.maxLevel;
		const p = m.params.plants_zombies;
		delete p.swap;
		for (const team of p.teams || []) delete team.maxLevel;
		if (m.rules.includes("plants_zombies") && !p.teams) {
			p.teams = [
				{ slots: ["", "hero_necro", "", "hero_necro"], cooldowns: [0, p.zombie, 0, p.zombie] },
				{ slots: ["hero_forge", "", "hero_forge", ""], cooldowns: [p.turret, 0, p.wall, 0] },
			];
		}
	}
	const emptyTeams = m => m.rules.includes("plants_zombies") && m.params.plants_zombies.teams?.every(t => !t.slots.some(Boolean) && !t.cooldowns.some(Boolean));
	// Both directions share the saved uniform scale and the same event conflicts.
	function sizeDirection(m, grow) {
		const p = m.params.shrink;
		if ((p.scale > 1) !== grow) p.scale = grow ? 1.5 : 0.5;
	}
	const partialKit = p => !p.hero && p.slots.some(Boolean);
	return { groups, group, active, selected, conflicts, choose, chooseOption, remove, upgrade, emptyTeams, sizeDirection, partialKit };
})();

// The editor knows the starting pool, not the live pawns, running events or draw history.
window.ChaosEventPool = (() => {
	const defaults = { weight: 10, boost: 3 };
	const categories = Object.keys(window.ChaosCategories);
	function entries(mode) {
		const rows = window.ChaosEvents.map(event => {
			const setting = mode.random.pool[event.id];
			const conflict = mode.rules.find(id => id === event.id || window.ChaosConflicts.some(group =>
				group.includes(event.id) && group.includes(id)));
			const selected = !conflict && setting.enabled && setting.weight > 0;
			return { event, setting, conflict, selected };
		});
		const live = rows.filter(r => r.selected);
		const total = live.reduce((sum, r) => sum + r.setting.weight, 0);
		for (const row of rows) row.share = row.selected ? row.setting.weight / total : 0;
		return { rows, live, total };
	}
	function enable(row, enabled) {
		if (row.conflict) return;
		row.setting.enabled = enabled;
		if (enabled && !row.setting.weight) row.setting.weight = defaults.weight;
	}
	function weight(row, value) {
		if (row.conflict) return;
		row.setting.weight = Math.min(100, Math.max(0, Math.round(value)));
		enable(row, row.setting.weight > 0);
	}
	function resetWeights(mode) {
		for (const row of entries(mode).rows)
			if (!row.conflict) row.setting.weight = defaults.weight;
		mode.random.boost = defaults.boost;
	}
	// Never reset whole-match-only settings such as team kits or slot caps.
	function fields(id) {
		if (id === "shrink" || id === "legendary_item") return [];
		return Object.keys(window.ChaosRuleParams[id] || {}).filter(k => k !== "cooldowns");
	}
	function changed(mode, id) {
		return fields(id).some(key => JSON.stringify(mode.params[id][key]) !== JSON.stringify(window.ChaosRuleParams[id][key]));
	}
	function reset(mode, id) {
		for (const key of fields(id)) mode.params[id][key] = structuredClone(window.ChaosRuleParams[id][key]);
	}
	return { defaults, categories, entries, enable, weight, resetWeights, fields, changed, reset };
})();

// A summary only represents active settings. Keep dormant choices in the draft for later.
window.ChaosPreview = (() => {
	function match(m) {
		const { match, brawl } = m, street = m.base === "streetBrawl";
		const season = street ? brawl : match;
		const activity = window.ChaosBrawl.christmas(season);
		const notes = [
			street && window.ChaosBrawl.modified(brawl) && tx("已修改权重"),
			activity && (!street && Object.keys(match.BrokerWeights || {}).length ? tx("圣诞模式（已改权重）") : tx("圣诞模式")),
			street && brawl.CorruptionMode && tx("物品异化"),
			!match.lockHeroes && tx("可换英雄"),
			match.duplicateHeroes && tx("允许重复英雄"),
			!match.intro && tx("跳过开场"),
		].filter(Boolean);
		const setup = street ? [tx`每回合 ${brawl.Hands} 轮`, brawl.Picks === 2 ? tx("三选二") : tx("三选一"),
			brawl.UnlimitedRerolls ? tx("无限重掷") : tx`${brawl.Rerolls} 次重掷`].join(" · ")
			: match.warmup ? tx`热身 ${match.warmup} 秒` : tx("跳过热身");
		return { title: street ? tx("街头乱斗") : tx("标准模式"), setup, notes };
	}
	function random(m) {
		if (!m.random.on && !m.bonus.on) return null;
		const { entries, defaults } = window.ChaosEventPool;
		const { live } = entries(m);
		return {
			count: live.length,
			weighted: live.length > 0 && (m.random.boost !== defaults.boost || live.some(r => r.setting.weight !== defaults.weight)),
			names: live.length <= 3 ? live.map(r => r.event.title) : [],
		};
	}
	// The last tile opens the full list. Always keep the item being edited in view.
	function tiles(items, selected) {
		if (items.length <= 10) return items;
		const visible = items.slice(0, 9);
		const current = items.find(e => e.item === selected);
		if (current && !visible.includes(current)) visible[visible.length - 1] = current;
		return visible;
	}
	return { match, random, tiles };
})();
window.ChaosSizeSides = [
	{ key: "giant", name: tx("巨人方"), item: "upgrade_colossus" },
	{ key: "tiny", name: tx("小人方"), item: "upgrade_shrink_ray" },
];
// Only compare with the mode defaults, not with the shop's version of the item.
window.ChaosSizeChanges = params => window.ChaosSizeSides.flatMap(({ key, name, item }) => {
	const fx = window.ChaosEffectItems[item], defaults = window.ChaosRuleParams.giants_tiny[key];
	return [...fx.values, ...(fx.extras || [])].flatMap(([stat, label, unit]) => {
		const before = defaults[stat], value = params[key][stat] ?? before;
		return value === before ? [] : [{ key, name, stat, label, unit, before, value }];
	});
});

// Start with a normal match. Every draft owns its own pool and parameters.
window.ChaosNewMode = (id, title) => ({
	id, title, desc: "", rules: [], items: [],
	random: {
		on: false, interval: 30, first: 30, boost: window.ChaosEventPool.defaults.boost,
		pool: Object.fromEntries(window.ChaosEvents.map(e => [e.id, { enabled: true, weight: window.ChaosEventPool.defaults.weight }])),
	},
	params: structuredClone(window.ChaosRuleParams),
	bonus: { on: false, duration: 180 },
	match: { warmup: 25, lockHeroes: true, intro: true, duplicateHeroes: false },
});

// No override means the current game's original distribution, including rerolls.
// Broker stock (build 6942). Kept out of ordinary drafts and direct item grants.
window.ChaosBrokerItems = {
	upgrade_charity_kettle: {"name": "慈善水壶", "tier": 1, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/charity_kettle_psd.vtex_c", "noBrawl": true},
	upgrade_christmas_cracker: {"name": "圣诞拉炮", "tier": 1, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/christmas_cracker_psd.vtex_c"},
	upgrade_gingerbread_man: {"name": "姜饼人", "tier": 1, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/gingerbread_man_psd.vtex_c"},
	upgrade_hand_warmers: {"name": "暖手宝", "tier": 1, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/hand_warmers_psd.vtex_c"},
	upgrade_icicle_rounds: {"name": "冰锥弹", "tier": 1, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/icicle_rounds_psd.vtex_c"},
	upgrade_jack_in_the_box: {"name": "惊吓盒", "tier": 1, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/jack_in_the_box_psd.vtex_c"},
	upgrade_lump_of_coal: {"name": "煤块", "tier": 1, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/lump_of_coal_psd.vtex_c"},
	upgrade_no_peeking: {"name": "不许偷看", "tier": 1, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/no_peeking_psd.vtex_c", "noBrawl": true},
	upgrade_peppermint: {"name": "薄荷糖", "tier": 1, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/peppermint_psd.vtex_c"},
	upgrade_snow_boots: {"name": "雪地靴", "tier": 1, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/snow_boots_psd.vtex_c"},
	upgrade_snow_day: {"name": "下雪天", "tier": 1, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/snow_day_psd.vtex_c", "restricted": true},
	upgrade_stocking_stuffer: {"name": "圣诞袜礼物", "tier": 1, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/stocking_stuffer_psd.vtex_c"},
	upgrade_sugar_cookie: {"name": "糖饼干", "tier": 1, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/sugar_cookie_psd.vtex_c"},
	upgrade_wind_up_toy: {"name": "发条玩具", "tier": 1, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/wind_up_toy_psd.vtex_c"},
	upgrade_advent_calendar: {"name": "倒数日历", "tier": 2, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/advent_calendar_psd.vtex_c"},
	upgrade_boxing_day: {"name": "节礼日", "tier": 2, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/boxing_day_psd.vtex_c"},
	upgrade_christmas_morning: {"name": "圣诞清晨", "tier": 2, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/christmas_morning_psd.vtex_c", "noBrawl": true},
	upgrade_dash_away_all: {"name": "归心似箭", "tier": 2, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/dash_away_all_psd.vtex_c"},
	upgrade_gift_exchange: {"name": "礼物交换", "tier": 2, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/gift_exchange_psd.vtex_c"},
	upgrade_gift_of_the_magi: {"name": "麦琪的礼物", "tier": 2, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/gift_of_the_magi_psd.vtex_c"},
	upgrade_icicle_drop: {"name": "冰柱", "tier": 2, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/icicle_drop_psd.vtex_c"},
	upgrade_return_to_sender: {"name": "原物奉还", "tier": 2, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/return_to_sender_psd.vtex_c"},
	upgrade_santas_workshop: {"name": "圣诞老人的工坊", "tier": 2, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/santas_workshop_psd.vtex_c"},
	upgrade_six_geese_a_laying: {"name": "六只下蛋的鹅", "tier": 2, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/six_geese_a_laying_psd.vtex_c", "noBrawl": true},
	upgrade_sleigh_bell: {"name": "雪橇铃铛", "tier": 2, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/sleigh_bell_psd.vtex_c"},
	upgrade_snow_shovel: {"name": "雪铲", "tier": 2, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/snow_shovel_psd.vtex_c"},
	upgrade_snowblind: {"name": "雪盲", "tier": 2, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/snowblind_psd.vtex_c", "restricted": true},
	upgrade_spiked_eggnog: {"name": "加料蛋奶酒", "tier": 2, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/spiked_eggnog_psd.vtex_c"},
	upgrade_wish_you_were_here: {"name": "愿你在此", "tier": 2, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/wish_you_were_here_psd.vtex_c"},
	upgrade_yule_log: {"name": "圣诞柴", "tier": 2, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/yule_log_psd.vtex_c"},
	upgrade_christmas_miracle: {"name": "圣诞奇迹", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/christmas_miracle_psd.vtex_c"},
	upgrade_christmas_snare: {"name": "圣诞陷阱", "tier": 3, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/christmas_snare_psd.vtex_c"},
	upgrade_home_for_christmas: {"name": "圣诞归家", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/home_for_christmas_psd.vtex_c", "noBrawl": true},
	upgrade_jolly_old_elf: {"name": "快乐老精灵", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/jolly_old_elf_psd.vtex_c"},
	upgrade_naughty_list: {"name": "淘气名单", "tier": 3, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/naughty_list_psd.vtex_c", "noBrawl": true},
	upgrade_new_years_countdown: {"name": "新年倒计时", "tier": 3, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/new_years_countdown_psd.vtex_c"},
	upgrade_north_wind: {"name": "北风", "tier": 3, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/north_wind_psd.vtex_c", "restricted": true},
	upgrade_not_a_snowman: {"name": "不是雪人", "tier": 3, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/not_a_snowman_psd.vtex_c"},
	upgrade_nutcracker: {"name": "胡桃夹子", "tier": 3, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/nutcracker_psd.vtex_c"},
	upgrade_rolling_snowball: {"name": "滚雪球", "tier": 3, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/rolling_snowball_psd.vtex_c"},
	upgrade_santas_sleigh: {"name": "圣诞老人的雪橇", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/santas_sleigh_psd.vtex_c"},
	upgrade_scrooges_ledger: {"name": "吝啬鬼的账簿", "tier": 3, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/scrooges_ledger_psd.vtex_c", "noBrawl": true},
	upgrade_secret_santa: {"name": "神秘圣诞老人", "tier": 3, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/secret_santa_psd.vtex_c", "noBrawl": true, "restricted": true},
	upgrade_snow_angel: {"name": "雪天使", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/snow_angel_psd.vtex_c"},
	upgrade_static_sweater: {"name": "静电毛衣", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/static_sweater_psd.vtex_c"},
	upgrade_stroke_of_midnight: {"name": "午夜钟声", "tier": 3, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/stroke_of_midnight_psd.vtex_c"},
	upgrade_two_turtle_doves: {"name": "两只斑鸠", "tier": 3, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/two_turtle_doves_psd.vtex_c"},
	upgrade_warm_mittens: {"name": "保暖手套", "tier": 3, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/warm_mittens_psd.vtex_c"},
	upgrade_white_elephant: {"name": "白象", "tier": 3, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/white_elephant_psd.vtex_c", "noBrawl": true, "restricted": true},
	upgrade_candy_cane_hook: {"name": "拐杖糖钩", "tier": 4, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/candy_cane_hook_psd.vtex_c"},
	upgrade_christmas_truce: {"name": "圣诞休战", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/christmas_truce_psd.vtex_c"},
	upgrade_deep_freeze_rounds: {"name": "深冻弹", "tier": 4, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/deep_freeze_rounds_psd.vtex_c"},
	upgrade_eight_maids_a_milking: {"name": "八位挤奶女工", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/eight_maids_a_milking_psd.vtex_c"},
	upgrade_ghost_of_christmas_past: {"name": "昔日圣诞幽灵", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/ghost_of_christmas_past_psd.vtex_c"},
	upgrade_ghost_of_christmas_present: {"name": "今日圣诞幽灵", "tier": 4, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/ghost_of_christmas_present_psd.vtex_c"},
	upgrade_ghost_of_christmas_yet_to_come: {"name": "未来圣诞幽灵", "tier": 4, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/ghost_of_christmas_yet_to_come_psd.vtex_c", "noBrawl": true},
	upgrade_krampusnacht: {"name": "坎普斯之夜", "tier": 4, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/krampusnacht_psd.vtex_c"},
	upgrade_letter_to_santa: {"name": "给圣诞老人的信", "tier": 4, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/letter_to_santa_psd.vtex_c", "noBrawl": true},
	upgrade_long_winters_nap: {"name": "冬日长眠", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/long_winters_nap_psd.vtex_c"},
	upgrade_mistletoe: {"name": "槲寄生", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/mistletoe_psd.vtex_c"},
	upgrade_popgun: {"name": "玩具气枪", "tier": 4, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/popgun_psd.vtex_c"},
	upgrade_santas_suit: {"name": "圣诞老人套装", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/santas_suit_psd.vtex_c"},
	upgrade_second_helpings: {"name": "再来一份", "tier": 4, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/second_helpings_psd.vtex_c"},
	upgrade_shake_the_globe: {"name": "摇晃水晶球", "tier": 4, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/shake_the_globe_psd.vtex_c", "restricted": true},
	upgrade_star_of_wonder: {"name": "奇迹之星", "tier": 4, "cat": "spirit", "icon": "panorama/images/items/seasonal/christmas/star_of_wonder_psd.vtex_c"},
	upgrade_to_all_a_good_night: {"name": "祝大家晚安", "tier": 4, "cat": "weapon", "icon": "panorama/images/items/seasonal/christmas/to_all_a_good_night_psd.vtex_c"},
	upgrade_ugly_sweater: {"name": "丑毛衣", "tier": 4, "cat": "vitality", "icon": "panorama/images/items/seasonal/christmas/ugly_sweater_psd.vtex_c"},
};

window.ChaosBrawl = {
	// Build 6947, tests/StreetBrawl/summarize.py. Candidate counts, never game settings.
	reference(kind, round) {
		const rows = [
			[32402, 3598, 0, 2332, 35425, 573, 2],
			[32462, 3538, 0, 2370, 34949, 1051, 0],
			[32446, 3554, 0, 2289, 34668, 1325, 7],
			[32474, 2850, 676, 2230, 34264, 1728, 8],
			[34170, 0, 1830, 3268, 34096, 1895, 9],
		];
		const row = round === -1 ? rows.reduce((a, b) => a.map((v, i) => v + b[i])) : rows[round];
		const total = row[0] + row[1] + row[2];
		const counts = { quality: row.slice(0, 3), enhanced: [row[3], total - row[3]], bonus: row.slice(4) }[kind];
		const pct = counts.map(n => 100 * n / total);
		const labels = pct.map(p => !p ? tx("未见") : p < 0.01 ? "<0.01%" : "≈" + p.toFixed(p < 0.1 ? 2 : 1) + "%");
		// Round the dividers, not the independent segments. Custom controls use whole points.
		const first = Math.round(pct[0]), last = Math.round(pct.at(-1));
		const guide = counts.length === 2 ? [first, 100 - first] : [first, 100 - first - last, last];
		return { matches: total / (round === -1 ? 360 : 72), total, counts, pct, labels, guide };
	},
	create: () => ({ Hands: 3, Picks: 1, Rerolls: 1, UnlimitedRerolls: false, Weights: {} }),
	// Base prices in build 6954. The packer reads the native hand order from the game.
	nativePrices: [[800,1600,3200], [1600,3200,3200], [1600,3200,6400], [3200,3200,6400], [6400,6400,6400]],
	baseBudget(b, i) {
		const [first, second, third] = this.nativePrices[i];
		return (first + second + third * (b.Hands - 2)) * b.Picks;
	},
	budgetOptions(b) {
		let sums = new Set([0]);
		for (let j = 0; j < b.Hands; j++) {
			const next = new Set();
			for (const sum of sums) for (const price of [800, 1600, 3200, 6400]) next.add(sum + price * b.Picks);
			sums = next;
		}
		return [...sums].sort((a, b) => a - b);
	},
	weighted(b, i) {
		return Object.keys(b.Chances || {}).some(k => k.endsWith("." + i))
			|| Object.keys(b.Weights || {}).some(k => k.startsWith("EModTier_") || k.split(".")[1] === String(i))
			|| Object.values(b.ItemWeights || {}).some(w => w !== 100);
	},
	budgetKey(b, i) { return (this.weighted(b, i) ? "custom." : "") + i; },
	itemBudget(b, i, options = this.budgetOptions(b)) {
		const target = b.ItemBudgets?.[this.budgetKey(b, i)];
		if (target == null) return this.weighted(b, i) ? null : this.baseBudget(b, i);
		// A saved target can become unreachable after changing hands or picks.
		return options.reduce((a, v) => Math.abs(v - target) < Math.abs(a - target) ? v : a);
	},
	setBudget(b, i, value) {
		const key = this.budgetKey(b, i);
		if (value == null || (!this.weighted(b, i) && value === this.baseBudget(b, i))) {
			delete b.ItemBudgets?.[key];
			if (!Object.keys(b.ItemBudgets || {}).length) delete b.ItemBudgets;
		} else (b.ItemBudgets ||= {})[key] = value;
	},
	roundChanged(b, i) { return b.ItemBudgets?.[this.budgetKey(b, i)] != null; },
	qualityChanged(b) {
		return Object.keys(b.Chances || {}).length > 0 || Object.keys(b.Weights || {}).length > 0 ||
			this.rounds.some(i => this.roundChanged(b, i));
	},
	// Keep custom weights from the first preview enabled until explicitly switched off.
	christmas(b) { return b?.ChristmasMode ?? (Object.keys(b?.BrokerWeights || {}).length > 0); },
	modified(b) { return this.qualityChanged(b) || Object.keys(b.ItemWeights || {}).length > 0 || (this.christmas(b) && Object.keys(b.BrokerWeights || {}).length > 0); },
	maxItemWeight: 1000,
	setItem(b, id, weight, broker = false) {
		const field = broker ? "BrokerWeights" : "ItemWeights";
		if (!Object.hasOwn(broker ? window.ChaosBrokerItems : window.ChaosItems, id) || !Number.isInteger(weight) || weight < 0 || weight > this.maxItemWeight) return;
		if (weight === 100) {
			delete b[field]?.[id];
			if (!Object.keys(b[field] || {}).length) delete b[field];
		} else (b[field] ||= {})[id] = weight;
	},
	// -1 edits five independent native round settings. Merely visiting it never rewrites them.
	rounds: [0, 1, 2, 3, 4],
	mixed(b, kinds) {
		const signature = i => JSON.stringify([
			kinds.map(k => b.Chances?.[k + "." + i]),
			this.legacy(b, i, kinds).sort().map(k => [k.split(".").slice(2), b.Weights[k]])
		]);
		return new Set(this.rounds.map(signature)).size > 1;
	},
	summary(b, compact = false) {
		return [tx`每回合 ${b.Hands} 轮`, b.Picks === 2 ? tx("三选二") : tx("三选一"),
			b.UnlimitedRerolls ? tx("无限重掷") : tx`${b.Rerolls} 次重掷`,
			this.modified(b) ? tx("已修改权重") : compact ? "" : tx("原版权重")].filter(Boolean).join(" · ");
	},
	// A missing percentage keeps the native roll. Never turn an old partial
	// override into an explicit zero just by opening the editor.
	distribution(b, round) {
		if (round === -1) return this.mixed(b, ["Rare", "HandRare", "Legendary"]) ? null : this.distribution(b, 0);
		const rare = b.Chances?.["Rare." + round], legendary = b.Chances?.["Legendary." + round];
		if (rare != null && legendary != null) return [100 - rare - legendary, rare, legendary];
		return null;
	},
	legacy(b, round, kinds) {
		return Object.keys(b.Weights || {}).filter(key => kinds.some(k => key.startsWith(k + "." + round + ".")));
	},
	setDistribution(b, round, values) {
		if (round === -1) return this.rounds.forEach(i => this.setDistribution(b, i, values));
		for (const key of this.legacy(b, round, ["Rare", "HandRare"])) delete b.Weights[key];
		this.setPercent(b, "Rare." + round, values?.[1]);
		this.setPercent(b, "Legendary." + round, values?.[2]);
	},
	customize(b, round) {
		if (round === -1) {
			const first = this.rounds.map(i => this.distribution(b, i)).find(Boolean);
			return this.setDistribution(b, round, first || [0, 80, 20]);
		}
		const rare = b.Chances?.["Rare." + round], legendary = b.Chances?.["Legendary." + round];
		if (rare == null && legendary == null) this.setDistribution(b, round, [0, 80, 20]);
		else this.setDistribution(b, round, [100 - (rare ?? 0) - (legendary ?? 0), rare ?? 0, legendary ?? 0]);
	},
	// A divider transfers points only between its two neighbours.
	moveDivider([normal, rare, legendary], index, position) {
		const x = Math.round(position);
		if (index === 0) normal = Math.max(0, Math.min(x, 100 - legendary));
		else legendary = 100 - Math.min(100, Math.max(normal, x));
		return [normal, 100 - normal - legendary, legendary];
	},
	bonusDistribution(b, round) {
		if (round === -1) return this.mixed(b, ["BonusOne", "BonusTwo"]) ? null : this.bonusDistribution(b, 0);
		const one = b.Chances?.["BonusOne." + round], two = b.Chances?.["BonusTwo." + round];
		if (one == null && two == null) return null;
		return [100 - (one ?? 0) - (two ?? 0), one ?? 0, two ?? 0];
	},
	setBonus(b, round, values) {
		if (round === -1) return this.rounds.forEach(i => this.setBonus(b, i, values));
		this.setPercent(b, "BonusOne." + round, values?.[1]);
		this.setPercent(b, "BonusTwo." + round, values?.[2]);
	},
	setEnhanced(b, round, value) {
		if (round === -1) return this.rounds.forEach(i => this.setEnhanced(b, i, value));
		for (const key of this.legacy(b, round, ["Enhanced"])) delete b.Weights[key];
		this.setPercent(b, "Enhanced." + round, value);
	},
	setPercent(b, key, value) {
		if (value == null) {
			delete b.Chances?.[key];
			if (!Object.keys(b.Chances || {}).length) delete b.Chances;
		} else (b.Chances ||= {})[key] = value;
	},
};
