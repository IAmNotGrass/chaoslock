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
	assert.deepEqual(rules.conflicts(m, "melee_fists"), ["duplicate_items"]);
	assert.deepEqual(rules.conflicts(m, "stealth"), []);
	rules.choose(m, "melee_fists");
	rules.choose(m, "stealth");
	assert.deepEqual(m.rules, ["giants_tiny", "seraphim_wings", "duplicate_items", "stealth"]);
});

test("legacy Lash becomes a shared max-level kit without changing the timed event", () => {
	const m = draft();
	m.rules = ["rapid_stamina", "lash_kit"];
	m.params.lash_kit.cooldown = 1.25;
	const pool = structuredClone(m.random.pool);
	rules.upgrade(m);
	assert.deepEqual(m.rules, ["rapid_stamina", "hero_copy"]);
	assert.deepEqual(m.params.hero_copy, { hero: "hero_lash", slots: ["", "", "", ""], cooldown: 1.25, maxLevel: true });
	assert.equal(m.params.lash_kit.cooldown, 1.25);
	assert.deepEqual(m.random.pool, pool);
});

test("legacy PvZ keeps its cooldowns and random teams, later edits survive another upgrade", () => {
	const m = draft();
	m.rules = ["plants_zombies"];
	const p = m.params.plants_zombies = { zombie: 7, turret: 1.5, wall: 3 };
	rules.upgrade(m);
	assert.equal(p.swap, true);
	assert.deepEqual(p.teams, [
		{ slots: ["", "hero_necro", "", "hero_necro"], cooldowns: [0, 7, 0, 7], maxLevel: true },
		{ slots: ["hero_forge", "", "hero_forge", ""], cooldowns: [1.5, 0, 3, 0], maxLevel: true },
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
	assert.equal(swap, false);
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

test("switching to teams copies only assigned skills and their eligible cooldowns", () => {
	const m = draft();
	rules.choose(m, "hero_copy");
	Object.assign(m.params.hero_copy, { slots: ["", "hero_necro", "", "hero_lash"], cooldown: 0.6, maxLevel: true });
	rules.choose(m, "plants_zombies");
	const [a, b] = m.params.plants_zombies.teams;
	assert.deepEqual(a, { slots: ["", "hero_necro", "", "hero_lash"], cooldowns: [0, 0.6, 0, 0], maxLevel: true });
	assert.deepEqual(a, b);
	a.cooldowns[1] = 3;
	assert.equal(b.cooldowns[1], 0.6);
});

test("stealth stacks with gifts in both orders, but never with a full melee replacement", () => {
	for (const gift of ["legendary_item", "seraphim_wings"]) {
		for (const pair of [[gift, "stealth"], ["stealth", gift]]) {
			const m = draft();
			for (const id of pair) rules.choose(m, id);
			assert.deepEqual(m.rules, pair);
			assert.deepEqual(rules.conflicts(m, "melee_fists"), ["stealth"]);
		}
	}
	const m = draft();
	rules.choose(m, "melee_fists");
	rules.choose(m, "stealth");
	assert.deepEqual(m.rules, ["melee_fists"]);
});
