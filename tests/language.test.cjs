const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function panel(language) {
	const ctx = vm.createContext({
		document: {
			cookie: "chaoslock_lang=" + language,
			documentElement: {},
			createTreeWalker: () => ({ nextNode: () => false }),
			querySelectorAll: () => []
		},
		NodeFilter: { SHOW_TEXT: 4 }, structuredClone
	});
	ctx.window = ctx;
	for (const script of ["en", "i18n", "events", "game-en"]) {
		const source = fs.readFileSync(path.resolve(__dirname, "../ChaoslockServer/ui", script + ".js"), "utf8");
		vm.runInContext(source, ctx, { filename: script + ".js" });
	}
	ctx.ChaosLang.localizeGame();
	return ctx;
}

test("English labels cover the game catalogues without changing mechanics or user data", () => {
	const cn = panel("zh"), en = panel("en");
	assert.equal(cn.ChaosItems.upgrade_close_range.name, "近身决斗");
	assert.equal(en.ChaosItems.upgrade_close_range.name, "Close Quarters");
	assert.equal(en.ChaosAbilities.citadel_ability_hook[0], "Grapple Arm");
	for (const table of ["ChaosItems", "ChaosItemEffects", "ChaosEffectItems", "ChaosBrokerItems"]) {
		for (const [id, item] of Object.entries(cn[table])) {
			const localized = en[table][id];
			assert.ok(localized.name && !/[一-龥]/.test(localized.name), id);
			for (const field of ["stats", "values", "extras"]) {
				for (const [i, row] of (item[field] || []).entries()) {
					const translated = localized[field][i];
					assert.doesNotMatch(translated[1], /[一-龥]/, id);
					assert.equal(translated[0], row[0]);
					assert.deepEqual([...translated.slice(2)], [...row.slice(2)]);
				}
			}
		}
	}
	for (const [id, ability] of Object.entries(en.ChaosAbilities)) {
		assert.doesNotMatch(ability[0], /[一-龥]/, id);
		assert.deepEqual([...ability.slice(1)], [...cn.ChaosAbilities[id].slice(1)]);
	}
	const fresh = ctx => JSON.stringify(ctx.ChaosNewMode("demo", "设置"));
	assert.equal(fresh(en), fresh(cn));
	assert.doesNotMatch(JSON.stringify(en.ChaosEvents), /[一-龥]/);
	assert.doesNotMatch(JSON.stringify(en.ChaosHeroes), /[一-龥]/);
});

test("English templates preserve user strings and all positional placeholders", () => {
	const { ChaosEnglish, ChaosLang: { text, status } } = panel("en");
	const slots = s => (s.match(/\{\d+\}/g) || []).sort();
	for (const [key, value] of Object.entries(ChaosEnglish)) {
		for (const translation of [value].flat()) {
			assert.deepEqual(slots(translation), slots(key), key);
			assert.doesNotMatch(translation, /[一-龥]/, key);
		}
	}
	assert.equal(text(["删除「", "」？"], "设置 {0} $&"), "Delete “设置 {0} $&”?");
	assert.equal(text(["", " 次重掷"], 1), "1 reroll");
	assert.equal(text(["", " 次重掷"], 2), "2 rerolls");
	assert.equal(status("检查游戏文件 25 个（新链接 1，复制 2）"), "Checked 25 files · 1 linked · 2 copied");
	assert.equal(status("D:\\设置\\游戏"), "D:\\设置\\游戏");
});
