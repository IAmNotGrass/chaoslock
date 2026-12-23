const test = require("node:test");
const assert = require("node:assert/strict");

globalThis.window = {};
require("../ChaoslockServer/ui/events.js");
const preview = window.ChaosPreview;
const draft = () => window.ChaosNewMode("preview", "预览");

test("standard match suppresses default switches and dormant seasonal and brawl overrides", () => {
	const m = draft();
	m.brawl = { ...window.ChaosBrawl.create(), CorruptionMode: true, UnlimitedRerolls: true };
	m.match.ChristmasMode = false;
	m.match.BrokerWeights = { gift: 0 };
	assert.deepEqual(preview.match(m), { title: "标准模式", setup: "热身 25 秒", notes: [] });
	m.match.warmup = 0;
	m.match.duplicateHeroes = true;
	m.match.ChristmasMode = true;
	assert.deepEqual(preview.match(m).notes, ["圣诞模式（已改权重）", "允许重复英雄"]);
	assert.equal(preview.match(m).setup, "跳过热身");
	m.base = "streetBrawl";
	assert.deepEqual(preview.match(m).notes, ["物品异化", "允许重复英雄"]);
	assert.equal(preview.match(m).setup, "每回合 3 轮 · 三选一 · 无限重掷");
});

test("brawl counts a banned item but ignores disabled gift weights", () => {
	const m = draft();
	m.base = "streetBrawl";
	m.brawl = { ...window.ChaosBrawl.create(), ChristmasMode: false, BrokerWeights: { gift: 500 } };
	assert.deepEqual(preview.match(m).notes, []);
	m.brawl.ItemWeights = { upgrade_aprounds: 0 };
	assert.deepEqual(preview.match(m).notes, ["已修改权重"]);
});

test("random summary includes only candidates available to active triggers", () => {
	const m = draft();
	m.random.pool.stealth.weight = 100;
	assert.equal(preview.random(m), null);
	m.bonus.on = true;
	assert.equal(preview.random(m).weighted, true);
	m.rules.push("stealth");
	assert.equal(preview.random(m).weighted, false);
	for (const r of Object.values(m.random.pool)) r.enabled = false;
	assert.deepEqual(preview.random(m), { count: 0, weighted: false, names: [] });
	m.random.pool.shrink.enabled = true;
	assert.equal(preview.random(m).count, 1);
	assert.deepEqual(preview.random(m).names, ["缩小药水"]);
	m.random.on = true;
	m.bonus.on = false;
	m.random.boost = 6;
	assert.equal(preview.random(m).weighted, true);
});

test("compact grid includes the selected item without reordering the draft", () => {
	const items = Array.from({ length: 14 }, (_, i) => ({ item: "gear" + i }));
	const before = structuredClone(items);
	assert.equal(preview.tiles(items.slice(0, 10), "").length, 10);
	const tiles = preview.tiles(items, "gear13");
	assert.equal(tiles.length, 9);
	assert.equal(tiles.at(-1), items[13]);
	assert.deepEqual(preview.tiles(items, "gear0"), items.slice(0, 9));
	assert.deepEqual(items, before);
});
