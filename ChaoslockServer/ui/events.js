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
	{ id: "duplicate_items", title: "重复购买", cat: "item", rule: true, desc: "已经有的物品可以再买一件" },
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

// Events that can't run together (the plugin's own conflict table).
window.ChaosConflicts = [
	["enhanced_shop", "corrupted_shop"],
	["ability_shuffle", "werewolf", "goo_ball", "hotel", "hero_copy", "plants_zombies", "lash_kit"],
	["shrink", "giants_tiny"],
	["melee_fists", "legendary_item", "seraphim_wings", "stealth"],
	["no_cooldown", "werewolf", "goo_ball"],
];

// Modes that ship with the app. A mode: rules that hold all match, the random event cycle,
// bonus events on boss kills, and match settings. Custom modes start as a copy of one of these.
window.ChaosBuiltinModes = (() => {
	const pool = {};
	for (const e of window.ChaosEvents) pool[e.id] = { enabled: true, weight: 10 };
	const mode = (id, title, desc, tags, rules, random) => ({
		id, title, desc, tags, builtIn: true, rules,
		random: { on: random, interval: 90, first: 120, boost: 3, pool: structuredClone(pool) },
		bonus: { on: random, duration: 180 },
		match: { warmup: 45, lockHeroes: true, intro: true },
	});
	return [
		mode("chaos", "混沌模式", "正常对局，每 90 秒随机一个事件，打倒 Boss 还会触发额外事件。", { chaos: 3, players: "4–12", note: "推荐" }, [], true),
		mode("enhanced", "加强商店局", "整局买到的都是加强版物品，其余和正常对局一样。", { chaos: 1, players: "2–12", note: "新手友好" }, ["enhanced_shop"], false),
		mode("corrupted", "异化商店局", "整局买到的 T3、T4 物品都是异化版，强力但有代价。", { chaos: 2, players: "2–12" }, ["corrupted_shop"], false),
		mode("firepower", "火力全开", "技能几乎没有冷却，耐力飞快恢复，弹性槽位全开。", { chaos: 3, players: "4–12" }, ["no_cooldown", "rapid_stamina", "all_flex_slots"], false),
		mode("fists", "铁拳局", "只能用拳头：全套近战装备，沉默加缴械。", { chaos: 2, players: "2–12" }, ["melee_fists"], false),
		mode("pvz", "植物大战僵尸", "一队当僵尸、一队当植物，整局对抗。", { chaos: 2, players: "6–12" }, ["plants_zombies"], false),
		mode("lash", "全员 Lash", "所有人都是满级 Lash 技能组，小技能 0.5 秒冷却。", { chaos: 3, players: "2–12" }, ["lash_kit"], false),
		mode("copy", "千人一面", "开局随机一位英雄，所有人用他的技能组。", { chaos: 2, players: "2–12" }, ["hero_copy"], false),
		mode("giants", "巨人与小人", "一队巨人一队小人，整局不变。", { chaos: 2, players: "6–12" }, ["giants_tiny"], false),
		mode("stealth", "隐身对决", "所有人隐身，开火时才会短暂显形。", { chaos: 2, players: "4–12" }, ["stealth"], false),
	];
})();
