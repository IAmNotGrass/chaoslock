"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");

globalThis.window = {};
require("../ChaoslockServer/ui/events.js");
const { ChaosRules: rules, ChaosEvents: events } = window;
const draft = () => window.ChaosNewMode("custom-test", "test");

test("a shared hook keeps blank slots until a base hero is selected", () => {
	const p = draft().params.hero_copy;
	assert.equal(rules.partialKit(p), false);
	p.slots[2] = "hero_bebop";
	assert.equal(rules.partialKit(p), true);
	p.hero = "hero_chrono";
	assert.equal(rules.partialKit(p), false);
});

test("uniform growth keeps the saved multiplier and conflicts with split size", () => {
	const m = draft();
	rules.choose(m, "giants_tiny");
	rules.sizeDirection(m, true);
	rules.choose(m, "shrink");
	assert.deepEqual(m.rules, ["shrink"]);
	assert.equal(m.params.shrink.scale, 1.5);
	m.params.shrink.scale = 2.25;
	rules.sizeDirection(m, true);
	assert.equal(m.params.shrink.scale, 2.25);
	rules.sizeDirection(m, false);
	assert.equal(m.params.shrink.scale, 0.5);
});

test("each whole-match event belongs to exactly one group, including legacy IDs", () => {
	const ids = events.filter(e => e.rule === true).map(e => e.id);
	assert.equal(ids.length, 16);
	const mapped = rules.groups.flatMap(g => [...g.ids, ...(g.legacy || [])]);
	assert.deepEqual(mapped.sort(), ids.sort());
	for (const e of events.filter(e => e.rule !== true)) {
		const m = draft();
		rules.choose(m, e.id);
		assert.deepEqual(m.rules, []);
	}
});

test("changing shop version keeps rebuy and flex slots, removing the group clears all three", () => {
	const m = draft(), shop = rules.group("enhanced_shop");
	for (const id of ["shrink", "enhanced_shop", "duplicate_items", "all_flex_slots", "corrupted_shop", "duplicate_items"])
		rules.choose(m, id);
	assert.deepEqual(rules.active(m, shop), ["corrupted_shop", "duplicate_items", "all_flex_slots"]);
	assert.deepEqual(rules.selected(m), [rules.group("shrink"), shop]);
	rules.remove(m, shop);
	assert.deepEqual(m.rules, ["shrink"]);
});

test("alternatives replace each other but cross-group conflicts preserve the previous choice", () => {
	const m = draft();
	for (const id of ["shrink", "giants_tiny", "legendary_item", "seraphim_wings", "duplicate_items"])
		rules.choose(m, id);
	assert.deepEqual(rules.conflicts(m, "melee_fists"), ["legendary_item", "duplicate_items"]);
	assert.deepEqual(rules.conflicts(m, "stealth"), []);
	rules.choose(m, "melee_fists");
	rules.choose(m, "stealth");
	assert.deepEqual(m.rules, ["giants_tiny", "legendary_item", "duplicate_items", "stealth"]);
});

test("legacy Lash becomes a shared kit with normal upgrades without changing the timed event", () => {
	const m = draft();
	m.rules = ["rapid_stamina", "lash_kit"];
	m.params.lash_kit.cooldown = 1.25;
	const pool = structuredClone(m.random.pool);
	rules.upgrade(m);
	assert.deepEqual(m.rules, ["rapid_stamina", "hero_copy"]);
	assert.deepEqual(m.params.hero_copy, { hero: "hero_lash", slots: ["", "", "", ""], cooldowns: [1.25, 1.25, 1.25, 0] });
	assert.equal(m.params.lash_kit.cooldown, 1.25);
	assert.deepEqual(m.random.pool, pool);
});

test("legacy PvZ keeps its cooldowns with fixed teams, later edits survive another upgrade", () => {
	const m = draft();
	m.rules = ["plants_zombies"];
	const p = m.params.plants_zombies = { zombie: 7, turret: 1.5, wall: 3 };
	rules.upgrade(m);
	assert.equal(p.swap, undefined);
	assert.deepEqual(p.teams, [
		{ slots: ["", "hero_necro", "", "hero_necro"], cooldowns: [0, 7, 0, 7] },
		{ slots: ["hero_forge", "", "hero_forge", ""], cooldowns: [1.5, 0, 3, 0] },
	]);
	p.teams[0].slots[0] = "hero_haze";
	const edited = structuredClone(m);
	rules.upgrade(m);
	assert.deepEqual(m, edited);
});

test("a new library supplies no presets and starts independent blank drafts", () => {
	assert.equal(window.ChaosBuiltinModes, undefined);
	const a = draft(), b = draft();
	rules.choose(a, "stealth");
	a.random.pool.stealth.enabled = false;
	assert.deepEqual(b.rules, []);
	assert.deepEqual(b.items, []);
	assert.equal(b.random.on, false);
	assert.equal(b.bonus.on, false);
	assert.equal(b.random.pool.stealth.enabled, true);
});

test("new team kits start with independent empty slots and survive switching to shared skills", () => {
	const m = draft();
	rules.choose(m, "plants_zombies");
	const { teams, swap } = m.params.plants_zombies;
	assert.equal(swap, undefined);
	assert.equal(rules.emptyTeams(m), true);
	teams[0].slots[1] = "hero_lash";
	teams[0].cooldowns[1] = 3;
	assert.deepEqual(teams[1].slots, ["", "", "", ""]);
	assert.deepEqual(teams[1].cooldowns, [0, 0, 0, 0]);
	assert.equal(rules.emptyTeams(m), false);
	rules.choose(m, "hero_copy");
	assert.deepEqual(m.rules, ["hero_copy"]);
	rules.choose(m, "plants_zombies");
	assert.deepEqual(m.rules, ["plants_zombies"]);
	assert.equal(m.params.plants_zombies.teams[0].slots[1], "hero_lash");
});

test("switching to teams copies independent caps including retained skills and ultimate", () => {
	const m = draft();
	rules.choose(m, "hero_copy");
	Object.assign(m.params.hero_copy, { slots: ["", "hero_necro", "", "hero_lash"], cooldowns: [0.3, 0.6, 0, 17] });
	rules.choose(m, "plants_zombies");
	const [a, b] = m.params.plants_zombies.teams;
	assert.deepEqual(a, { slots: ["", "hero_necro", "", "hero_lash"], cooldowns: [0.3, 0.6, 0, 17] });
	assert.deepEqual(a, b);
	a.cooldowns[1] = 3;
	assert.equal(b.cooldowns[1], 0.6);
});

test("retired loadouts remain editable in existing saves and unavailable for new rules", () => {
	for (const id of ["melee_fists", "seraphim_wings"]) {
		const m = draft();
		rules.choose(m, id);
		assert.deepEqual(m.rules, []);
		m.rules.push(id);
		rules.upgrade(m);
		assert.equal(rules.selected(m)[0].existingOnly, true);
		assert.deepEqual(rules.conflicts(m, "legendary_item"), [id]);
		assert.equal(!!m.random.pool[id], true);
		rules.remove(m, rules.group(id));
		assert.deepEqual(m.rules, []);
	}
});

test("stealth stacks with random gifts, but not an old melee preset", () => {
	for (const pair of [["legendary_item", "stealth"], ["stealth", "legendary_item"]]) {
		const m = draft();
		for (const id of pair) rules.choose(m, id);
		assert.deepEqual(m.rules, pair);
		assert.deepEqual(rules.conflicts(m, "melee_fists"), pair);
	}
	const m = draft();
	m.rules.push("melee_fists");
	rules.choose(m, "stealth");
	assert.deepEqual(m.rules, ["melee_fists"]);
});

test("returning the shop to stock preserves independent switches and their order", () => {
	const m = draft(), shop = rules.group("enhanced_shop");
	rules.choose(m, "duplicate_items");
	rules.chooseOption(m, shop, "enhanced_shop");
	rules.choose(m, "all_flex_slots");
	rules.chooseOption(m, shop, "corrupted_shop");
	assert.deepEqual(m.rules, ["duplicate_items", "corrupted_shop", "all_flex_slots"]);
	rules.chooseOption(m, shop, "");
	assert.deepEqual(m.rules, ["duplicate_items", "all_flex_slots"]);
});

test("random legends use their own rule, retain settings when toggled and leave fixed items untouched", () => {
	const m = draft(), legend = rules.group("legendary_item");
	assert.equal(legend.title, "随机传说");
	assert.deepEqual(m.params.legendary_item, { count: 1, enhanced: false });
	m.items.push({ item: "upgrade_icarus_wings", give: true });
	const pool = structuredClone(m.random.pool);
	rules.choose(m, "legendary_item");
	Object.assign(m.params.legendary_item, { count: 3, enhanced: true });
	rules.chooseOption(m, legend, "enhanced_shop");
	assert.deepEqual(m.rules, ["legendary_item"]);
	rules.remove(m, legend);
	assert.deepEqual(m.rules, []);
	rules.choose(m, "legendary_item");
	assert.deepEqual(m.params.legendary_item, { count: 3, enhanced: true });
	assert.deepEqual(m.items, [{ item: "upgrade_icarus_wings", give: true }]);
	assert.deepEqual(m.random.pool, pool);
});

test("both item grids use the same categories, search and selected scope", () => {
	require("../ChaoslockServer/ui/components.js");
	require("../ChaoslockServer/ui/weights.js");
	const { ITEM_CATS, filterItems } = window.ChaosWeights;
	assert.deepEqual(ITEM_CATS.map(([, label]) => label), ["武器", "活力", "元灵", "传说"]);
	const items = Object.entries(window.ChaosItems);
	const find = (cat, query) => filterItems(items, cat, query, id => id === "upgrade_icarus_wings").map(([id]) => id);
	assert.deepEqual(find("all", " 炽天使 "), ["upgrade_icarus_wings"]);
	assert.deepEqual(find("legend", "ICARUS"), ["upgrade_icarus_wings"]);
	assert.deepEqual(find("vitality", "炽天使"), []);
	assert.deepEqual(find("edited", ""), ["upgrade_icarus_wings"]);
	assert.deepEqual(find("edited", "巨人"), []);
	assert.equal(find("legend", "").length, 17);
});

test("uniform size uses a single server rule and keeps its value across a stock detour", () => {
	const m = draft(), size = rules.group("shrink");
	rules.chooseOption(m, size, "grow");
	assert.equal(m.params.shrink.scale, 1.5);
	m.params.shrink.scale = 2;
	rules.chooseOption(m, size, "");
	rules.chooseOption(m, size, "grow");
	assert.equal(m.params.shrink.scale, 2);
	rules.chooseOption(m, size, "shrink");
	assert.deepEqual(m.rules, ["shrink"]);
	assert.equal(m.params.shrink.scale, 0.5);
});

test("base cooldowns come from the ability table, including ultimate and zero timers", () => {
	for (const kit of Object.values(window.ChaosHeroKits)) {
		for (const id of kit) assert.ok(Number.isFinite(window.ChaosAbilities[id][2]), id);
	}
	assert.equal(window.ChaosAbilities.citadel_ability_hook[2], 23);
	assert.equal(window.ChaosAbilities.citadel_ability_bebop_laser_beam[2], 120);
	assert.ok(Object.values(window.ChaosAbilities).some(a => a[2] === 0));
});

test("legacy caps only apply to previously targeted slots and removed switches stay off", () => {
	const m = draft(), kit = m.params.hero_copy;
	Object.assign(kit, { cooldown: 2, maxLevel: true });
	rules.upgrade(m);
	assert.deepEqual(kit.cooldowns, [2, 2, 2, 0]);
	assert.equal(kit.maxLevel, undefined);
	kit.slots[2] = "hero_bebop";
	kit.cooldown = 1;
	rules.upgrade(m);
	assert.deepEqual(kit.cooldowns, [0, 0, 1, 0]);
	rules.choose(m, "plants_zombies");
	const team = m.params.plants_zombies;
	team.swap = team.teams[1].maxLevel = true;
	team.teams[0].cooldowns[3] = 9;
	rules.upgrade(m);
	assert.equal(team.swap, undefined);
	assert.equal(team.teams[1].maxLevel, undefined);
	assert.equal(team.teams[0].cooldowns[3], 9);
});

test("a side may keep its own hero and only cap the ultimate", () => {
	const m = draft();
	rules.choose(m, "plants_zombies");
	m.params.plants_zombies.teams[0].cooldowns[3] = 4;
	assert.equal(rules.emptyTeams(m), false);
});
