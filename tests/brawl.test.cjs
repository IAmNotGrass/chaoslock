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
	assert.equal(brawl.summary(a, true), "每回合 3 轮 · 三选一 · 1 次重掷");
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
	assert.match(brawl.summary(copy, true), /已修改权重$/);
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

test("bonus counts are independent, sparse per round and distinct from native compensation", () => {
	const b = brawl.create();
	assert.equal(brawl.bonusDistribution(b, -1), null);
	brawl.setDistribution(b, 1, [75, 20, 5]);
	brawl.setEnhanced(b, 1, 65);
	const original = structuredClone(b);
	brawl.setBonus(b, -1, [100, 0, 0]);
	assert.deepEqual(brawl.bonusDistribution(b, -1), [100, 0, 0]);
	brawl.setBonus(b, 1, [12, 34, 54]);
	const saved = JSON.parse(JSON.stringify(b));
	assert.deepEqual(brawl.bonusDistribution(saved, 1), [12, 34, 54]);
	assert.equal(brawl.bonusDistribution(saved, -1), null);
	assert.deepEqual(saved, b);
	brawl.setBonus(saved, 1, null);
	assert.deepEqual(brawl.bonusDistribution(saved, 0), [100, 0, 0]);
	assert.equal(brawl.bonusDistribution(saved, 1), null);
	brawl.setBonus(saved, -1, null);
	assert.deepEqual(saved, original);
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

test("Broker stock and percentages stay separate across standard, brawl and the normal pool", () => {
	const stock = Object.entries(window.ChaosBrokerItems);
	assert.equal(stock.length, 67);
	assert.equal(stock.filter(([, it]) => !it.noBrawl).length, 56);
	assert.ok(stock.every(([id]) => !Object.hasOwn(window.ChaosItems, id)));
	const standard = window.ChaosNewMode("a", "").match, b = brawl.create();
	brawl.setItem(standard, "upgrade_snow_day", 50, true);
	brawl.setItem(b, "upgrade_snow_day", 200, true);
	brawl.setItem(b, "upgrade_snow_day", 0);
	brawl.setItem(b, "upgrade_shrink_ray", 150, true);
	assert.deepEqual(standard.BrokerWeights, { upgrade_snow_day: 50 });
	assert.deepEqual(b.BrokerWeights, { upgrade_snow_day: 200 });
	assert.equal(b.ItemWeights, undefined);
	assert.equal(brawl.modified(b), true);
	brawl.setItem(b, "upgrade_snow_day", 100, true);
	assert.deepEqual(b, brawl.create());
});

test("Christmas is opt-in per mode and disabling it keeps saved weights dormant", () => {
	const standard = window.ChaosNewMode("holiday", "").match, b = brawl.create();
	assert.equal(brawl.christmas(standard), false);
	assert.equal(brawl.christmas(b), false);
	brawl.setItem(b, "upgrade_snow_day", 200, true);
	assert.equal(brawl.christmas(b), true);
	b.ChristmasMode = false;
	assert.equal(brawl.modified(b), false);
	assert.equal(b.BrokerWeights.upgrade_snow_day, 200);
	b.ChristmasMode = true;
	assert.equal(brawl.modified(b), true);
	assert.equal(brawl.christmas(standard), false);
});

test("native wheel guides use per-card samples without creating overrides", () => {
	const draft = brawl.create();
	const ref = require("./StreetBrawl/reference-6947.json");
	assert.equal(ref.matches, 500);
	for (const kind of ["quality", "bonus", "enhanced"]) {
		const all = brawl.reference(kind, -1);
		assert.equal(all.total, 180000);
		assert.equal(all.matches, ref.matches);
		const rows = brawl.rounds.map(r => brawl.reference(kind, r));
		for (const [i, row] of rows.entries()) {
			const sample = ref.rounds[i];
			const counts = sample.counts;
			assert.equal(row.total, 36000);
			assert.equal(row.matches, ref.matches);
			assert.deepEqual(row.counts, kind === "quality" ? counts.slice(0, 3) :
				kind === "enhanced" ? [counts[3], sample.cards - counts[3]] : counts.slice(4));
			assert.equal(row.counts.reduce((a, b) => a + b), row.total);
			assert.equal(row.guide.reduce((a, b) => a + b), 100);
			assert.ok(row.guide.every(v => Number.isInteger(v) && v >= 0));
		}
		assert.deepEqual(all.counts, all.counts.map((_, i) => rows.reduce((n, row) => n + row.counts[i], 0)));
	}
	assert.deepEqual(brawl.reference("quality", -1).labels, ["≈91.1%", "≈7.5%", "≈1.4%"]);
	assert.equal(brawl.reference("quality", 0).labels[2], "未见");
	assert.equal(brawl.reference("enhanced", -1).counts[0], 12489);
	assert.ok(brawl.reference("bonus", -1).labels[2].endsWith("%"));
	assert.equal(brawl.bonusDistribution(draft, -1), null);
	assert.equal(brawl.distribution(draft, -1), null);
	assert.equal(brawl.modified(draft), false);
});

test("equipment budgets are native until edited, never a hero Souls grant", () => {
	const b = brawl.create(), before = JSON.stringify(b);
	assert.deepEqual(brawl.rounds.map(i => brawl.itemBudget(b, i)), [5600, 8000, 11200, 12800, 19200]);
	assert.equal(JSON.stringify(b), before);
	brawl.setBudget(b, 0, 4000);
	assert.equal(brawl.itemBudget(b, 0), 4000);
	assert.equal(brawl.itemBudget(b, 1), 8000);
	assert.equal(brawl.qualityChanged(b), true);
	assert.deepEqual(b.ItemBudgets, {"0":4000});
	brawl.setBudget(b, 0, 5600);
	assert.equal(JSON.stringify(b), before);
});

test("weight edits default to unlimited only for affected rounds and keep the old target on restore", () => {
	const b = brawl.create();
	brawl.setBudget(b, 0, 4000);
	brawl.setDistribution(b, 0, [60,20,20]);
	assert.equal(brawl.itemBudget(b, 0), null);
	assert.equal(brawl.itemBudget(b, 1), 8000);
	brawl.setBudget(b, 0, 7200);
	assert.equal(brawl.itemBudget(JSON.parse(JSON.stringify(b)), 0), 7200);
	brawl.setBudget(b, 0, null);
	assert.equal(brawl.itemBudget(b, 0), null);
	brawl.setDistribution(b, 0, null);
	assert.equal(brawl.itemBudget(b, 0), 4000);
	brawl.setBonus(b, 2, [0,90,10]);
	brawl.setEnhanced(b, 1, 0);
	assert.deepEqual(brawl.rounds.map(i => brawl.itemBudget(b,i)), [4000,null,null,12800,19200]);
	b.BrokerWeights = {upgrade_snow_day: 0};
	assert.equal(brawl.itemBudget(b, 0), 4000);
	b.ItemWeights = {upgrade_close_range: 0};
	assert.ok(brawl.rounds.every(i => brawl.itemBudget(b,i) == null));
	delete b.ItemWeights;
	brawl.setDistribution(b, -1, [50,50,0]);
	assert.ok(brawl.rounds.every(i => brawl.itemBudget(b,i) == null));
});

test("item budget choices are attainable for each hand and pick count", () => {
	const b = brawl.create();
	for (const Hands of [3,4,5]) for (const Picks of [1,2]) {
		Object.assign(b, {Hands,Picks});
		const prices = brawl.budgetOptions(b);
		assert.equal(prices[0], 800 * Hands * Picks);
		assert.equal(prices.at(-1), 6400 * Hands * Picks);
		assert.ok(brawl.rounds.every(i => prices.includes(brawl.itemBudget(b,i))));
		assert.equal(brawl.itemBudget(b,0), (5600 + (Hands - 3) * 3200) * Picks);
	}
	brawl.setBudget(b, 0, 64000);
	b.Hands = 3;
	b.Picks = 1;
	assert.equal(brawl.itemBudget(b, 0), 19200);
	assert.equal(b.ItemBudgets[0], 64000);
});
