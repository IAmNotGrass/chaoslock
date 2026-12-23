const test = require("node:test");
const assert = require("node:assert/strict");

globalThis.window = {};
require("../ChaoslockServer/ui/events.js");
const pool = window.ChaosEventPool;
const draft = () => window.ChaosNewMode("test", "事件池");
const row = (mode, id) => pool.entries(mode).rows.find(r => r.event.id === id);

test("browsing an inactive pool leaves the draft unchanged", () => {
	const m = draft();
	const before = structuredClone(m);
	const { rows, live } = pool.entries(m);
	assert.equal(live.length, window.ChaosEvents.length);
	assert.ok(rows.every(r => r.share === 1 / live.length));
	assert.deepEqual(m, before);
});

test("base shares use the entire eligible pool, even for events in different categories", () => {
	const m = draft();
	for (const r of pool.entries(m).rows) pool.enable(r, false);
	assert.ok(pool.entries(m).rows.every(r => r.share === 0));
	pool.weight(row(m, "stealth"), 30);
	pool.weight(row(m, "hero_copy"), 10);
	assert.equal(row(m, "stealth").share, 0.75);
	assert.equal(row(m, "hero_copy").share, 0.25);
	assert.equal(m.random.on || m.bonus.on, false);
});

test("conflicting events keep their settings through bulk changes", () => {
	const m = draft();
	pool.weight(row(m, "giants_tiny"), 38);
	m.rules.push("shrink");
	assert.equal(row(m, "giants_tiny").conflict, "shrink");
	assert.equal(row(m, "shrink").selected, false);
	assert.equal(row(m, "giants_tiny").share, 0);
	for (const r of pool.entries(m).rows) pool.enable(r, false);
	pool.weight(row(m, "giants_tiny"), 0);
	pool.resetWeights(m);
	assert.equal(pool.entries(m).total, 0);
	m.rules = [];
	assert.equal(pool.entries(m).total, 38 + pool.defaults.weight);
});

test("turning an event off preserves a custom weight, zero restores the default on reactivation", () => {
	const m = draft();
	const event = row(m, "lash_kit");
	pool.weight(event, 36);
	pool.enable(event, false);
	assert.equal(row(m, "lash_kit").share, 0);
	pool.enable(event, true);
	assert.equal(event.setting.weight, 36);
	pool.weight(event, 0);
	assert.equal(event.setting.enabled, false);
	pool.enable(event, true);
	assert.equal(event.setting.weight, pool.defaults.weight);
	m.random.boost = 6;
	pool.enable(event, false);
	pool.resetWeights(m);
	assert.equal(m.random.boost, pool.defaults.boost);
	assert.equal(event.setting.enabled, false);
});

test("parameter reset preserves whole-match overrides and other events", () => {
	const m = draft();
	assert.deepEqual(pool.fields("legendary_item"), []);
	assert.deepEqual(pool.fields("shrink"), []);
	m.params.plants_zombies.teams = [{ hero: "hero_lash" }];
	m.params.hero_copy.cooldowns[2] = 6;
	assert.equal(pool.changed(m, "hero_copy"), false);
	m.params.hero_copy.slots[2] = "hero_lash";
	m.params.plants_zombies.turret = 75;
	pool.reset(m, "hero_copy");
	assert.equal(pool.changed(m, "hero_copy"), false);
	assert.equal(m.params.hero_copy.cooldowns[2], 6);
	assert.equal(pool.changed(m, "plants_zombies"), true);
	pool.reset(m, "plants_zombies");
	assert.equal(pool.changed(m, "plants_zombies"), false);
	assert.equal(m.params.plants_zombies.teams[0].hero, "hero_lash");
	m.params.hero_copy.slots[2] = "hero_lash";
	assert.equal(draft().params.hero_copy.slots[2], "");
});
