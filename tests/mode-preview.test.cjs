"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
globalThis.window = {};
require("../ChaoslockServer/ui/events.js");

test("size changes distinguish the mode defaults from shop stats, including optional bonuses", () => {
	const p = window.ChaosNewMode("m", "").params.giants_tiny;
	assert.deepEqual(window.ChaosSizeChanges(p), []);
	p.giant.BuffBulletResist = 60;
	p.giant.BonusBaseHealth = 25;
	p.tiny.BonusMoveSpeed = 5;
	const rows = window.ChaosSizeChanges(p);
	assert.deepEqual(rows.map(c => [c.key, c.stat, c.before, c.value]), [
		["giant", "BuffBulletResist", 45, 60], ["giant", "BonusBaseHealth", 0, 25], ["tiny", "BonusMoveSpeed", 7, 5],
	]);
	p.giant.BuffBulletResist = 45;
	assert.equal(window.ChaosSizeChanges(p).length, 2);
});

test("new modes and standalone servers use the same 30-second event schedule", () => {
	const { random, match } = window.ChaosNewMode("m", "");
	const fs = require("node:fs");
	const config = JSON.parse(fs.readFileSync(require.resolve("../configs/Chaoslock/Chaoslock.jsonc"), "utf8").replace(/^\/\/.*$/gm, ""));
	assert.equal(match.warmup, 25);
	assert.equal(config.WarmupSeconds, 25);
	assert.deepEqual([random.first, random.interval], [30, 30]);
	assert.deepEqual([config.FirstEventDelaySeconds, config.IntervalSeconds], [30, 30]);
	for (const field of ["WarningSeconds", "WarningText", "SinnersRemoveOnEnd"]) assert.ok(!(field in config));
});
