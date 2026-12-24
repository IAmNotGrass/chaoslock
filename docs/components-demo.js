"use strict";

// This page has no bridge to the app. Only these local sample values change.
const { settingsGroup, settingRow, expandableRow, setSummary, switchControl, choices, numberControl } = window.ChaosUI;
const Brawl = window.ChaosBrawl;
const brawl = Brawl.create();
const imageRoot = "../ChaoslockServer/ui/game-image/";
const defaults = { shop: "原版", rebuy: false, flex: false, hands: 3, double: false, rolls: 1, unlimited: false };
const draft = { ...defaults };
const resets = [];

function icon(id) {
	const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
	svg.classList.add("ic");
	const use = document.createElementNS(svg.namespaceURI, "use");
	use.setAttribute("href", "#i-" + id);
	svg.append(use);
	return svg;
}

function update(key) {
	return value => {
		draft[key] = value;
		if (key === "hands" || key === "double") {
			brawl.Hands = draft.hands;
			brawl.Picks = draft.double ? 2 : 1;
			wheelControl.sync();
		}
		refresh();
	};
}

function toggle(key, title) {
	const control = switchControl(draft[key], update(key));
	const input = control.querySelector("input");
	resets.push(() => { input.checked = defaults[key]; });
	return settingRow({ title }, control);
}

function choice(key, title, labels) {
	const control = choices(labels, draft[key], update(key));
	const initial = control.querySelector('[aria-pressed="true"]');
	resets.push(() => window.ChaosUI.pressOne(control, initial));
	return settingRow({ title }, control);
}

const rollsTitle = "每回合重掷";
const rolls = numberControl({ title: rollsTitle, value: draft.rolls, min: 0, max: 99 }, update("rolls"));
const rollsRow = settingRow({ title: rollsTitle, hint: "关闭无限重掷后可调整" }, rolls.control);
document.querySelector("#settings").append(
	settingsGroup("商店与背包", [
		choice("shop", "商店版本", ["原版", "加强版", "异化版"].map(s => [s, s])),
		toggle("rebuy", "重复购买"),
		toggle("flex", "解锁弹性槽位"),
	]),
	settingsGroup("乱斗选物", [
		choice("hands", "每回合选物", [3, 4, 5].map(n => [n, n + " 轮"])),
		toggle("double", "三选二"),
		rollsRow,
		toggle("unlimited", "无限重掷"),
	])
);

const wheelControl = window.ChaosWeights.wheelEditor(brawl, refresh, { embedded: true });
const wheel = expandableRow({
	title: "轮盘权重", hint: "魂魄 · 品质 · 加强 · 附赠", name: "weights", icon: icon("sliders")
}, [wheelControl.control]);
const stock = expandableRow({
	title: "物品权重", hint: "武器 · 活力 · 元灵 · 传说", name: "weights", icon: icon("layers")
}, []);
const warning = document.createElement("div");
warning.id = "warning";
warning.setAttribute("role", "alert");
let dismiss;
const itemControl = window.ChaosWeights.itemEditor(stock, brawl, () => { wheelControl.sync(); refresh(); }, {
	imageRoot, brawl: true,
	warn(message) {
		clearTimeout(dismiss);
		warning.textContent = message;
		dismiss = setTimeout(() => { warning.textContent = ""; }, 4000);
	}
});
stock.querySelector(".draft-head").append(warning);
stock.querySelector("[data-clear-items]").textContent = "还原物品权重";
document.querySelector("#weights").append(settingsGroup("选物权重", [wheel, stock]));

function refresh() {
	rolls.disable(draft.unlimited);
	const hint = rollsRow.querySelector(".setting-hint");
	hint.hidden = !draft.unlimited;
	const input = rolls.control.querySelector("input");
	if (draft.unlimited) input.setAttribute("aria-describedby", hint.id);
	else input.removeAttribute("aria-describedby");
	const normal = !Brawl.qualityChanged(brawl);
	const distribution = Brawl.distribution(brawl, -1);
	const quality = Brawl.mixed(brawl, ["Rare", "Legendary"]) ? "各回合不同" :
		distribution ? ["普通", "稀有", "传说"].map((name, i) => name + " " + distribution[i] + "%").join(" · ") : "原版";
	const enhanced = Brawl.mixed(brawl, ["Enhanced"]) ? "各回合不同" :
		brawl.Chances?.["Enhanced.0"] == null ? "原版" : brawl.Chances["Enhanced.0"] + "%";
	setSummary(wheel, normal ? "原版" : "已调整");
	const bonuses = Brawl.bonusDistribution(brawl, -1);
	const bonus = Brawl.mixed(brawl, ["BonusOne", "BonusTwo"]) ? "各回合不同" :
		bonuses ? ["不附赠", "1 件", "2 件"].map((name, i) => name + " " + bonuses[i] + "%").join(" · ") : "原版";
	const weights = Object.values(brawl.ItemWeights || {});
	const count = weights.length;
	const banned = weights.filter(v => v === 0).length;
	const changed = count ? "已改 " + count + " 件" : "原版";
	setSummary(stock, changed);
	const values = [
		["商店", [draft.shop, draft.rebuy && "重复购买", draft.flex && "解锁弹性槽位"].filter(Boolean).join(" · ")],
		["每回合选物", draft.hands + " 轮 · " + (draft.double ? "三选二" : "三选一")],
		["重掷", draft.unlimited ? "无限" : draft.rolls + " 次"],
		["品质分配", quality],
		["加强概率", enhanced],
		["附赠物品", bonus],
		["物品权重", changed + (banned ? " · 禁用 " + banned + " 件" : "")]
	];
	const list = document.querySelector("#values");
	for (const [i, [title, value]] of values.entries()) {
		if (!list.children[i]) {
			const row = document.createElement("div");
			row.append(document.createElement("dt"), document.createElement("dd"));
			row.firstChild.textContent = title;
			list.append(row);
		}
		const dd = list.children[i].lastChild;
		if (dd.textContent !== value) dd.textContent = value;
		dd.toggleAttribute("data-changed", dd.dataset.initial !== undefined && dd.dataset.initial !== value);
		dd.dataset.initial ??= value;
	}
	const dirty = !normal || count > 0 || Object.keys(defaults).some(key => draft[key] !== defaults[key]);
	document.querySelector("#state").textContent = dirty ? "已修改" : "默认";
}

document.querySelector("#reset").onclick = () => {
	Object.assign(draft, defaults);
	Object.assign(brawl, Brawl.create());
	delete brawl.ItemBudgets;
	delete brawl.Chances;
	delete brawl.ItemWeights;
	warning.textContent = "";
	wheelControl.sync();
	itemControl.sync();
	for (const reset of resets) reset();
	rolls.set(defaults.rolls);
	refresh();
};
refresh();

// Review links open the requested control without changing its values.
function revealEditor() {
	if (location.hash === "#items") stock.open = true;
	if (location.hash === "#wheel") wheel.open = true;
}
window.addEventListener("hashchange", revealEditor);
revealEditor();
