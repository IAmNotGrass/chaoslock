"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
globalThis.window = {};
require("../ChaoslockServer/ui/events.js");
const brawl = window.ChaosBrawl;

test("standard remains the default, brawl preview only includes relevant choices", () => {
	assert.notEqual(window.ChaosNewMode("m", "").base, "streetBrawl");
	const a = brawl.create(), b = brawl.create();
	assert.equal(a.Picks, 1);
	assert.equal(a.Hands, 3);
	assert.equal(brawl.summary(a), "每回合 3 轮 · 三选一 · 1 次重掷 · 原版权重");
	a.Picks = 2;
	a.Hands = 5;
	a.UnlimitedRerolls = true;
	assert.equal(brawl.summary(a), "每回合 5 轮 · 三选二 · 无限重掷 · 原版权重");
	assert.doesNotMatch(brawl.summary(b), /三选二|秒/);
});

test("moving the legendary divider back restores rare without changing ordinary", () => {
	const b = brawl.create();
	assert.equal(brawl.distribution(b, 0), null);
	brawl.customize(b, 0);
	const start = brawl.distribution(b, 0);
	assert.deepEqual(start, [0, 80, 20]);
	const moved = brawl.moveDivider(start, 1, 60);
	assert.deepEqual(moved, [0, 60, 40]);
	assert.deepEqual(brawl.moveDivider(moved, 1, 80), start);
	const plain = brawl.moveDivider(moved, 0, 25);
	assert.deepEqual(plain, [25, 35, 40]);
	assert.deepEqual(brawl.moveDivider(plain, 1, 85), [25, 60, 15]);
});

test("both dividers can meet and separate, percentages always total 100", () => {
	for (const start of [[0, 0, 100], [100, 0, 0], [0, 100, 0], [50, 0, 50], [40, 29, 31]]) {
		for (const i of [0, 1]) for (let x = -5; x <= 105; x += 0.5) {
			const parts = brawl.moveDivider(start, i, x);
			assert(parts.every(n => Number.isInteger(n) && n >= 0 && n <= 100));
			assert.equal(parts.reduce((a, n) => a + n), 100);
			assert.equal(parts[i ? 0 : 2], start[i ? 0 : 2]);
		}
	}
});

test("explicit zeros survive saving, and enhancement and other rounds reset separately", () => {
	const b = brawl.create();
	brawl.setDistribution(b, 0, [100, 0, 0]);
	brawl.setEnhanced(b, 3, 0);
	brawl.setDistribution(b, 3, [40, 29, 31]);
	const copy = JSON.parse(JSON.stringify(b));
	assert.deepEqual(brawl.distribution(copy, 3), [40, 29, 31]);
	assert.deepEqual(brawl.distribution(copy, 0), [100, 0, 0]);
	assert.equal(brawl.distribution(copy, 1), null);
	assert.match(brawl.summary(copy), /已修改权重$/);
	brawl.setDistribution(copy, 3, null);
	assert.deepEqual(copy.Chances, {"Rare.0":0, "Legendary.0":0, "Enhanced.3":0});
	brawl.setEnhanced(copy, 3, null);
	brawl.setDistribution(copy, 0, null);
	assert.deepEqual(copy, brawl.create());
});

test("legacy partial overrides stay native until explicitly customized", () => {
	const b = brawl.create();
	b.Chances = {"Rare.0":35, "Legendary.1":40};
	b.Weights = {"Rare.0.2":15, "HandRare.0.1":3, "Enhanced.0.1":4, "Rare.2.1":5};
	const before = JSON.stringify(b);
	assert.equal(brawl.distribution(b, 0), null);
	assert.equal(brawl.distribution(b, 1), null);
	assert.equal(brawl.modified(b), true);
	assert.equal(JSON.stringify(b), before);
	brawl.customize(b, 0);
	brawl.customize(b, 1);
	assert.deepEqual(brawl.distribution(b, 0), [65, 35, 0]);
	assert.deepEqual(brawl.distribution(b, 1), [60, 0, 40]);
	assert.deepEqual(b.Weights, {"Enhanced.0.1":4, "Rare.2.1":5});
	brawl.setEnhanced(b, 0, 100);
	assert.deepEqual(b.Weights, {"Rare.2.1":5});
});

test("all-round edit is a batch operation and mixed rounds stay distinct on read", () => {
	const b = brawl.create();
	brawl.setDistribution(b, -1, [25, 50, 25]);
	brawl.setEnhanced(b, -1, 0);
	for (let i = 0; i < 5; i++) {
		assert.deepEqual(brawl.distribution(b, i), [25, 50, 25]);
		assert.equal(b.Chances["Enhanced." + i], 0);
	}
	brawl.setDistribution(b, 1, [0, 0, 100]);
	const before = JSON.stringify(b);
	assert.equal(brawl.distribution(b, -1), null);
	assert.equal(brawl.mixed(b, ["Enhanced"]), false);
	assert.equal(JSON.stringify(b), before);
	brawl.setEnhanced(b, -1, 40);
	assert.deepEqual(brawl.distribution(b, 1), [0, 0, 100]);
	brawl.setDistribution(b, -1, null);
	assert.equal(Object.keys(b.Chances).length, 5);
	brawl.setEnhanced(b, -1, null);
	assert.deepEqual(b, brawl.create());
});

test("item weights support exact integer percentages and preserve the old presets", () => {
	const b = brawl.create(), id = "upgrade_eternal_gift";
	for (const value of [0, 1, 37, 50, 137, 200, 400, 723, 999, 1000]) {
		brawl.setItem(b, id, value);
		assert.equal(b.ItemWeights[id], value);
	}
	for (const bad of [-1, 1001, 12.5, NaN, Infinity, "0", null]) {
		brawl.setItem(b, id, bad);
		assert.equal(b.ItemWeights[id], 1000);
	}
	brawl.setItem(b, id, 100);
	assert.deepEqual(b, brawl.create());
});

test("individual item overrides survive round resets and default removes them", () => {
	const b = brawl.create();
	brawl.setItem(b, "upgrade_shrink_ray", 0);
	brawl.setItem(b, "upgrade_shadow_strike", 200);
	brawl.setItem(b, "upgrade_unknown", 200);
	brawl.setItem(b, "upgrade_shadow_strike", 1001);
	brawl.customize(b, -1);
	brawl.setDistribution(b, -1, null);
	assert.deepEqual(b.ItemWeights, { upgrade_shrink_ray: 0, upgrade_shadow_strike: 200 });
	assert.equal(brawl.qualityChanged(b), false);
	assert.equal(brawl.modified(b), true);
	for (const id of Object.keys(b.ItemWeights)) brawl.setItem(b, id, 100);
	assert.deepEqual(b, brawl.create());
});
