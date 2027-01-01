// Optional browser regression. Uses playwright-core and installed Chrome, with no game or server.
// Run from the repository root with node tests/panel-regression.cjs.
const { chromium } = require("playwright-core");
const path = require("node:path");
const fs = require("node:fs");
const assert = require("node:assert/strict");

async function checkPanel(browser, width, height) {
	const page = await browser.newPage({ viewport: { width, height } });
	const errors = [];
	page.setDefaultTimeout(12000);
	page.on("pageerror", error => errors.push(error.message));
	// Give all bundled images the same origin without opening a port.
	await page.route("**/*", route => {
		const url = new URL(route.request().url());
		const name = url.pathname.slice(1);
		const file = path.resolve("ChaoslockServer/ui", name);
		if (url.origin !== "http://localhost" || !/^[\w./-]+$/.test(name) || name.includes("..") ||
			!file.startsWith(path.resolve("ChaoslockServer/ui") + path.sep) || !fs.existsSync(file))
			return route.fulfill({ status: 404, body: "" });
		return route.fulfill({ path: file });
	});
	await page.goto("http://localhost/index.html?demo=live");
	await page.waitForSelector("#page-live.active");
	await page.waitForSelector("#liveMapBox:visible");
	assert.equal(await page.textContent("#liveMap"), "中城");
	await page.click("#restartMatch");
	await page.click("#modalOk");
	await page.waitForSelector("#liveBody.in-hideout");
	assert.equal(await page.textContent("#liveMap"), "藏身处");
	await page.waitForFunction(() => document.getElementById("nowBar").getBoundingClientRect().width === 0);
	assert.equal(await page.isVisible("#liveMapBox"), false);
	assert.equal(await page.isVisible("#matchBots"), false);
	assert.equal(await page.evaluate(() => live.players.some(p => p.bot)), false);
	assert.equal(await page.evaluate(() => document.querySelector(".team-list").scrollWidth <= document.querySelector(".team-list").clientWidth), true);
	await page.click("[data-view=network]");
	await page.locator("#netPlayers tr").first().waitFor();
	assert.deepEqual(await page.evaluate(() => [live, watchingMap, document.body.scrollWidth]), [null, false, width]);

	await page.click("[data-page=home]");
	const bots = page.locator("#roomBots");
	assert.equal(await bots.locator(".setting-summary").textContent(), "不添加");
	await bots.locator("summary").focus();
	await page.keyboard.press("Enter");
	assert.equal(await page.evaluate(() => sideDirty), false);
	await bots.locator(".amber input").fill("9");
	await bots.locator(".sapphire input").fill("2");
	await bots.getByRole("button", { name: "困难" }).click();
	assert.deepEqual(await page.evaluate(() => room.bots), {amber: 6, sapphire: 2, difficulty: "hard"});
	assert.equal(await page.evaluate(() => sideDirty), false);
	await page.fill("#roomPlayers", "6");
	await page.keyboard.press("Tab");
	assert.match(await bots.locator(".hint").textContent(), /最多添加 5/);
	assert.equal(await page.evaluate(() => document.querySelector("#roomBots").scrollWidth <= document.querySelector("#roomBots").clientWidth), true);
	await page.click("[aria-controls=sideSettingsBody]");
	await page.locator("#sideSettingsBody .stepper button").nth(1).click();
	const expected = await page.evaluate(() => sideMode.match.warmup);
	assert.notEqual(expected, 25);
	await page.click("[data-page=modes]");
	await page.waitForSelector("#page-modes.active");
	assert.equal(await page.evaluate(() => modeById(selectedId).match.warmup), expected);
	await page.click("[data-page=home]");
	await page.click("[aria-controls=sideSettingsBody]");

	// Reject one write, then retry the retained draft through the normal control.
	assert.equal(await page.evaluate(async expected => {
		const send = host.send;
		host.send = message => {
			if (message.type === "saveMode") finishSide("Simulated disk failure");
			else send(message);
		};
		sideMode.match.warmup = 16;
		queueSideSave();
		const ok = await saveSide();
		host.send = send;
		return !ok && warnOnClose && sideMode.match.warmup === 16 && modeById(selectedId).match.warmup === expected;
	}, expected), true);
	await page.locator("#sideSaveStatus button").first().click();
	await page.waitForFunction(() => !warnOnClose && modeById(selectedId).match.warmup === 16);
	assert.equal(await page.evaluate(() => readModes({ custom: [{ id: "invalid" }, structuredClone(sideMode)] }).length), 1);
	assert.deepEqual(await page.evaluate(() => {
		const mode = Hands => ({ base: "streetBrawl", brawl: { Hands, Picks: 1, UnlimitedRerolls: false, Rerolls: 1 } });
		currentPack = packOptions(mode(3));
		return [needsBrawlRestart(mode(3)), needsBrawlRestart(mode(5))];
	}), [false, true]);
	await page.evaluate(async () => {
		sideMode.match.warmup = 21;
		queueSideSave();
		await confirmClose(false);
	});
	assert.equal(await page.evaluate(() => !sideDirty && modeById(selectedId).match.warmup === 21), true);
	// One shared UI, one preference per viewer. Game IDs, the user's text, and
	// the units used to serialize item overrides must survive localization.
	const passive = () => {
		const it = window.ChaosItems.upgrade_close_range;
		const e = { give: true, version: "normal", stats: { CloseRangeBonusDamageRange: 17 } };
		syncPassive(e, it);
		return e;
	};
	const original = await page.evaluate(passive);
	assert.ok(original.statMeters.includes("CloseRangeBonusDamageRange"));
	await page.goto("http://localhost/index.html");
	await page.click("#language");
	await page.waitForSelector("html[lang=en]");
	await page.reload();
	assert.equal(await page.textContent("#nav [data-page=home] span"), "Host");
	assert.deepEqual(await page.evaluate(passive), original);
	await page.click("[data-page=modes]");
	await page.fill("#mTitle", "设置 {0} & <new>");
	await page.click("#language");
	assert.equal(await page.getAttribute("html", "lang"), "en");
	assert.equal(await page.inputValue("#mTitle"), "设置 {0} & <new>");
	await page.locator("[data-control=skills]").getByText("Shared", { exact: true }).click();
	await page.locator("#detail").getByText("Edit", { exact: true }).first().click();
	await page.click('#detail [data-open="2"]');
	await page.fill(".hero-picker input", "Grapple Arm");
	await page.click("[data-pick=hero_bebop]");
	assert.equal(await page.evaluate(() => draft.params.hero_copy.slots[2]), "hero_bebop");
	await page.click("#workTabs [data-sel=add-item]");
	await page.click("[data-item=upgrade_close_range]");
	assert.match(await page.innerText("#detail"), /Close Quarters/);
	await page.click("#workTabs [data-sel=random]");
	await page.click("[data-base=streetBrawl]");
	await page.click("#workTabs [data-sel=match]");
	await page.click("[data-pool=wheel] summary");
	await page.click("[data-economy-open]");
	const budget = page.locator(".round-grant select");
	assert.equal(await budget.inputValue(), "5600");
	assert.equal(await page.locator("select[data-hand]").count(), 0);
	await budget.selectOption("4000");
	await page.click('[data-round="1"]');
	assert.equal(await budget.inputValue(), "8000");
	await page.click('[data-round="0"]');
	assert.equal(await budget.inputValue(), "4000");
	await page.locator(".quality .tier-track button").first().press("ArrowLeft");
	assert.equal(await budget.inputValue(), "");
	assert.equal(await budget.locator("option:checked").innerText(), "Unlimited");
	await budget.selectOption("7200");
	await page.click("[data-souls-reset]");
	assert.equal(await budget.inputValue(), "");
	await page.click(".quality [data-restore]");
	assert.equal(await budget.inputValue(), "4000");
	await page.click("[data-souls-reset]");
	assert.equal(await budget.inputValue(), "5600");
	await page.locator("#detail").getByRole("button", {name: "5", exact: true}).first().click();
	assert.equal(await budget.inputValue(), "12000");
	await budget.selectOption("8000");
	assert.match(await page.innerText("#detail"), /Enhanced chance/);
	assert.match(await page.innerText("#recipe"), /1 reroll\b/);
	assert.equal(await page.evaluate(() => document.body.scrollWidth), width);
	await page.click("#mUse");
	await page.waitForSelector("#page-home.active");
	assert.equal(await page.textContent("#sideTitle"), "设置 {0} & <new>");
	assert.deepEqual(await page.evaluate(() => modeById(selectedId).brawl.ItemBudgets), {"0": 8000});
	await bots.locator("summary").click();
	await bots.locator(".amber input").fill("5");
	await bots.getByRole("button", { name: "Easy" }).click();
	assert.deepEqual(await page.evaluate(() => room.brawlBots), {amber: 4, sapphire: 0, difficulty: "easy"});
	assert.equal(await page.evaluate(() => room.bots.amber), 0);
	assert.ok(await bots.locator(".sapphire .setting-title").evaluate(el => el.clientHeight <= 30));
	assert.ok(await page.isVisible("#launch"));
	const startRoom = await page.evaluate(() => {
		const send = host.send;
		let payload;
		host.send = message => { if (message.type === "start") payload = message.room; };
		document.querySelector("#launch").click();
		host.send = send;
		return payload;
	});
	assert.equal(startRoom.brawlBots.difficulty, "easy");
	assert.equal(startRoom.brawlBots.amber, 4);
	await page.click("#language");
	await page.waitForSelector("html[lang=zh-CN]");
	assert.equal(await page.textContent("#nav [data-page=home] span"), "开局");
	assert.deepEqual(errors, []);
	await page.close();
	console.log(`Panel ${width}×${height} passed`);
}

(async () => {
	const browser = await chromium.launch({ channel: "chrome", headless: true });
	try {
		for (const [width, height] of [[1200, 800], [980, 640]]) await checkPanel(browser, width, height);
	} finally {
		await browser.close();
	}
})().catch(error => { console.error(error); process.exitCode = 1; });
