// The plugin's events, as the app shows them. Ids match the plugin's; titles match its defaults.
// Categories only group and colour the cards: abilities (brass), items and shop (patina),
// battlefield (copper).
window.ChaosEvents = [
	{ id: "ability_shuffle", title: "技能大乱炖", cat: "ability", desc: "所有人的技能按槽位随机打乱" },
	{ id: "werewolf", title: "狼人之夜", cat: "ability", desc: "大招变成满级的 Silver 狼人变身，持续整个事件" },
	{ id: "goo_ball", title: "魔液滚滚", cat: "ability", desc: "大招变成满级的魔液滚球，一直滚到事件结束" },
	{ id: "hotel", title: "欢迎入住", cat: "ability", desc: "所有人都被关进 Doorman 的酒店" },
	{ id: "hero_copy", title: "千人一面", cat: "ability", desc: "所有人用同一位英雄的技能组" },
	{ id: "lash_kit", title: "鞭笞时刻", cat: "ability", desc: "满级 Lash 技能组，除大招外冷却 0.5 秒" },
	{ id: "plants_zombies", title: "植物大战僵尸", cat: "ability", desc: "一队僵尸、一队植物，技能冷却固定" },
	{ id: "no_cooldown", title: "技能无限", cat: "ability", desc: "技能冷却只有 0.1 秒，增益不会消失" },
	{ id: "rapid_stamina", title: "耐力速回", cat: "ability", desc: "耐力恢复速度大幅提升" },
	{ id: "legendary_item", title: "传说降临", cat: "item", desc: "每人获得一件随机传说物品" },
	{ id: "enhanced_shop", title: "加强商店", cat: "item", desc: "本轮购买的物品全部为加强版" },
	{ id: "corrupted_shop", title: "异化商店", cat: "item", desc: "本轮购买的物品全部为异化版" },
	{ id: "duplicate_items", title: "重复购买", cat: "item", desc: "已经有的物品可以再买一件" },
	{ id: "melee_fists", title: "铁拳时刻", cat: "item", desc: "全套加强版近战装备，同时被沉默和缴械" },
	{ id: "seraphim_wings", title: "炽天使降临", cat: "item", desc: "所有人获得炽天使之翼" },
	{ id: "all_flex_slots", title: "槽位全开", cat: "item", desc: "双方弹性槽位全部解锁，直到本局结束" },
	{ id: "giants_tiny", title: "巨人国与小人国", cat: "world", desc: "一队变成巨人，另一队变成小人" },
	{ id: "shrink", title: "缩小药水", cat: "world", desc: "所有人缩小" },
	{ id: "rejuv_stones", title: "复活石雨", cat: "world", desc: "地图上随机出现 6 个复活石" },
	{ id: "sinners_sacrifice", title: "迷失者狂欢", cat: "world", desc: "全图 30 个满充能的迷失者抉择" },
	{ id: "rift_troopers", title: "裂隙大军", cat: "world", desc: "双方兵线全部变成裂隙兵" },
	{ id: "stealth", title: "隐身对决", cat: "world", desc: "所有人隐身，攻击时短暂显形" },
];

window.ChaosCategories = {
	ability: { title: "技能", label: "ABILITIES" },
	item: { title: "物品与商店", label: "ITEMS" },
	world: { title: "战场", label: "BATTLEFIELD" },
};
