"use strict";
const { english, status: hostStatus } = window.ChaosLang;
// The window's whole UI. It talks to the app through messages (WebView2's postMessage): the app
// sends state, log lines, modes and settings; the page sends what the user did. Opened in a normal
// browser there's no app, and mock.js plays its part with made-up data.

const $ = (s, el = document) => el.querySelector(s);
const $$ = (s, el = document) => [...el.querySelectorAll(s)];
// Rust injects RemoteHost in both its desktop window and browser panel. WebView2 also
// exposes chrome.webview in the Rust window, but only the C# app handles its messages.
const host = window.RemoteHost || (window.chrome && window.chrome.webview
	? { send: m => window.chrome.webview.postMessage(m), on: fn => window.chrome.webview.addEventListener("message", e => fn(e.data)) }
	: window.MockHost);

const { esc } = window.ChaosUI;
const run = text => host.send({ type: "command", text });
const Rules = window.ChaosRules;
const EventPool = window.ChaosEventPool;
const EVENTS = Object.fromEntries(window.ChaosEvents.map(e => [e.id, e]));
const icon = id => `<svg class="ic"><use href="#i-${id}"/></svg>`;
const { pressOne, segmented, stepper, stepperHtml, timeInput, settingsGroup, settingRow, expandableRow, setSummary, switchControl, choices, numberControl } = window.ChaosUI;
// A picture from the player's own game files (the app serves game-image/…); hidden if it can't be had.
const gameImg = (id, cls = "gimg") => window.ChaosGameImages[id]
	? `<img class="${cls}" src="game-image/${window.ChaosGameImages[id]}" alt="" onerror="this.remove()">` : "";
const fmtTime = s => { s = Math.max(0, Math.round(s)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, x = s % 60; return (h ? `${h}:${String(m).padStart(2, "0")}` : `${m}`) + `:${String(x).padStart(2, "0")}`; };

// ── Pages ─────────────────────────────────────────────────────
async function showPage(page, editSelected = false) {
	if ($("#page-" + page).classList.contains("active")) return;
	if (sideDirty && !await saveSide()) return;
	if ($("#page-modes").classList.contains("active")) {
		if (!await leaveDraft()) return;
		setDraftWarning(false);
	}
	if (page !== "live") $(".live-actions .menu").open = false;
	if (page === "modes") {
		if (editSelected && sideMode) editMode(sideMode);
		else newMode();
	}
	$$("#nav button").forEach(b => b.dataset.page === page ? b.setAttribute("aria-current", "page") : b.removeAttribute("aria-current"));
	$$(".page").forEach(s => s.classList.toggle("active", s.id === "page-" + page));
	syncMap();
	syncReplays();
	network.sync();
}
$$("#nav button").forEach(b => b.addEventListener("click", () => showPage(b.dataset.page)));
$$("[data-goto]").forEach(b => b.addEventListener("click", () => showPage(b.dataset.goto)));
$("#toModes").addEventListener("click", () => showPage("modes", true));

let devMode = false;
function setDevMode(on) {
	devMode = on;
	$("#devMode").checked = on;
	$$("[data-dev]").forEach(el => el.hidden = !on);
	if (!on && $("#page-advanced").classList.contains("active")) showPage("settings");
}
$("#devMode").addEventListener("change", e => { setDevMode(e.target.checked); host.send({ type: "setDevMode", on: e.target.checked }); });

$$("#advTabs button").forEach(b => b.addEventListener("click", () => {
	pressOne($("#advTabs"), b);
	$$("#page-advanced .tab").forEach(t => t.classList.toggle("active", t.id === "tab-" + b.dataset.tab));
}));

// ── Server state ──────────────────────────────────────────────
const STATES = {
	stopped: [tx("未启动"), "stopped"], preparing: [tx("准备中…"), "busy"], loading: [tx("加载地图中…"), "busy"],
	running: [tx("运行中"), "running"], stopping: [tx("停止中…"), "busy"], failed: [tx("启动失败"), "failed"],
};
const mapLabel = id => id === "dl_hideout" ? tx("藏身处") : id === "dl_midtown" ? tx("中城") : id;
let serverState = "stopped", serverUp = false;
function setState(state, detail) {
	serverState = state;
	const [text, look] = STATES[state] || STATES.stopped;
	$("#state").dataset.state = look;
	$("#stateText").textContent = detail ? `${text} · ${mapLabel(detail)}` : text;
	serverUp = state === "running";
	$("#stopBtn").hidden = !serverUp && state !== "loading";
	$("#liveDot").hidden = state !== "running";
	// The console is available during map loading, before the join address arrives.
	$$("[data-console]").forEach(b => b.disabled = !serverUp && state !== "loading");
	$$("[data-needs-server]").forEach(b => b.disabled = !serverUp);
	$$(".ev").forEach(b => b.disabled = !serverUp);
	$("#bonusPick").disabled = !serverUp;
	$$("[data-offline]").forEach(n => n.hidden = serverUp);
	if (!serverUp) setConnect(null);
	else network.sync();
	syncMap();
	renderSide();
}
$("#stopBtn").addEventListener("click", async () => {
	if (await confirmBox(tx("停止服务器"), tx("所有玩家会被断开，当前对局结束。"), tx("停止"), true)) host.send({ type: "stop" });
});

let invitation = "", copyTimer;
function setConnect(command) {
	invitation = command || "";
	network.sync();
	$("#connect").hidden = !invitation;
	const locked = invitation.startsWith("password ");
	$("#inviteLabel").textContent = locked ? tx("含房间密码") : tx("加入命令");
	const address = invitation.lastIndexOf("; connect ");
	$("#connectCmd").textContent = !locked ? invitation : address < 0 ? "" : invitation.slice(address + 2);
	$("#copy").disabled = !invitation;
	clearTimeout(copyTimer);
	$("#copy").innerHTML = icon("copy") + tx("复制邀请");
}
$("#copy").addEventListener("click", async () => {
	const text = invitation;
	if (!text) return;
	try {
		await host.send({ type: "copy", text });
		if (text !== invitation) return;
		$("#copy").innerHTML = icon("check") + tx("已复制");
		clearTimeout(copyTimer);
		copyTimer = setTimeout(() => $("#copy").innerHTML = icon("copy") + tx("复制邀请"), 1600);
	} catch {
		if (text === invitation) dialog(tx("手动复制邀请"), tx("浏览器未能写入剪贴板，请复制下面的加入命令。"), { input: text, readonly: true, ok: tx("完成"), cancel: null });
	}
});

// ── Dialogs, banner, status line ──────────────────────────────
function dialog(title, text, { ok = tx("确定"), cancel = tx("取消"), input = null, readonly = false, danger = false } = {}) {
	$("#modalTitle").textContent = title;
	$("#modalText").textContent = text;
	$("#modalOk").textContent = ok;
	$("#modalOk").className = danger ? "btn danger" : "btn primary";
	$("#modalCancel").textContent = cancel;
	$("#modalCancel").hidden = cancel === null;
	const area = $("#modalInput");
	area.hidden = input === null;
	area.value = input ?? "";
	area.readOnly = readonly;
	const previous = document.activeElement;
	$("#modal").hidden = false;
	if (input !== null) { area.focus(); if (readonly) area.select(); }
	else (cancel === null ? $("#modalOk") : $("#modalCancel")).focus();
	return new Promise(resolve => {
		const done = answer => {
			$("#modal").hidden = true;
			$("#modal").onkeydown = $("#modalOk").onclick = $("#modalCancel").onclick = null;
			previous?.focus();
			resolve(answer);
		};
		$("#modal").onkeydown = e => {
			if (e.key === "Escape") {
				e.stopPropagation();
				(cancel === null ? $("#modalOk") : $("#modalCancel")).click();
			}
			if (e.key !== "Tab") return;
			const controls = $$("#modal textarea, #modal button").filter(n => !n.hidden);
			const i = controls.indexOf(document.activeElement);
			e.preventDefault();
			controls[(i + (e.shiftKey ? -1 : 1) + controls.length) % controls.length].focus();
		};
		$("#modalOk").onclick = () => done(input === null ? true : area.value);
		$("#modalCancel").onclick = () => done(input === null ? false : null);
	});
}
// Asks before doing something; danger: it can't be undone (delete, kick, discard, stop).
const confirmBox = (title, text, ok, danger = false) => dialog(title, text, { ok, danger });

let bannerTimer;
// tone: "" (it worked), "danger" (it failed) or "accent" (news); see .banner in components.css.
function showBanner(text, tone = "", seconds = 0) {
	$("#bannerText").textContent = text;
	$("#banner").className = "banner" + (tone ? " " + tone : "");
	$("#banner").hidden = false;
	clearTimeout(bannerTimer);
	if (seconds > 0) bannerTimer = setTimeout(() => $("#banner").hidden = true, seconds * 1000);
}
$("#bannerClose").addEventListener("click", () => $("#banner").hidden = true);
const setStatus = text => $("#statusline").textContent = text || "";

// ── Modes ─────────────────────────────────────────────────────
let currentPack = null;
let modes = [], selectedId = null, currentId = null, editId = null;
const modeById = id => modes.find(m => m.id === id);
const heroName = id => { const h = window.ChaosHeroes.find(x => x[0] === id); return !h ? id : english ? h[2] : `${h[1]}（${h[2]}）`; };
const heroDisplay = id => window.ChaosHeroes.find(x => x[0] === id)?.[1] || id;
const abilityName = id => window.ChaosAbilities[id]?.[0] || id;
// An ability's icon from the player's game files, with its name under it.
const abilityImg = id => window.ChaosAbilities[id] ? `<img class="ab" src="game-image/${window.ChaosAbilities[id][1]}" alt="" onerror="this.remove()">` : `<span class="ab"></span>`;
// hero_copy's ability in slot i: that slot's hero, else everyone's hero; null while that's random.
const skillSlots = [tx("1 技能"), tx("2 技能"), tx("3 技能"), tx("大招")];
const TEAM_NAME = { amber: tx("隐王"), sapphire: tx("源祖") };
const teamNames = [TEAM_NAME.amber, TEAM_NAME.sapphire];
function capSummary(kit, mode) {
	if (mode.rules.includes("no_cooldown")) return "";
	return kit.cooldowns.flatMap((v, i) => v ? [skillSlots[i] + " ≤ " + v + tx(" 秒")] : []).join(" · ");
}
const copySlot = (p, i) => { const h = p.slots?.[i] || p.hero; return h ? window.ChaosHeroKits[h]?.[i] : null; };
// An event's one-liner, with the mode's settings for it filled in.
function ruleDesc(id, params) {
	const p = params?.[id] || window.ChaosRuleParams[id];
	switch (id) {
		case "lash_kit": return tx`满级 Lash 技能组，除大招外冷却 ${p.cooldown} 秒`;
		case "plants_zombies": return tx`一队僵尸（技能冷却 ${p.zombie} 秒），一队植物（迷你炮台 ${p.turret} 秒、灵体墙 ${p.wall} 秒）`;
		case "hero_copy":
			if (p.slots?.some(Boolean)) return tx`所有人用自选的技能组：${[0, 1, 2, 3].map(i => copySlot(p, i) ? abilityName(copySlot(p, i)) : tx("随机")).join(tx("、"))}`;
			return p.hero ? tx`所有人用${heroName(p.hero)}的技能组` : tx("所有人用同一位随机英雄的技能组");
		case "stealth": return tx`暗影突袭 · 无显隐距离，攻击后 ${p.reveal} 秒重新隐身`;
		case "melee_fists": {
			const lock = [p.silence && tx("沉默"), p.disarm && tx("缴械")].filter(Boolean).join(tx("和"));
			return tx`物品换成 ${p.items.length} 件${p.enhanced ? tx("加强版") : ""}近战装备${lock ? tx`，同时被${lock}` : ""}`;
		}
		default: return EVENTS[id].desc;
	}
}
// Every mode carries every rule's settings; ones saved before a setting existed get its default.
function readModes(message) {
	if (message.readError) {
		showBanner(tx("玩法库只读。请修复 modes.json 或从 modes.json.bak 恢复后重启。"), "danger");
		return [];
	}
	const valid = [], counts = new Map();
	for (const item of message.custom || []) counts.set(item?.id, (counts.get(item?.id) || 0) + 1);
	let invalid = 0;
	for (const entry of message.custom || []) {
		try {
			if (typeof entry?.id !== "string" || !entry.id || counts.get(entry.id) !== 1 || typeof entry.title !== "string" ||
				!Array.isArray(entry.rules) || !entry.random?.pool || !entry.match || !entry.bonus ||
				typeof entry.random.pool !== "object" || Array.isArray(entry.random.pool) ||
				(entry.desc != null && typeof entry.desc !== "string") ||
				(entry.items != null && !Array.isArray(entry.items)) || (isBrawl(entry) && !entry.brawl))
				throw new Error(tx("缺少必要设置或标识重复"));
			const mode = withParams(entry);
			modeDescription(mode); // Validate each summary before rendering the rest of the library.
			valid.push(mode);
		} catch (error) {
			invalid++;
			console.warn(tx("无法载入玩法"), entry?.id, error);
		}
	}
	if (invalid) showBanner(invalid + tx(" 个玩法无法载入，原记录已保留。请检查 modes.json。"), "danger");
	return valid;
}
function withParams(m) {
	// Old saves can predate an event. Don't inherit another lobby's weights.
	for (const e of window.ChaosEvents) m.random.pool[e.id] ??= { enabled: false, weight: EventPool.defaults.weight };
	m.params = Object.fromEntries(Object.entries(window.ChaosRuleParams).map(([k, v]) => [k, { ...structuredClone(v), ...(m.params?.[k] || {}) }]));
	for (const { key } of window.ChaosSizeSides)
		m.params.giants_tiny[key] = { ...window.ChaosRuleParams.giants_tiny[key], ...m.params.giants_tiny[key] };
	Rules.upgrade(m);
	// Rebuild cached values against today's item definitions, keeping explicit overrides.
	for (const e of m.items || []) {
		const it = window.ChaosItems[e.item];
		if (e.give === undefined) Object.assign(e, { give: false, active: true, version: "normal" }); // 1.0.4
		if (it) syncPassive(e, it);
	}
	return m;
}
function availableEvents(m) {
	return EventPool.entries(m).live.map(row => row.event);
}
const legendSummary = p => tx`每人 ${p.count} 件 · ${p.enhanced ? tx("加强") : tx("普通")}`;
function ruleSummary(m, g) {
	const ids = Rules.active(m, g), id = ids[0], p = m.params[id];
	if (!id) return g.desc;
	if (g.key === "shop") {
		const parts = ids.map(r => g.options[r] || g.toggles[r]);
		if (m.rules.includes("melee_fists")) parts.push(tx("近战套装期间不能买卖"));
		return parts.join(" · ");
	}
	switch (id) {
		case "hero_copy": {
			const base = p.hero ? heroDisplay(p.hero) : Rules.partialKit(p) ? tx("保留原技能") : tx("随机英雄");
			const swaps = p.slots.flatMap((h, i) => h ? [tx`${skillSlots[i]}换成${abilityName(copySlot(p, i)) || heroDisplay(h)}`] : []);
			const kit = swaps.length > 2 ? p.slots.map((_, i) => abilityName(copySlot(p, i)) || tx("保留原技能")).join(tx("、"))
				: [base, ...swaps].join(tx("，"));
			return [tx`全员共用 · ${kit}`, capSummary(p, m)].filter(Boolean).join("\n");
		}
		case "plants_zombies": {
			if (!p.teams) return ruleDesc(id, m.params);
			const teams = p.teams.map((t, i) => {
				const team = teamNames[i];
				const full = t.slots[0] && t.slots.every(h => h === t.slots[0]);
				const skills = full ? heroDisplay(t.slots[0]) : t.slots.flatMap((h, k) => h ? [abilityName(window.ChaosHeroKits[h]?.[k]) || heroDisplay(h)] : []).join(tx("、"));
				return [team, skills || tx("保留原技能"), capSummary(t, m)].filter(Boolean).join(" · ");
			});
			return teams.join("\n");
		}
		case "shrink": return tx`全员${p.scale > 1 ? tx("放大") : tx("缩小")}至 ${p.scale} 倍`;
		case "giants_tiny": return [tx("随机分队 · 整局生效"), ...window.ChaosSizeSides.map(side => {
			const stats = sideStats(p, side).join(" · ");
			return `${side.name} ×${p[side.key].ModelScaleGrowth}` + (stats ? "\n" + stats : "");
		})].join("\n");
		case "stealth": return tx`暗影突袭 · 无显隐距离\n耐力 +3 · 生命 +350\n隐身近战吸取双抗并造成持续伤害\n显形 ${p.reveal} 秒后重新隐身`;
		case "legendary_item": return legendSummary(p);
		case "melee_fists": return ruleDesc(id, m.params) + tx("，禁止买卖");
		default: return ruleDesc(id, m.params);
	}
}
function ruleName(m, g) {
	const ids = Rules.active(m, g);
	if (ids[0] === "hero_copy") {
		const p = m.params.hero_copy;
		return (p.slots.some(Boolean) ? tx("混搭") : p.hero ? heroDisplay(p.hero) : tx("随机")) + (english ? " kit" : tx("技能组"));
	}
	if (ids[0] === "plants_zombies") return tx("分队技能组");
	if (ids[0] === "shrink" && m.params.shrink.scale > 1) return tx("全员放大");
	if (ids[0] === "giants_tiny") return EVENTS.giants_tiny.title;
	if (g.key === "shop") return ids.map(id => ({ enhanced_shop: tx("加强商店"), corrupted_shop: tx("异化商店"), duplicate_items: tx("重购"), all_flex_slots: tx("全槽位") })[id]).join("·");
	return g.options?.[ids[0]] || g.title;
}
const effectiveItem = e => e.give || (e.active && e.modifier);
const Brawl = window.ChaosBrawl;
const isBrawl = m => m?.base === "streetBrawl";
let brawlRound = -1;
let standardWarmup = 25;
function matchSwitch(title, checked, update) {
	return settingRow({ title }, switchControl(checked, update));
}

function draftSettings(b, changed = renderRecipe) {
	const title = tx("每回合重掷");
	const amount = numberControl({ title, min: 0, max: 99, value: b.Rerolls }, v => {
		b.Rerolls = v;
		changed();
	});
	const countRow = settingRow({ title, hint: tx("关闭无限重掷后可调整") }, amount.control);
	function sync() {
		amount.disable(b.UnlimitedRerolls);
		$(".setting-hint", countRow).hidden = !b.UnlimitedRerolls;
	}
	sync();
	return settingsGroup(tx("选物规则"), [
		settingRow({ title: tx("每回合选物") }, choices([3, 4, 5].map(n => [n, n + (english ? "" : " 轮")]), b.Hands, n => {
			b.Hands = n;
			changed();
		})),
		matchSwitch(tx("三选二"), b.Picks === 2, on => { b.Picks = on ? 2 : 1; changed(); }),
		countRow,
		matchSwitch(tx("无限重掷"), b.UnlimitedRerolls, on => { b.UnlimitedRerolls = on; sync(); changed(); }),
	]);
}

function matchIcon(id) {
	const template = document.createElement("template");
	template.innerHTML = icon(id);
	return template.content.firstElementChild;
}

function itemWeights(options, brawl, broker = false, changed = renderRecipe) {
	const fold = expandableRow({
		title: broker ? tx("圣诞物品权重") : tx("物品权重"),
		hint: broker ? "" : tx("武器 · 活力 · 元灵 · 传说"),
		name: "match-weights", icon: broker ? null : matchIcon("layers")
	}, []);
	window.ChaosWeights.itemEditor(fold, options, changed, {
		broker, brawl, endEdit: endBrawlEdit, warn: message => showBanner(message, "danger", 4)
	});
	return fold;
}

function draftWeights(b) {
	const sync = () => setSummary(wheel, Brawl.qualityChanged(b) ? tx("已调整") : tx("原版"));
	const editor = window.ChaosWeights.wheelEditor(b, field => { sync(); renderRecipe(field); }, {
		embedded: true, round: brawlRound, onRound: i => { brawlRound = i; }, endEdit: endBrawlEdit
	});
	const wheel = expandableRow({
		title: tx("轮盘权重"), hint: tx("魂魄 · 品质 · 加强 · 附赠"),
		name: "match-weights", icon: matchIcon("sliders")
	}, [editor.control]);
	wheel.dataset.pool = "wheel";
	sync();
	return {
		control: settingsGroup(tx("选物权重"), [wheel, itemWeights(b, true, false, field => { editor.sync(); sync(); renderRecipe(field); })]),
		refresh: () => { editor.sync(); sync(); }
	};
}

function activitySettings(options, brawl) {
	const stock = itemWeights(options, brawl, true);
	stock.hidden = !Brawl.christmas(options);
	const christmas = matchSwitch(tx("圣诞模式"), !stock.hidden, on => {
		options.ChristmasMode = on;
		if (!on) stock.open = false;
		stock.hidden = !on;
		renderRecipe();
	});
	const holiday = document.createElement("div");
	holiday.className = "activity-with-options";
	holiday.setAttribute("role", "group");
	holiday.setAttribute("aria-labelledby", $(".setting-title", christmas).id);
	stock.id = "christmas-weights";
	$("input", christmas).setAttribute("aria-controls", stock.id);
	holiday.append(christmas, stock);
	const rows = [holiday];
	if (brawl) rows.push(settingRow({
		title: tx("物品异化"), hint: tx("第 5 回合选物后，可异化 1 件装备")
	}, switchControl(!!options.CorruptionMode, on => {
		if (on) options.CorruptionMode = true;
		else delete options.CorruptionMode;
		renderRecipe();
	})));
	return settingsGroup(tx("活动玩法"), rows);
}

function endBrawlEdit() {
	if (undoSteps.length) undoSteps.at(-1).field = "";
}

function modeParts(m) {
	const count = m.items?.filter(effectiveItem).length;
	return [isBrawl(m) && tx("街头乱斗"), isBrawl(m) && m.brawl.CorruptionMode && tx("物品异化"), Brawl.christmas(isBrawl(m) ? m.brawl : m.match) && tx("圣诞模式"), ...Rules.selected(m).map(g => ruleName(m, g)), count && tx`${count} 件物品`,
		m.random.on && tx("随机事件"), m.bonus.on && tx("击败 Boss 追加事件"),
		m.match.duplicateHeroes && tx("允许重复英雄")].filter(Boolean);
}
function modeDescription(m) {
	if (m.desc) return m.desc;
	const extra = modeParts(m).filter(part => part !== tx("街头乱斗") && !m.title.includes(part));
	if (isBrawl(m)) extra.unshift(Brawl.summary(m.brawl, true));
	if (m.rules.includes("giants_tiny")) {
		const p = m.params.giants_tiny, changes = window.ChaosSizeChanges(p);
		const brief = changes.slice(0, 2).map(c => c.name + (english ? " · " : "") + c.label + " " + statText(c.value, c.unit));
		return [...(brief.length ? brief : [tx`巨人 ×${p.giant.ModelScaleGrowth} · 小人 ×${p.tiny.ModelScaleGrowth}`]),
			changes.length > 2 && tx`另有 ${changes.length - 2} 项调整`, ...extra].filter(Boolean).join(" · ");
	}
	return extra.join(" · ") || (Rules.selected(m).length === 1 ? ruleSummary(m, Rules.selected(m)[0]) :
		[tx`热身 ${m.match.warmup} 秒`, m.match.lockHeroes ? tx("开局锁定英雄") : tx("可换英雄")].join(" · "));
}

// 开局: mode cards and the side panel
const homeSearch = $("#homeSearch");
$("#createMode").addEventListener("click", () => showPage("modes"));
homeSearch.addEventListener("input", renderModeGrid);
function renderModeGrid() {
	const grid = $("#modeGrid");
	grid.replaceChildren();
	if (!modes.length) homeSearch.value = "";
	$("#createMode").hidden = !modes.length;
	homeSearch.parentElement.hidden = modes.length < 8 && !homeSearch.value;
	const query = homeSearch.value.trim().toLowerCase();
	for (const m of modes) {
		const detail = modeDescription(m), street = isBrawl(m);
		if (query && ![m.title, libraryInfo(m), detail].join(" ").toLowerCase().includes(query)) continue;
		const card = document.createElement("button");
		card.className = "mode";
		card.dataset.id = m.id;
		card.setAttribute("aria-pressed", m.id === selectedId);
		card.title = m.title + "\n" + detail;
		// Let short labels wrap together, keeping each separator on the preceding line.
		const description = m.desc ? esc(detail) : detail.split(" · ").map(part => part.length > 12 ? esc(part) : `<span>${esc(part)}</span>`).join("&nbsp;· ");
		card.innerHTML = `<span class="mode-top">${icon(street ? "layers" : "flag")}${street ? tx("街头乱斗") : tx("标准模式")}
				${m.id === currentId ? `<span class="badge ok">${tx("进行中")}</span>` : ""}</span>
			<span class="mode-name"><b>${esc(m.title)}</b>${icon("check")}</span>
			<span class="mode-desc">${description}</span>`;
		card.addEventListener("click", async () => {
			if (m.id === selectedId) return;
			if (sideDirty && !await saveSide()) return;
			selectedId = m.id;
			$$(".mode[data-id]", grid).forEach(c => {
				c.setAttribute("aria-pressed", c === card);
			});
			renderSide();
		});
		const slot = document.createElement("div");
		slot.className = "mode-slot";
		slot.append(card);
		slot.insertAdjacentHTML("beforeend", deleteButton(m));
		$(".mode-delete", slot).onclick = () => deleteMode(m.id, false);
		grid.append(slot);
	}
	if (!grid.childElementCount) {
		grid.innerHTML = modes.length
			? `<div class="empty"><p class="sub">${tx("没有匹配的玩法")}</p><button class="btn small link">${tx("清空搜索")}</button></div>`
			: `<div class="empty">${icon("layers")}<h3 class="title">${tx("还没有玩法")}</h3><button class="btn small link">${tx("创建第一个玩法")}</button></div>`;
		$("button", grid).onclick = () => {
			if (!modes.length) return showPage("modes");
			homeSearch.value = "";
			renderModeGrid();
			(homeSearch.parentElement.hidden ? $("#createMode") : homeSearch).focus();
		};
	}
}
// The 开局 panel's own copy of the selected mode: its settings (all but the event pool's weights)
// are edited here and saved to the mode, a moment after the last change.
let sideMode = null, sideBuiltFor = null, sideSaveTimer = null;
// Match core/src/modes.rs::pack_options, including disabled seasonal weights.
function packOptions(m) {
	const opts = isBrawl(m) ? m.brawl : m?.match;
	if (!isBrawl(m)) return Brawl.christmas(opts) && Object.keys(opts.BrokerWeights || {}).length
		? { Standard: true, BrokerWeights: opts.BrokerWeights } : null;
	const pack = { ...opts };
	delete pack.Standard;
	delete pack.ChristmasMode;
	if (!Brawl.christmas(opts)) delete pack.BrokerWeights;
	return pack;
}
function needsBrawlRestart(m) {
	const key = data => JSON.stringify(data, (_, value) => value && typeof value === "object" && !Array.isArray(value)
		? Object.fromEntries(Object.keys(value).sort().map(k => [k, value[k]])) : value);
	return key(packOptions(m)) !== key(currentPack);
}
function renderSide() {
	const base = modeById(selectedId);
	renderRoomBots(base);
	$("#toModes").hidden = $("#sideTabs").hidden = !base;
	$("#roomHint").hidden = !serverUp && serverState !== "loading";
	if (!base) {
		sideBuiltFor = sideMode = null;
		showSidePanel("sideRoom");
		$("#sideSettingsBody").replaceChildren();
		$("#sideTitle").textContent = tx("房间设置");
		$("#launch").disabled = true;
		$("#launch").innerHTML = `${icon("play")}<span>${tx("开服")}</span>`;
		$("#launchHint").hidden = false;
		$("#launchHint").textContent = tx("先新建并保存一个玩法");
		return;
	}
	if (sideBuiltFor !== selectedId) buildSideSettings(base);
	const m = sideMode;
	$("#sideTitle").textContent = m.title;
	const b = $("#launch"), hint = $("#launchHint");
	const busy = ["preparing", "loading", "stopping"].includes(serverState);
	b.disabled = busy;
	const active = serverUp && m.id === currentId;
	const [art, text] = !serverUp ? ["play", serverState === "failed" ? tx("重新开服") : tx("开服")]
		: active ? ["activity", tx("查看对局")] : ["swap", tx("切换玩法")];
	b.innerHTML = `${icon(art)}<span>${text}</span>`;
	hint.textContent = active && !$("#sideSettingsBody").hidden ? tx("玩法改动将在下次使用时生效")
		: serverUp && !active && needsBrawlRestart(m) ? tx("更改乱斗或圣诞商店设置需要重新开服")
		: serverUp && !active ? tx("切换将重新开局，玩家留在房间内") : "";
	hint.hidden = !hint.textContent;
}
function showSidePanel(id) {
	if (id !== "sideRoom") revealPassword(false);
	for (const btn of $$("#sideTabs button")) {
		const panel = btn.getAttribute("aria-controls");
		btn.setAttribute("aria-pressed", panel === id);
		$("#" + panel).hidden = panel !== id;
	}
	$(".side-scroll").scrollTop = 0;
}
for (const btn of $$("#sideTabs button")) btn.onclick = () => {
	if (btn.getAttribute("aria-pressed") === "true") return;
	showSidePanel(btn.getAttribute("aria-controls"));
	renderSide();
};
function buildSideSettings(base) {
	if (sideMode?.id !== base.id) showSidePanel("sideRoom");
	sideMode = structuredClone(base);
	sideBuiltFor = base.id;
	const m = sideMode, body = $("#sideSettingsBody");
	const changed = () => { renderSide(); queueSideSave(); };
	const street = isBrawl(m), seasonal = street ? m.brawl : m.match;
	body.replaceChildren(street ? draftSettings(m.brawl, changed) : standardSettings(m.match, changed));
	const autosave = document.createElement("small");
	autosave.className = "hint";
	autosave.id = "sideSaveStatus";
	autosave.textContent = tx("自动保存");
	$(".settings-heading", body).append(autosave);

	const foldFor = (id, whole) => {
		const title = whole ? Rules.group(id)?.title || EVENTS[id].title : EVENTS[id].title;
		const params = document.createElement("div");
		params.className = "params";
		const fold = expandableRow({ title, name: "home-params" }, [params]);
		fold.ontoggle = () => {
			if (!fold.open || params.hasChildNodes()) return;
			if (whole && id === "plants_zombies" && m.params[id].teams) {
				params.textContent = ruleSummary(m, Rules.group(id));
				params.classList.add("sub");
			} else renderParams(params, id, m, changed, whole);
		};
		return fold;
	};
	const rules = m.rules.filter(id => window.ChaosRuleParams[id]).map(id => foldFor(id, true));
	if (rules.length) body.append(settingsGroup(tx("整局规则"), rules));

	const events = availableEvents(m).filter(e => EventPool.fields(e.id).length).map(e => foldFor(e.id, false));
	const triggers = eventTriggers(m, () => { syncEvents(); changed(); });
	const eventGroup = settingsGroup(tx("随机事件"), [...triggers, ...events]);
	function syncEvents() {
		for (const fold of events) fold.hidden = !m.random.on && !m.bonus.on;
	}
	syncEvents();
	body.append(eventGroup, settingsGroup(tx("活动玩法"), [
		matchSwitch(tx("圣诞模式"), Brawl.christmas(seasonal), on => { seasonal.ChristmasMode = on; changed(); })
	]), commonSettings(m.match, changed));
}
let sideDirty = false, sidePending = null;
function sideStatus(text) {
	const hint = $("#sideSaveStatus");
	if (!hint) return;
	hint.textContent = text;
	if (text === tx("未保存")) {
		const retry = document.createElement("button");
		retry.className = "btn xs ghost";
		retry.textContent = tx("重试");
		retry.onclick = saveSide;
		const discard = document.createElement("button");
		discard.className = "btn xs ghost";
		discard.textContent = tx("放弃");
		discard.onclick = async () => {
			const current = sideMode;
			if (!await confirmBox(tx("放弃快速调整？"), tx("恢复到上次保存的设置。"), tx("放弃"), true)) return;
			if (sidePending || current !== sideMode) return;
			clearTimeout(sideSaveTimer);
			sideSaveTimer = null;
			sideDirty = false;
			sideBuiltFor = null;
			updateCloseWarning();
			renderSide();
		};
		hint.append(retry, discard);
	}
}
function queueSideSave() {
	sideDirty = true;
	updateCloseWarning();
	sideStatus(tx("保存中…"));
	clearTimeout(sideSaveTimer);
	sideSaveTimer = setTimeout(saveSide, 600);
}
function finishSide(error) {
	const sent = sidePending;
	if (!sent) return;
	clearTimeout(sent.timer);
	sidePending = null;
	if (error) {
		sideStatus(tx("未保存"));
		showBanner(error, "danger", 8);
	} else if (JSON.stringify(sideMode) === sent.value) {
		sideDirty = false;
		sideStatus(tx("已保存"));
	}
	updateCloseWarning();
	sent.resolve(!error);
}
async function saveSide() {
	clearTimeout(sideSaveTimer);
	sideSaveTimer = null;
	if (!sideDirty) return true;
	if (!sidePending) {
		const request = requestId();
		let resolve;
		const done = new Promise(r => { resolve = r; });
		sidePending = { request, value: JSON.stringify(sideMode), resolve, done,
			timer: setTimeout(() => finishSide(tx("未收到保存确认，请检查连接后重试。")), 12000) };
		sideStatus(tx("保存中…"));
		host.send({ type: "saveMode", mode: structuredClone(sideMode), quiet: true, request });
		if (!await done) return false;
	} else if (!await sidePending.done) return false;
	return !sideDirty || saveSide();
}

const emptyBots = () => ({ amber: 0, sapphire: 0, difficulty: "medium" });
const room = { map: "dl_midtown", maxPlayers: 12, password: "", sdr: true, bots: emptyBots(), brawlBots: emptyBots() };
const roomPlayers = stepper($("#roomPlayers").parentElement, v => {
	if (room.maxPlayers === v) return;
	room.maxPlayers = v;
	refreshBotSummary();
	saveRoom();
});
let shownBots, refreshBotSummary = () => {};
function renderRoomBots(mode) {
	const panel = $("#roomBots");
	panel.hidden = !mode;
	if (!mode) return;
	const street = isBrawl(mode), bots = street ? room.brawlBots : room.bots;
	if (shownBots === bots) return;
	shownBots = bots;
	const levels = [["easy", tx("简单")], ["medium", tx("中等")], ["hard", tx("困难")]];
	const labels = new Map(levels);
	const change = (key, value) => {
		if (bots[key] === value) return;
		bots[key] = value;
		refreshBotSummary();
		saveRoom();
	};
	const rows = ["amber", "sapphire"].map(team => {
		const title = TEAM_NAME[team];
		const count = numberControl({ title, min: 0, max: street ? 4 : 6, value: bots[team] }, n => change(team, n));
		const row = settingRow({ title }, count.control);
		row.classList.add(team);
		$(".setting-title", row).insertAdjacentHTML("afterbegin", gameImg("patron_" + team));
		return row;
	});
	const difficulty = choices(levels, bots.difficulty, v => change("difficulty", v));
	const hint = document.createElement("p");
	hint.className = "hint";
	const fold = expandableRow({ title: tx("机器人"), icon: matchIcon("bot") },
		[...rows, settingRow({ title: tx("难度") }, difficulty), hint]);
	fold.open = !!$("details[open]", panel);
	refreshBotSummary = () => {
		const total = bots.amber + bots.sapphire;
		setSummary(fold, total ? `${bots.amber} ∶ ${bots.sapphire} · ${labels.get(bots.difficulty)}` : tx("不添加"));
		hint.textContent = total >= room.maxPlayers ? tx`真人优先，最多添加 ${room.maxPlayers - 1} 个机器人` : tx("进入中城后补位，真人优先");
	};
	refreshBotSummary();
	panel.replaceChildren(fold);
}
function revealPassword(on) {
	$("#roomPassword").type = on ? "text" : "password";
	$("#showPassword").setAttribute("aria-pressed", on);
	$("#showPassword").textContent = on ? tx("隐藏") : tx("显示");
}
$("#showPassword").addEventListener("click", () => revealPassword($("#roomPassword").type === "password"));
$("#roomPassword").addEventListener("change", e => {
	room.password = e.target.value;
	if (!room.password) revealPassword(false);
	saveRoom();
});
const saveRoom = () => host.send({ type: "saveRoom", room });
function fillRoom(r) {
	Object.assign(room, r);
	room.map = "dl_midtown"; // The saved destination is always the match map, even for older rooms.
	roomPlayers.set(room.maxPlayers);
	renderRoomBots(modeById(selectedId));
	$("#roomPassword").value = room.password;
	setSdr(room.sdr !== false, false);
}
let directPort = 27015;
function setSdr(on, save = true) {
	room.sdr = on;
	$$("#sdrSeg button").forEach(b => {
		const selected = (b.dataset.sdr === "1") === on;
		b.setAttribute("aria-pressed", selected);
	});
	$("#sdrHint").textContent = on ? "" : tx`跨网络直连需确保 UDP ${directPort} 可达`;
	if (save) { saveRoom(); network.updateOptions(); }
}
$$("#sdrSeg button").forEach(b => b.addEventListener("click", () => setSdr(b.dataset.sdr === "1")));
$("#launch").addEventListener("click", async () => {
	if (sideDirty && !await saveSide()) return;
	const m = sideMode;
	if (!m || $("#launch").disabled) return;
	if (!serverUp) {
		// Autofill and paste can set the visible value before a change event arrives.
		room.password = $("#roomPassword").value;
		revealPassword(false);
		return host.send({ type: "start", mode: m, room });
	}
	if (m.id === currentId) return showPage("live");
	if (needsBrawlRestart(m)) {
		showBanner(tx("更改乱斗或圣诞商店设置需要重新开服。"), "warning", 6);
		return;
	}
	if (await confirmBox(tx`切换到「${m.title}」？`, tx("当前对局将结束，所有人回到藏身处重新准备。"), tx("切换并重开")) && serverUp)
		host.send({ type: "switchMode", mode: m });
});

// The setup checklist: shown while anything isn't ready; once everything is, the last tick stays
// a moment and the card folds away. Already ready when the window opens: never shown.
let readinessShown = false, readinessFold;
function renderReadiness(items) {
	const card = $("#readiness");
	$("#checks").innerHTML = items.map(i => `<li class="${i.state}"><i>${i.state === "ok" ? icon("check") : ""}</i><b>${esc(tx(i.label))}</b><span>${esc(hostStatus(i.detail || ""))}</span></li>`).join("");
	clearTimeout(readinessFold);
	if (items.some(i => i.state !== "ok")) {
		card.classList.remove("folding");
		card.hidden = false;
		readinessShown = true;
		return;
	}
	if (!readinessShown) { card.hidden = true; return; }
	readinessFold = setTimeout(() => {
		card.style.maxHeight = card.offsetHeight + "px";
		card.classList.add("folding");
		readinessFold = setTimeout(() => { card.hidden = true; card.classList.remove("folding"); card.style.maxHeight = ""; readinessShown = false; }, 450);
	}, 1500);
}

// 玩法. Only explicit saves go to the host. The library and the preview
// share the same draft, never the mode currently selected for launch.
let eventView = {};
let draft = null, editSel = "", ruleCat = "", ruleScroll = 0;
let savedDraft = "", lastDraft = "", pendingSave = null;
const undoSteps = [];
// Library actions target the saved mode by ID, independent of the open editor.
let pendingDelete = null;
function deleteButton(m) {
	const locked = m.id === currentId;
	const label = locked ? tx("对局进行中，不能删除") : tx`删除「${m.title}」`;
	return `<button type="button" class="btn small icon ghost mode-delete" data-delete="${esc(m.id)}"
		title="${esc(label)}" aria-label="${esc(label)}" ${locked || pendingDelete ? "disabled" : ""}>${icon(locked ? "lock" : "trash")}</button>`;
}
function libraryInfo(m) {
	const street = isBrawl(m);
	const parts = modeParts(m).filter(t => t !== tx("街头乱斗") && !m.title.includes(t));
	const detail = m.desc || [street && tx`每回合 ${m.brawl.Hands} 轮`, ...parts].filter(Boolean).join(" · ");
	return [street ? tx("街头乱斗") : tx("标准模式"), detail].filter(Boolean).join(" · ");
}
function renderModeList() {
	const list = $("#modeList");
	if (!list) return;
	const search = $("#modeSearch");
	search.parentElement.hidden = modes.length < 8 && !search.value;
	const query = search.value.trim().toLowerCase();
	const rows = modes.map(m => {
		const editing = m.id === editId, active = m.id === currentId;
		const info = libraryInfo(m);
		if (query && !(m.title + " " + info).toLowerCase().includes(query)) return "";
		const label = active ? tx("进行中") : m.id === selectedId ? tx("开局已选") : "";
		const copy = editing && lastDraft !== savedDraft ? tx("复制当前修改为草稿") : tx("复制「") + m.title + tx("」为草稿");
		return `<div class="library-row">
			<button type="button" class="entry mitem" data-id="${esc(m.id)}" aria-current="${editing}" title="${esc(m.title + "\n" + info)}">
				${icon(isBrawl(m) ? "layers" : "flag")}
				<span class="library-info">
					<span><b>${esc(m.title)}</b>${editing ? `<small>${tx("编辑中")}</small>` : ""}</span>
					<small>${esc(info)}</small>
				</span>
				${label ? `<span class="library-status${active ? " running" : ""}">${icon(active ? "activity" : "check")}${label}</span>` : ""}
			</button>
			<button type="button" class="btn small icon ghost" data-copy="${esc(m.id)}" aria-label="${esc(copy)}" title="${esc(copy)}">${icon("copy")}</button>
			${deleteButton(m)}
		</div>`;
	}).join("");
	list.innerHTML = rows || `<div class="library-empty">${modes.length ? tx("没有匹配的玩法") : tx("还没有保存的玩法")}</div>`;
}
function bindLibrary() {
	const menu = $(".library"), search = $("#modeSearch"), list = $("#modeList");
	menu.ontoggle = () => {
		if (!menu.open) return;
		search.value = "";
		renderModeList();
		list.scrollTop = 0;
		$('.mitem[aria-current="true"]', list)?.scrollIntoView({ block: "nearest" });
	};
	search.oninput = () => { renderModeList(); list.scrollTop = 0; };
	list.onclick = async e => {
		const b = e.target.closest("button");
		if (!b || pendingSave || pendingDelete) return;
		if (b.dataset.delete) return deleteMode(b.dataset.delete, true);
		const id = b.dataset.id || b.dataset.copy;
		if (id !== editId && !await leaveDraft()) return;
		const source = modeById(id);
		if (!source) return;
		menu.open = false;
		if (b.dataset.copy) newMode(id === editId ? draft : source);
		else if (id !== editId) editMode(source);
		$("#mTitle").focus();
		$("#mTitle").select();
	};
}
async function deleteMode(id, fromLibrary) {
	if (sideDirty && !await saveSide()) return;
	const m = modeById(id);
	if (!m || id === currentId || pendingDelete || pendingSave) return;
	const editing = fromLibrary && id === editId;
	const warning = editing && lastDraft !== savedDraft ? tx("未保存的修改也会一起删除。") : "";
	if (!await confirmBox(tx`删除「${m.title}」？`, warning + tx("删除后无法恢复。"), tx("删除"), true)) return;
	if (!modeById(id) || pendingDelete || pendingSave) return;
	if (currentId === id) return showBanner(tx("对局进行中，不能删除"), "danger", 4);
	const request = requestId();
	pendingDelete = { request, id, fromLibrary, editing, value: lastDraft,
		timer: setTimeout(() => finishDelete(tx("未收到删除确认，请检查连接并核对玩法库。")), 12000) };
	if (editing) $("#modeEdit").inert = true;
	$$(".mode-delete").forEach(button => button.disabled = true);
	host.send({ type: "deleteMode", id, request });
}
function finishDelete(error) {
	const sent = pendingDelete;
	clearTimeout(sent.timer);
	pendingDelete = null;
	$("#modeEdit").inert = false;
	if (error) showBanner(error, "danger", 6);
	else if (sent.editing && sent.id === editId && sent.value === lastDraft) newMode();
	$$(".mode-delete").forEach(button => button.disabled = button.dataset.delete === currentId);
	if (sent.fromLibrary && !$("#page-modes").classList.contains("active")) return;
	if (sent.fromLibrary && $(".library")?.open) {
		($("#modeList .mitem") || $(".library summary")).focus({ preventScroll: true });
	} else if (sent.editing) $(".library summary").focus({ preventScroll: true });
	else if (!sent.fromLibrary) ($('#modeGrid .mode[aria-pressed="true"]') || $("#modeGrid .empty button") || $("#createMode")).focus({ preventScroll: true });
}
function uniqueName(name) {
	const names = new Set(modes.filter(m => m.id !== editId).map(m => m.title));
	let title = name.slice(0, 20);
	for (let n = 2; names.has(title); n++) {
		const suffix = " " + n;
		title = name.slice(0, 20 - suffix.length) + suffix;
	}
	return title;
}
function newMode(source) {
	const id = "custom-" + requestId();
	const mode = source ? structuredClone(source) : window.ChaosNewMode(id, "");
	if (source) {
		mode.id = id;
		mode.title = uniqueName(source.title.slice(0, 16) + tx("（副本）"));
	}
	mode.items ||= [];
	Rules.upgrade(mode);
	editMode(mode, !!source);
}
async function leaveDraft() {
	if (pendingSave || pendingDelete?.editing) return false;
	if (!draft || lastDraft === savedDraft) return true;
	return confirmBox(tx("放弃未保存的修改？"), tx("放弃后将丢失这次编辑的内容。"), tx("放弃修改"), true);
}
function editMode(source, copy = false) {
	brawlRound = -1;
	standardWarmup = isBrawl(source) ? 25 : source.match.warmup;
	draft = structuredClone(source);
	editId = draft.id;
	ruleCat = "";
	ruleScroll = 0;
	eventView = {};
	recipeView = {};
	itemQuery = itemFocus = "";
	itemPickCat = "all";
	itemScroll = 0;
	editSel = "add-rule";
	undoSteps.length = 0;
	lastDraft = JSON.stringify(draft);
	savedDraft = copy ? "" : lastDraft;
	renderEditor();
}
// The desktop window can close even when no server is running. Only report
// transitions, never send the contents of a local draft.
let warnOnClose = false, editorDirty = false;
function setDraftWarning(on) {
	editorDirty = on;
	updateCloseWarning();
}
function updateCloseWarning() {
	const on = editorDirty || sideDirty;
	if (warnOnClose === on) return;
	warnOnClose = on;
	if (window.ChaosDesktop) host.send({ type: "draftChanged", dirty: on });
}
if (!window.ChaosDesktop) window.addEventListener("beforeunload", e => {
	if (warnOnClose) { e.preventDefault(); e.returnValue = true; }
});
function trackDraft(field = "") {
	const next = JSON.stringify(draft);
	if (lastDraft !== next) {
		// Treat a whole run of typing in a single field as one step.
		if (!field || undoSteps.at(-1)?.field !== field) undoSteps.push({ value: lastDraft, field });
		if (undoSteps.length > 40) undoSteps.shift();
		lastDraft = next;
	}
	const dirty = lastDraft !== savedDraft, fresh = !modeById(editId);
	setDraftWarning(dirty || !!pendingSave);
	$("#mTitle").placeholder = modeParts(draft).length ? defaultTitle() : tx("给玩法起个名字");
	$("#mUndo").disabled = !undoSteps.length || !!pendingSave;
	const status = $("#mStatus"), save = $("#mSave");
	const saved = !fresh && !dirty && !pendingSave;
	status.textContent = pendingSave || saved ? "" : dirty ? tx("未保存") : tx("草稿");
	status.classList.toggle("dirty", dirty && !pendingSave);
	const label = pendingSave ? tx("保存中…") : saved ? tx("已保存") : tx("保存");
	if (save.textContent !== label) save.innerHTML = (saved ? icon("check") : "") + label;
	save.disabled = !!pendingSave || saved;
	$("#mUse").disabled = !!pendingSave;
	$("#mUse").textContent = dirty || fresh ? tx("保存并选用") : editId === selectedId ? tx("返回开局") : tx("用于开局");
	$("#newMode").disabled = !!pendingSave;
}
function undoDraft() {
	if (!undoSteps.length || pendingSave) return;
	const rulesTop = editSel === "random" || editSel === "add-rule" || editSel.startsWith("rule:") ? $("#detail").scrollTop : null;
	const open = $(".match-options .setting-fold[open]");
	const scroll = open && $("#detail").scrollTop;
	const previewScroll = $("#recipe").scrollTop;
	lastDraft = undoSteps.pop().value;
	draft = JSON.parse(lastDraft);
	renderEditor();
	$("#recipe").scrollTop = previewScroll;
	if (rulesTop != null) $("#detail").scrollTop = rulesTop;
	const fold = open && $(`.match-options .setting-fold[data-pool="${open.dataset.pool}"]`);
	if (fold && !fold.hidden) {
		fold.open = true;
		if (fold.dataset.pool === "wheel") { $("#detail").scrollTop = scroll; return; }
		$(".search input", fold).value = $(".search input", open).value;
		const filter = $("[data-filter][aria-pressed=true]", open).dataset.filter;
		$("[data-filter=" + filter + "]", fold).click();
		$("#detail").scrollTop = scroll;
	}
}
const defaultTitle = () => uniqueName(modeParts(draft).slice(0, 2).join(" + ") || tx("我的玩法"));
const requestId = () => crypto.getRandomValues(new Uint32Array(3)).join("-");
function saveFailed(text) {
	clearTimeout(pendingSave.timer);
	pendingSave = null;
	trackDraft();
	showBanner(text, "danger", 8);
}
function persistDraft(message, use = false) {
	// WebSocket replies may arrive out of order, or not at all on reconnect.
	const request = requestId();
	pendingSave = { request, id: editId, use, value: JSON.stringify(draft),
		timer: setTimeout(() => saveFailed(tx("还没收到保存确认。草稿已保留，请检查连接后重试。")), 12000) };
	trackDraft();
	if (undoSteps.length) undoSteps.at(-1).field = "";
	host.send({ ...message, request });
}
function saveDraft(use) {
	if (pendingSave || pendingDelete?.editing) return;
	if (Rules.emptyTeams(draft)) {
		selectPart("rule:skills");
		showBanner(tx("请至少替换一个技能或设置一项冷却上限"), "danger", 5);
		return;
	}
	if (modeById(editId) && lastDraft === savedDraft) return use && useMode(editId);
	draft.title = draft.title.trim() || defaultTitle();
	$("#mTitle").value = draft.title;
	persistDraft({ type: "saveMode", mode: draft }, use);
}
function renderEditor() {
	const m = draft, box = $("#modeEdit");
	const title = `<input class="title-input" id="mTitle" aria-label="${tx("玩法名称")}" value="${esc(m.title)}" maxlength="20" placeholder="${tx("给玩法起个名字")}"><input id="mDesc" class="desc-input" aria-label="${tx("玩法简介")}" value="${esc(m.desc || "")}" placeholder="${tx("简介选填，留空自动概括")}" maxlength="60">`;
	box.innerHTML = `
		<div class="card edit-head">
			<details class="menu library">
				<summary class="btn">${tx`${icon("folder")}玩法库 ▾`}</summary>
				<div class="menu-list">
					<label class="search" hidden>${icon("search")}<input type="search" id="modeSearch" placeholder="${tx("搜索玩法")}" aria-label="${tx("搜索玩法")}"></label>
					<div id="modeList"></div>
				</div>
			</details>
			<button class="btn ghost" id="newMode">${tx`${icon("plus")}新建`}</button>
			<div class="eh-name">${title}</div>
			<span id="mStatus" role="status"></span>
			<button class="btn" id="mSave" aria-live="polite" title="${tx("保存并继续编辑 (Ctrl+S)")}">${tx("保存")}</button>
			<button class="btn primary" id="mUse" title="${tx("回到开局页选中这个玩法，不会自动开服")}"></button>
		</div>
		<div class="recipe-cols">
			<div class="card workspace">
				<div class="base-mode"><b>${tx("基础模式")}</b><div class="segmented small" role="group" aria-label="${tx("基础模式")}">
					<button data-base="standard" aria-pressed="${!isBrawl(m)}">${tx("标准模式")}</button>
					<button data-base="streetBrawl" aria-pressed="${isBrawl(m)}">${tx("街头乱斗")}</button>
				</div></div>
				<div class="tabs big" id="workTabs"></div>
				<div class="detail" id="detail"></div>
			</div>
			<div class="card recipe">
				<div class="recipe-head"><h2 class="title">${tx("本局预览")}</h2>
					<button class="btn small icon ghost" id="mShare" title="${tx("复制玩法介绍")}" aria-label="${tx("复制玩法介绍")}">${icon("copy")}</button>
					<button class="btn small ghost" id="mUndo" title="${tx("撤销上一步 (Ctrl+Z)")}">${tx("↶ 撤销")}</button></div>
				<div id="recipe"></div>
			</div>
		</div>`;
	bindLibrary();
	$("#mShare").onclick = async () => {
		try {
			const text = previewText(m);
			if (host === window.MockHost) await navigator.clipboard.writeText(text);
			else await host.send({ type: "copy", text });
			showBanner(tx("已复制玩法介绍"), "", 2);
		} catch { showBanner(tx("无法复制，请检查剪贴板权限"), "danger", 4); }
	};
	$("#recipe").onclick = e => {
		const change = e.target.closest("[data-size-edit]");
		if (change) {
			selectPart("rule:size");
			const target = $("[data-size-field='" + change.dataset.sizeEdit + "']", $("#detail"));
			if (target.closest("details")) target.closest("details").open = true;
			target.scrollIntoView({ block: "nearest" });
			$(".stepper input", target).focus({ preventScroll: true });
			return;
		}
		const expand = e.target.closest("[data-expand]");
		if (expand) {
			const key = expand.dataset.expand;
			recipeView[key] = !recipeView[key];
			renderRecipe();
			const trigger = $('[data-expand="' + key + '"]', $("#recipe"));
			trigger.focus({ preventScroll: true });
			if (recipeView[key] && $("#recipe").scrollHeight > $("#recipe").clientHeight) {
				const top = trigger.getBoundingClientRect().top - $("#recipe").getBoundingClientRect().top;
				$("#recipe").scrollTop += top - 12;
			}
			return;
		}
		const remove = e.target.closest("[data-remove]");
		if (remove) {
			const key = remove.dataset.remove;
			if (key === "random") {
				m.random.on = m.bonus.on = false;
			} else if (key.startsWith("item:")) {
				m.items = m.items.filter(x => x.item !== key.slice(5));
			} else {
				Rules.remove(m, Rules.groups.find(g => g.key === key.slice(5)));
			}
			// Keep an unrelated editor in place, especially an open wheel or event table.
			const item = key.startsWith("item:");
			const refreshRules = key.startsWith("rule:") &&
				(editSel.startsWith("rule:") || editSel === "add-rule" || editSel === "random");
			if (key === editSel || (item && editSel === "add-item") || refreshRules) {
				const top = $("#detail").scrollTop;
				const prev = editSel;
				renderDetail();
				if (prev === editSel) $("#detail").scrollTop = top;
				else if (editSel === "add-rule") $("#detail").scrollTop = ruleScroll;
			}
			renderRecipe();
			$("#mUndo").focus({ preventScroll: true });
			return;
		}
		const b = e.target.closest("[data-sel]");
		if (b) {
			selectPart(b.dataset.sel);
			if (editSel === b.dataset.sel && !e.detail) {
				const target = $("#detail .back") || $("#detail button:not(:disabled), #detail input:not(:disabled)");
				target?.focus({ preventScroll: true });
			}
		}
	};
	$$("[data-base]", box).forEach(button => button.onclick = () => {
		if (button.getAttribute("aria-pressed") === "true") return;
		if (!isBrawl(m)) standardWarmup = m.match.warmup;
		m.base = button.dataset.base;
		if (isBrawl(m)) m.brawl ||= Brawl.create();
		m.match.warmup = isBrawl(m) ? 0 : standardWarmup;
		$$("[data-base]", box).forEach(c => c.setAttribute("aria-pressed", c === button));
		selectPart("match");
	});
	$("#workTabs").onclick = e => {
		const b = e.target.closest("[data-sel]");
		if (b) selectPart(b.dataset.sel);
	};
	$("#newMode").onclick = async () => { if (await leaveDraft()) newMode(); };
	$("#mUndo").onclick = undoDraft;
	$("#mUse").onclick = () => saveDraft(true);
	$("#mSave").onclick = () => saveDraft(false);
	$("#mTitle").oninput = e => { m.title = e.target.value; trackDraft("title"); };
	$("#mDesc").oninput = e => { m.desc = e.target.value; trackDraft("desc"); };
	renderDetail();
	renderRecipe();
}
document.addEventListener("click", e => {
	for (const menu of $$("#modeEdit .menu[open], .live-actions .menu[open]")) {
		if (!menu.contains(e.target) && !$("#modal").contains(e.target)) menu.open = false;
	}
});
document.addEventListener("keydown", e => {
	if (!$("#modal").hidden) return;
	if (e.key === "Escape") $$(".page.active .menu[open]").forEach(el => {
		el.open = false;
		$("summary", el).focus();
	});
	if (!$("#page-modes").classList.contains("active")) return;
	if (e.ctrlKey && e.key.toLowerCase() === "s") {
		e.preventDefault();
		if (!e.repeat && !$("#mSave").disabled) $("#mSave").click();
	}
	if (e.ctrlKey && e.key === "z" && !e.target.closest("input,textarea")) { e.preventDefault(); undoDraft(); }
});
async function useMode(id) {
	homeSearch.value = "";
	showSidePanel("sideRoom");
	selectedId = id;
	renderModeGrid();
	renderSide();
	await showPage("home");
	$('#modeGrid .mode[aria-pressed="true"]')?.scrollIntoView({ block: "nearest" });
}
function statText(value, unit) {
	if (unit === "×") return "×" + value;
	if (unit === "m" || unit === "米/秒") return value + tx(" 米/秒");
	return value + tx(unit);
}
function sideStats(p, { key, item }) {
	const fx = window.ChaosEffectItems[item];
	return [...fx.values, ...(fx.extras || [])].flatMap(([stat, label, unit]) => {
		const value = p[key][stat];
		if (!value || stat === "ModelScaleGrowth") return [];
		const title = stat === "BonusMoveSpeed" ? tx("移速") : stat === "BonusMeleeDamagePercent" ? tx("近战") : label;
		return [title + " " + (stat === "BonusMoveSpeed" ? "+" : "") + statText(value, unit)];
	});
}
function itemChanges(e) {
	const it = window.ChaosItems[e.item], fx = window.ChaosItemEffects[e.item], lines = [];
	if (e.give) for (const s of it.stats) {
		const [key, label, unit] = s;
		if (e.statsOff?.includes(key)) lines.push(label + tx(" 已关闭"));
		else if (e.stats?.[key] != null && e.stats[key] !== statOf(s, e.version))
			lines.push(label + " " + statText(e.stats[key], unit));
	}
	if (e.active && fx) for (const [key, label, unit, base] of fx.values) {
		if (e.off?.includes(key)) lines.push(label + tx(" 已关闭"));
		else if (e.values[key] !== base) lines.push(label + " " + statText(e.values[key], unit));
	}
	return lines;
}
function itemSummary(e) {
	const team = ITEM_TEAMS.find(t => t[0] === e.team)?.[1] || tx("两队"), fx = window.ChaosItemEffects[e.item];
	const parts = [team];
	if (e.give) parts.push({ normal: tx("普通"), enhanced: tx("加强"), corrupted: tx("异化") }[e.version] || tx("普通"));
	if (e.active && fx) parts.push(fx.debuff ? tx("持续减益") : tx("持续生效"));
	if (!effectiveItem(e)) parts.push(tx("未启用"));
	return [parts.join(" · "), ...itemChanges(e)].join("\n");
}
function previewText(m) {
	const title = m.title.trim() || defaultTitle(), match = m.match;
	const lines = [`【${title}】`, m.desc, isBrawl(m) && (tx("街头乱斗 · ") + Brawl.summary(m.brawl)), [!isBrawl(m) && (match.warmup ? tx`热身 ${match.warmup} 秒` : tx("准备后跳过热身")),
		Brawl.christmas(isBrawl(m) ? m.brawl : match) && tx("圣诞模式"), isBrawl(m) && m.brawl.CorruptionMode && tx("物品异化"), match.lockHeroes ? tx("锁定英雄") : tx("可以换英雄"), match.duplicateHeroes && tx("允许重复英雄"), !match.intro && tx("跳过开场")].filter(Boolean).join(" · ")];
	for (const group of Rules.selected(m)) {
		lines.push(group.title + "　" + ruleSummary(m, group));
	}
	for (const e of m.items || []) if (effectiveItem(e) && window.ChaosItems[e.item])
		lines.push(window.ChaosItems[e.item].name + "　" + itemSummary(e));
	if (m.random.on || m.bonus.on) {
		const pool = availableEvents(m);
		if (pool.length) {
			if (m.random.on) lines.push(tx`开局 ${fmtTime(m.random.first)} 后首次触发，每 ${m.random.interval} 秒更换随机事件`);
			if (m.bonus.on) lines.push(tx`击败巨像或中路 Boss 追加事件，持续 ${m.bonus.duration} 秒`);
			lines.push(pool.length <= 5 ? pool.map(e => e.title).join(tx("、")) : tx`共 ${pool.length} 个候选事件`);
		} else lines.push(tx("没有可抽取的事件"));
	}
	return lines.filter(Boolean).join("\n");
}
function selectPart(key) {
	if (key === "random") eventView = {};
	if (editSel === "add-item") itemScroll = $("#detail").scrollTop;
	if (key.startsWith("item:")) itemFocus = key.slice(5);
	if (editSel === "add-rule" && key.startsWith("rule:")) ruleScroll = $("#detail").scrollTop;
	const group = key.startsWith("rule:") && Rules.groups.find(g => g.key === key.slice(5));
	if (group && ruleCat && group.cat !== ruleCat) {
		ruleCat = group.cat;
		ruleScroll = 0;
	}
	if (group && !window.ChaosRuleParams[Rules.active(draft, group)[0]]) return returnToRules(group.key);
	editSel = key;
	renderDetail();
	renderRecipe();
	if (matchMedia("(max-width: 920px)").matches) $("#workTabs").scrollIntoView({ block: "start" });
}
const Preview = window.ChaosPreview;
let recipeView = {};
function previewAction(key, label, name) {
	return `<button type="button" class="btn xs link" data-sel="${key}" aria-label="${label}${name}">${icon("plus")}${label}</button>`;
}
function previewHeading(name, count, actions) {
	return `<div class="rgroup"><span>${name}</span>${count ? `<small>${count}</small>` : ""}<div>${actions}</div></div>`;
}
function previewToggle(key, label, open) {
	return `<button type="button" class="btn xs link" data-expand="${key}" aria-expanded="${!!open}">${open ? tx("收起") : label}</button>`;
}
function previewRemove(key, label) {
	return `<button type="button" class="btn xs icon ghost remove-entry" data-remove="${esc(key)}" title="${esc(label)}" aria-label="${esc(label)}">${icon("x")}</button>`;
}
function previewRow(key, art, name, note, full, remove = "", warning = false) {
	return `<div class="preview-row"><button type="button" class="entry ritem${warning ? " warning" : ""}" data-sel="${esc(key)}" aria-current="${editSel === key}" title="${esc(full)}">
		${art}<span><b>${esc(name)}</b>${note ? `<small>${esc(note)}</small>` : ""}</span></button>${remove}</div>`;
}
function previewMatch(m) {
	const { title, setup, notes } = Preview.match(m);
	return `<button class="entry preview-match" type="button" data-sel="match" aria-current="${editSel === "match"}">
		<span>${icon("layers")}<b>${title}</b><i aria-hidden="true"></i></span>
		<small>${setup}</small>${notes.length ? `<small class="match-changes">${notes.join(" · ")}</small>` : ""}</button>`;
}
function previewRule(m, g) {
	const [id] = Rules.active(m, g), p = m.params[id];
	let name = ruleName(m, g), note = "", art = "", extra = "";
	if (id === "hero_copy") {
		const picks = p.slots.flatMap((hero, i) => hero ? [i] : []);
		const caps = m.rules.includes("no_cooldown") ? [] : p.cooldowns.filter(Boolean);
		if (picks.length === 1) {
			const slot = picks[0], ability = copySlot(p, slot);
			name = skillSlots[slot] + " · " + (abilityName(ability) || heroDisplay(p.slots[slot]));
			art = abilityImg(ability);
			if (p.hero) note = heroDisplay(p.hero) + (english ? " kit" : tx("技能组"));
		} else {
			if (p.hero) art = gameImg(p.hero, "kit-face");
			if (picks.length) {
				name = p.hero ? heroDisplay(p.hero) + (english ? " mix" : tx("混搭")) : tx("混搭技能组");
				note = tx`替换 ${picks.length} 个技能`;
				if (!art) art = abilityImg(copySlot(p, picks[0]));
			}
		}
		if (caps.length) {
			const seconds = picks.length === 1 && p.cooldowns[picks[0]];
			const cap = seconds ? tx`冷却上限 ${seconds} 秒` : capSummary(p, m);
			note = [note, caps.length === 1 ? cap : tx`${caps.length} 项冷却已改`].filter(Boolean).join(" · ");
		}
	} else if (id === "plants_zombies") {
		note = Rules.emptyTeams(m) ? tx("尚未分配技能") : (p.teams || []).map((t, i) => {
			const count = t.slots.filter(Boolean).length;
			const kit = count === 4 && t.slots.every(h => h === t.slots[0]) ? heroDisplay(t.slots[0]) : count ? tx`换 ${count} 个技能` : tx("原技能");
			return teamNames[i] + " " + kit + (capSummary(t, m) ? tx("（已调冷却）") : "");
		}).join("\n");
	} else if (id === "giants_tiny") {
		name = tx`巨人 ×${p.giant.ModelScaleGrowth} · 小人 ×${p.tiny.ModelScaleGrowth}`;
		const changes = window.ChaosSizeChanges(p);
		if (changes.length) {
			const open = recipeView.size;
			extra = `<div class="preview-size">${previewToggle("size", tx`查看 ${changes.length} 项改动`, open)}` + (open ? changes.map(c =>
				`<button class="entry changed-stat" data-size-edit="${c.key}-${c.stat}"><span>${c.name} · ${c.label}</span><b>${statText(c.before, c.unit)} → ${statText(c.value, c.unit)}</b></button>`).join("") : "") + "</div>";
		}
	} else if (id === "shrink") name += ` ×${p.scale}`;
	else if (id === "stealth") {
		name = tx`${p.reveal} 秒后重新隐身`;
		art = itemArt("upgrade_shadow_strike", "normal");
	} else if (id === "legendary_item") name = tx`随机${p.enhanced ? tx("加强") : ""}传说 ×${p.count}`;
	else if (id === "no_cooldown") name = EVENTS[id].title;
	else if (g.key === "shop") name = name.replaceAll("·", " · ");
	const picture = art ? `<span class="rule-art">${art}</span>` : `<i class="rdot cat-${g.cat}"></i>`;
	return previewRow("rule:" + g.key, picture, name, note, ruleSummary(m, g),
		previewRemove("rule:" + g.key, tx`移除${g.title}`), id === "plants_zombies" && Rules.emptyTeams(m)) + extra;
}
function previewPatron(team) {
	if (!Object.hasOwn(TEAM_NAME, team)) return "";
	return `<i class="side-mark ${team}" aria-hidden="true"><span>${TEAM_NAME[team][0]}</span>${gameImg("patron_" + team)}</i>`;
}
function previewEquipment(m) {
	const items = (m.items || []).filter(e => window.ChaosItems[e.item]);
	const many = items.length > 3, compact = many && !recipeView.items;
	const toggle = many ? previewToggle("items", tx("明细"), recipeView.items) : "";
	const active = items.filter(e => effectiveItem(e)).length;
	const count = active === items.length ? active : `${active} / ${items.length}`;
	const heading = previewHeading(tx("物品与效果"), count, toggle + previewAction("add-item", tx("添加"), tx("物品")));
	const selected = editSel.startsWith("item:") && editSel.slice(5);
	const visible = compact ? Preview.tiles(items, selected) : items;
	const body = visible.map(e => {
		const it = window.ChaosItems[e.item], key = "item:" + e.item;
		const live = effectiveItem(e), summary = itemSummary(e);
		const label = it.name + " · " + summary;
		const art = `<span class="art rart cat-${it.cat}"><span aria-hidden="true">${esc(it.name.slice(0, 2))}</span>${itemArt(e.item, e.give ? e.version : "normal")}</span>`;
		if (!compact) {
			const [status, ...changes] = summary.split("\n");
			const text = changes.length ? status + tx` · 已改 ${changes.length} 项` : status;
			return previewRow(key, art, it.name, text, label, previewRemove(key, tx`移除${it.name}`), !live);
		}
		const marker = !live ? "!" : e.active && e.modifier ? icon("infinity") : "";
		return `<button type="button" class="gear-tile${live ? "" : " inactive"}" data-sel="${esc(key)}" title="${esc(label)}" aria-label="${esc(label)}" aria-current="${editSel === key}">
			${art}${marker ? `<i class="effect-mark" aria-hidden="true">${marker}</i>` : ""}${previewPatron(e.team)}</button>`;
	}).join("");
	if (!compact) return heading + body;
	const more = items.length - visible.length;
	return heading + `<div class="gear-grid">${body}${more ? `<button type="button" class="gear-tile gear-more" data-expand="items" aria-label="${tx`查看全部 ${items.length} 件物品`}">+${more}</button>` : ""}</div>`;
}
function previewEvents(m) {
	const pool = Preview.random(m);
	if (!pool) return previewHeading(tx("随机事件"), 0, previewAction("random", tx("设置"), tx("随机事件")));
	const lines = [];
	if (m.random.on) lines.push(tx`${fmtTime(m.random.first)} 首次 · 每 ${m.random.interval} 秒更换`);
	if (m.bonus.on) lines.push(tx`击败巨像或中路 Boss 追加 ${m.bonus.duration} 秒`);
	const heading = previewHeading(tx("随机事件"), pool.count && pool.count + tx(" 个候选"), previewRemove("random", tx("关闭随机事件")));
	const title = pool.count ? lines.shift() : tx("没有可抽取的事件");
	if (pool.names.length) lines.push(pool.names.join(tx("、")));
	if (pool.weighted) lines.push(tx("已调整权重"));
	const details = [title, ...lines].join("\n");
	return heading + previewRow("random", icon("bolt"), title, lines.join("\n"), details, "", !pool.count);
}
function renderRecipe(field = "") {
	const m = draft;
	trackDraft(typeof field === "string" ? field : "");
	const groups = Rules.selected(m);
	const recipe = $("#recipe");
	const html = previewMatch(m)
		+ previewHeading(tx("整局规则"), groups.length, previewAction("add-rule", tx("添加"), tx("整局规则")))
		+ groups.map(g => previewRule(m, g)).join("")
		+ previewEquipment(m) + previewEvents(m);
	// A slider may fire on every pointer move. Keep loaded images and focused controls
	// while the visible summary stays the same.
	if (recipeView.node === recipe && recipeView.html === html) return;
	recipeView.node = recipe;
	recipeView.html = html;
	recipe.innerHTML = html;
}
function renderDetail() {
	const box = $("#detail");
	if (editSel.startsWith("rule:")) {
		const group = Rules.selected(draft).find(g => g.key === editSel.slice(5));
		if (!group || !window.ChaosRuleParams[Rules.active(draft, group)[0]]) editSel = "add-rule";
	}
	if (editSel.startsWith("item:") && !draft.items?.some(e => e.item === editSel.slice(5))) editSel = "add-item";
	const tab = editSel.startsWith("rule:") ? "add-rule" : editSel.startsWith("item:") ? "add-item" : editSel;
	const tabs = [["add-rule", tx("整局规则")], ["add-item", tx("物品与效果")], ["random", tx("随机事件")], ["match", isBrawl(draft) ? tx("乱斗设置") : tx("对局设置")]];
	$("#workTabs").innerHTML = tabs.map(([id, name]) => `<button data-sel="${id}" aria-pressed="${id === tab}">${name}</button>`).join("");
	box.onclick = null;
	box.scrollTop = 0;
	if (editSel.startsWith("rule:")) detailRule(box, editSel.slice(5));
	else if (editSel.startsWith("item:")) detailItem(box, editSel.slice(5));
	else if (editSel === "add-rule") detailAddRule(box);
	else if (editSel === "add-item") detailAddItem(box);
	else if (editSel === "random") detailRandom(box);
	else detailMatch(box);
	if (tab === "add-item" && tab !== editSel) {
		const back = document.createElement("button");
		back.className = "btn small ghost back";
		back.textContent = tx("‹ 返回物品列表");
		back.onclick = () => selectPart(tab);
		box.prepend(back);
	}
}
const dHead = (title, extra = "", sub = "") => `<div class="d-head"><div><h3>${title}</h3>${sub}</div>${extra}</div>`;
const removeBtn = `<button type="button" class="btn small ghost d-remove" title="${tx("从玩法里去掉")}">${tx`${icon("trash")}去掉`}</button>`;
// A mode choice replaces only the alternatives in this row. Switches are independent.
function ruleConflict(id) {
	return Rules.conflicts(draft, id).map(other => {
		const g = Rules.group(other);
		return g?.options?.[other] || g?.toggles?.[other] || g?.title || EVENTS[other]?.title;
	}).join(tx("、"));
}

function ruleNote(id) {
	const p = draft.params[id];
	switch (id) {
		case "hero_copy": {
			const count = p.slots.filter(Boolean).length, slot = p.slots.findIndex(Boolean);
			const replacement = count === 1 ? skillSlots[slot] + tx("换成") + abilityName(copySlot(p, slot)) : count && tx`替换 ${count} 个技能`;
			return [p.hero ? heroDisplay(p.hero) : !count && tx("随机英雄"), replacement, p.cooldowns.some(Boolean) && tx("已调冷却")].filter(Boolean).join(" · ");
		}
		case "plants_zombies":
			return Rules.emptyTeams(draft) ? tx("尚未分配技能") : p.teams.map((team, i) => {
				const name = teamNames[i];
				const count = team.slots.filter(Boolean).length;
				return name + (english ? " · " : "") + (count ? tx`替换 ${count} 个技能` : team.cooldowns.some(Boolean) ? tx("已调冷却") : tx("保留原技能"));
			}).join(" · ");
		case "legendary_item": return legendSummary(p);
		case "melee_fists": return p.items.length + tx(" 件装备 · 禁止买卖");
		case "stealth": return p.reveal + tx(" 秒后重新隐身");
		case "shrink": return tx("体型 ×") + p.scale;
		case "giants_tiny": return window.ChaosSizeSides.map(s => s.name + " ×" + p[s.key].ModelScaleGrowth).join(" · ");
	}
}

function ruleRows(g, detail = false) {
	const m = draft, rows = [];
	const id = Rules.active(m, g)[0];
	if (g.existingOnly && !id) return [];
	function refresh(key) {
		const box = $("#detail"), scroll = box.scrollTop;
		const stay = detail && window.ChaosRuleParams[Rules.active(m, g)[0]];
		if (detail && !stay) return returnToRules(g.key);
		if (stay) detailRule(box, g.key);
		else detailAddRule(box);
		renderRecipe();
		box.scrollTop = scroll;
		const row = $(`[data-control="${key}"]`, box);
		if (!row) return $(".rule-filter [aria-pressed=true]", box)?.focus({ preventScroll: true });
		$('input, [aria-pressed="true"]', row)?.focus({ preventScroll: true });
	}
	function addSwitch(key, title, hint) {
		const on = m.rules.includes(key), conflict = !on && ruleConflict(key);
		const control = switchControl(on, enabled => {
			if (enabled) Rules.choose(m, key);
			else m.rules = m.rules.filter(r => r !== key);
			refresh(key);
		});
		const row = settingRow({ title, hint: conflict ? tx`需先关闭「${conflict}」` : hint }, control);
		row.dataset.control = key;
		if (conflict) {
			$("input", control).disabled = true;
			row.classList.add("rule-blocked");
		}
		rows.push(row);
	}
	if (g.options) {
		const values = [["", tx("原版")], ...Object.entries(g.options)];
		if (g.key === "size") values.splice(2, 0, ["grow", tx("全员放大")]);
		const selected = m.rules.find(r => g.options[r]) || "";
		const value = selected === "shrink" && m.params.shrink.scale > 1 ? "grow" : selected;
		const control = choices(values, value, next => {
			Rules.chooseOption(m, g, next);
			refresh(g.key);
		});
		const warnings = [];
		$$("button", control).forEach((b, i) => {
			const [key, label] = values[i];
			const reason = key && ruleConflict(key === "grow" ? "shrink" : key);
			if (reason) {
				b.disabled = true;
				warnings.push(tx`${label}与「${reason}」冲突`);
			}
		});
		const row = settingRow({ title: g.key === "shop" ? tx("商店版本") : g.title, hint: warnings.join(tx("。")) }, control);
		row.dataset.control = g.key;
		row.classList.toggle("rule-blocked", !!warnings.length);
		rows.push(row);
		if (g.toggles) {
			for (const [key, label] of Object.entries(g.toggles))
				addSwitch(key, label, key === "duplicate_items" && m.rules.includes(key) ? tx("在商店右键已有商品再买一件") : "");
		}
	} else {
		const labels = { rapid_stamina: tx("快速恢复耐力"), rift_troopers: tx("小兵替换为裂隙兵") };
		addSwitch(g.key, labels[g.key] || g.title, g.key === "no_cooldown" ? tx("常规技能冷却上限 0.1 秒，部分效果持续生效") : "");
	}
	if (!detail && window.ChaosRuleParams[id]) {
		const branch = document.createElement("div");
		branch.className = "rule-branch";
		const note = ruleNote(id);
		const adjust = document.createElement("button");
		adjust.type = "button";
		adjust.dataset.adjust = g.key;
		adjust.className = "rule-adjust";
		adjust.innerHTML = `<span>${esc(note)}</span><b>${tx("调整")}</b>`;
		adjust.setAttribute("aria-label", tx`调整${g.title}` + tx("，") + note);
		adjust.onclick = () => selectPart("rule:" + g.key);
		branch.append(rows[0], adjust);
		rows[0] = branch;
	}
	return rows;
}

function returnToRules(key) {
	selectPart("add-rule");
	const box = $("#detail");
	box.scrollTop = ruleScroll;
	const shop = Rules.group("duplicate_items");
	const selected = key === shop.key && !draft.rules.some(id => shop.options[id]) ? Rules.active(draft, shop)[0] : key;
	const target = $(`[data-adjust="${key}"]`, box) || $(`[data-control="${selected}"] :is(input,[aria-pressed="true"])`, box);
	target?.focus({ preventScroll: true });
	target?.scrollIntoView({ block: "nearest" });
}

function legendaryRows(p, changed) {
	const title = tx("每人件数");
	const max = Object.values(window.ChaosItems).filter(it => it.tier === 5).length;
	const count = numberControl({ title, value: p.count, min: 1, max }, v => { p.count = v; changed(); });
	return [
		settingRow({ title, hint: tx("每人独立抽取") }, count.control),
		settingRow({ title: tx("物品版本") }, choices([["normal", tx("普通")], ["enhanced", tx("加强")]],
			p.enhanced ? "enhanced" : "normal", v => { p.enhanced = v === "enhanced"; changed(); }))
	];
}
function detailRule(box, key) {
	const g = Rules.groups.find(g => g.key === key);
	const id = Rules.active(draft, g)[0];
	const panel = document.createElement("div");
	panel.className = "rule-detail";
	const back = document.createElement("button");
	back.className = "btn small ghost back";
	back.textContent = tx("‹ 返回规则列表");
	back.onclick = () => returnToRules(key);
	const headers = { skills: tx("技能配置"), melee_fists: tx("近战套装（旧版）"), legendary_item: tx("传说物品"), size: tx("体型设置"), stealth: tx("隐身设置") };
	const rows = ruleRows(g, true);
	const p = draft.params[id];
	if (id === "legendary_item") rows.push(...legendaryRows(p, renderRecipe));
	if (id === "shrink" || id === "stealth") {
		const scale = id === "shrink", grow = scale && p.scale > 1;
		const prop = scale ? "scale" : "reveal";
		const base = grow ? 1.5 : window.ChaosRuleParams[id][prop];
		const title = scale ? tx("体型倍率") : tx("重新隐身时间（秒）");
		const input = numberControl({ title, value: p[prop], ...(scale
			? { min: grow ? 1.05 : 0.1, max: grow ? 3 : 1, step: 0.05, decimals: 2 }
			: { min: 0.5, max: 10, step: 0.5, decimals: 1, time: true }) }, update);
		const reset = document.createElement("button");
		reset.type = "button";
		reset.className = "btn xs link";
		reset.textContent = tx("还原为 ") + base + (scale ? tx(" 倍") : tx(" 秒"));
		reset.hidden = p[prop] === base;
		reset.onclick = () => { input.set(base); update(base); $("input", input.control).focus(); };
		function update(value) {
			p[prop] = value;
			reset.hidden = value === base;
			renderRecipe();
		}
		const row = settingRow({ title }, input.control);
		$(".setting-copy", row).append(reset);
		rows.push(row);
	}
	panel.append(settingsGroup(headers[key] || g.title, rows));
	const params = document.createElement("div");
	params.className = "params";
	params.dataset.rule = id;
	const hints = {
		hero_copy: tx("选英雄替换整套技能，或点技能槽单独替换。全部留空时随机一套。"),
		giants_tiny: tx("开局随机分配巨人方和小人方。"),
		stealth: tx("暗影突袭 · 耐力 +3 · 生命 +350。攻击、施法或使用物品后短暂显形。"),
		melee_fists: tx("替换全员背包，整局禁止买卖。")
	};
	let hint = hints[id] || "";
	if (key === "skills" && draft.rules.includes("no_cooldown")) hint += tx("冷却由「技能冷却与增益」接管。");
	if (hint) panel.insertAdjacentHTML("beforeend", `<p class="sub">${esc(hint)}</p>`);
	panel.append(params);
	box.replaceChildren(back, panel);
	if (id !== "shrink" && id !== "stealth" && id !== "legendary_item") renderParams(params, id, draft, renderRecipe, true);
}

function detailAddRule(box) {
	const categories = Object.entries(window.ChaosCategories).map(([k, v]) => [k, v.title]);
	const filter = choices([["", tx("全部")], ...categories], ruleCat, next => {
		ruleCat = next;
		box.scrollTop = ruleScroll = 0;
		draw();
	});
	filter.classList.add("rule-filter");
	filter.setAttribute("role", "group");
	filter.setAttribute("aria-label", tx("规则分类"));
	const list = document.createElement("div");
	list.className = "rule-list";
	function draw() {
		const groups = [];
		for (const [key, title] of categories) {
			if (ruleCat && key !== ruleCat) continue;
			const rows = Rules.groups.filter(g => g.cat === key).flatMap(g => ruleRows(g));
			const group = settingsGroup(title, rows);
			$(".settings-heading", group).hidden = !!ruleCat;
			groups.push(group);
		}
		list.replaceChildren(...groups);
	}
	draw();
	box.replaceChildren(filter, list);
}
function detailAddItem(box) {
	const tools = document.createElement("div");
	tools.className = "item-tools";
	tools.innerHTML = dHead(tx("添加物品"), `<label class="search">${icon("search")}<input id="itemSearch" aria-label="${tx("搜索物品")}" placeholder="${tx("搜索物品")}" value="${esc(itemQuery)}"></label>`);
	const filters = choices([["all", tx("全部")], ...ITEM_CATS, ["edited", tx("已添加")]], itemPickCat, value => {
		itemPickCat = value;
		refresh();
	});
	filters.classList.add("ip-tabs");
	filters.setAttribute("role", "group");
	filters.setAttribute("aria-label", tx("物品分类"));
	tools.append(filters);
	const grid = document.createElement("div");
	grid.id = "itemPick";
	grid.className = "item-pick well draft-grid";
	box.replaceChildren(tools, grid);
	const search = $("#itemSearch");
	function refresh() {
		itemFocus = "";
		box.scrollTop = itemScroll = 0;
		renderItemPicker();
	}
	search.oninput = () => { itemQuery = search.value; refresh(); };
	search.onkeydown = ev => {
		if (ev.key !== "Escape" || !itemQuery) return;
		itemQuery = search.value = "";
		refresh();
	};
	renderItemPicker();
	box.scrollTop = itemScroll;
	if (itemFocus) {
		const target = $$("[data-item]", grid).find(b => b.dataset.item === itemFocus);
		if (target) {
			target.focus({ preventScroll: true });
			const pos = target.getBoundingClientRect();
			if (pos.top < tools.getBoundingClientRect().bottom || pos.bottom > box.getBoundingClientRect().bottom)
				target.scrollIntoView({ block: "center" });
		} else search.focus({ preventScroll: true });
	}
	grid.onclick = ev => {
		const id = ev.target.closest("[data-item]")?.dataset.item;
		if (!id) return;
		if (!(draft.items ||= []).some(x => x.item === id)) {
			const fx = window.ChaosItemEffects[id];
			// Debuffs start as effects on the target team. Other items start as equipment.
			draft.items.push({ item: id, team: "both", give: !fx?.debuff, version: "normal", active: !!fx?.debuff,
				...(fx ? { modifier: fx.modifier, values: Object.fromEntries(fx.values.map(v => [v[0], v[3]])), off: [], meters: fx.values.filter(v => v[2] === "m").map(v => v[0]) } : {}) });
		}
		selectPart(`item:${id}`);
	};
}
// A custom mode's item: its team, whether it's handed out (which version, its stats) and, for the
// items that have one, its active effect kept on.
function detailItem(box, id) {
	const m = draft, e = m.items.find(x => x.item === id), it = window.ChaosItems[id], fx = window.ChaosItemEffects[id];
	box.onclick = null;
	const versions = [["normal", tx("普通")], ["enhanced", tx("加强")], ...(it.corrupt ? [["corrupted", tx("异化")]] : [])];
	const rows = fx && e.active ? fx.values.map(([k, label, unit, game, enh]) => {
		const u = unit === "m" ? tx("米/秒") : unit === "×" ? tx("倍") : tx(unit), on = !e.off?.includes(k);
		const fmt = v => unit === "×" ? `×${v}` : unit === "m" ? tx`${v} 米/秒` : `${v}${tx(unit)}`;
		const step = unit === "×" ? 0.05 : unit === "m" ? 0.25 : Math.abs(game) >= 100 ? 50 : 1;
		return `<div class="fx-row extra" data-k="${k}"><span><label class="switch"><input type="checkbox" ${on ? "checked" : ""}><span></span>${esc(label)}</label>
			<small>${tx`原版 ${fmt(game)}${enh !== game ? tx`，加强版 ${fmt(enh)}` : ""}`}</small></span>
			<label class="cd"${on ? "" : " hidden"}>${(unit === "秒" ? timeInput : stepperHtml)(unit === "×" ? 0.1 : -10000, unit === "×" ? 5 : 10000, step, step < 0.1 ? 2 : step < 1 ? 2 : 0, "small")}<span>${u}</span></label></div>`;
	}).join("") : "";
	box.innerHTML = dHead(`<span class="fx-icon">${itemArt(id, e.give ? e.version : "normal")}</span>${esc(it.name)}<span class="badge plain">${tierName(it.tier)} · ${ITEM_CATS.find(c => c[0] === it.cat)[1]}</span>`, removeBtn);
	const list = document.createElement("div");
	list.className = "settings-list item-settings";
	box.append(list);
	function update(key, value) {
		if (e[key] === value) return;
		const expanded = $$("details[open]", list).map(d => d.dataset.tune || "fixed");
		const scroll = box.scrollTop;
		e[key] = value;
		syncPassive(e, it);
		renderDetail();
		renderRecipe();
		for (const d of $$(".item-settings details", box)) d.open = expanded.includes(d.dataset.tune || "fixed");
		box.scrollTop = scroll;
		$(`[data-item-field="${key}"] :is(input,[aria-pressed=true])`, box)?.focus({ preventScroll: true });
	}
	function choice(key, title, options) {
		const control = choices(options, e[key], v => update(key, v));
		const row = settingRow({ title }, control);
		row.dataset.itemField = key;
		return row;
	}
	function branch(key, title, hint = "") {
		const group = document.createElement("div");
		group.className = "item-branch";
		const control = switchControl(e[key], on => update(key, on));
		const row = settingRow({ title, hint }, control);
		row.dataset.itemField = key;
		group.append(row);
		list.append(group);
		if (!e[key]) return null;
		const content = document.createElement("div");
		content.className = "item-children";
		group.append(content);
		return content;
	}
	list.append(choice("team", tx("分配阵营"), ITEM_TEAMS));
	const give = branch("give", tx("开局发放"));
	if (give) {
		give.append(choice("version", tx("物品版本"), versions));
		give.insertAdjacentHTML("beforeend", statRows(e, it));
	}
	if (fx) {
		const active = branch("active", tx("持续生效"), fx.special);
		if (active && rows) active.innerHTML = `<details class="tune" data-tune="active"><summary>${tx("效果参数")}<small></small></summary>${rows}</details>`;
	}
	function markChanges() {
		for (const group of $$("details.tune", box)) {
			const n = group.dataset.tune === "active"
				? fx.values.filter(([k, , , base]) => e.off?.includes(k) || e.values[k] !== base).length
				: it.stats.filter(s => e.statsOff?.includes(s[0]) || (e.stats?.[s[0]] != null && e.stats[s[0]] !== statOf(s, e.version))).length;
			$("summary small", group).textContent = n ? tx`已改 ${n} 项` : tx("默认");
		}
	}
	markChanges();
	$(".d-remove", box).addEventListener("click", () => { m.items = m.items.filter(x => x !== e); selectPart("add-item"); });
	syncPassive(e, it);
	for (const row of $$("[data-stat]", box)) {
		const k = row.dataset.stat, s = it.stats.find(x => x[0] === k);
		$(".stepper input", row).setAttribute("aria-label", s[1]);
		stepper($(".stepper", row), v => {
			const game = statOf(s, e.version);
			e.stats ||= {};
			if (v === game) delete e.stats[k]; else e.stats[k] = v;
			row.classList.toggle("diff", v !== game);
			$("em", row).textContent = v !== game ? tx("已改") : "";
			syncPassive(e, it); markChanges(); renderRecipe();
		}).set(e.stats?.[k] ?? statOf(s, e.version));
		$(".switch input", row).addEventListener("change", ev => {
			e.statsOff = (e.statsOff || []).filter(x => x !== k).concat(ev.target.checked ? [] : [k]);
			$(".cd", row).hidden = !ev.target.checked;
			syncPassive(e, it); markChanges(); renderRecipe();
		});
	}
	for (const row of $$(".fx-row[data-k]", box)) {
		const k = row.dataset.k;
		$(".stepper input", row).setAttribute("aria-label", $(".switch", row).textContent);
		stepper($(".stepper", row), v => { e.values[k] = v; markChanges(); renderRecipe(); }).set(e.values[k]);
		$(".switch input", row).addEventListener("change", ev => {
			e.off = (e.off || []).filter(x => x !== k).concat(ev.target.checked ? [] : [k]);
			markChanges();
			renderRecipe();
			$(".cd", row).hidden = !ev.target.checked;
		});
	}
}
function standardSettings(match, changed) {
	const title = tx("热身时间（秒）");
	const warmup = numberControl({ title, value: match.warmup, min: 0, max: 600, step: 5, time: true }, v => {
		match.warmup = v;
		changed();
	});
	return settingsGroup(tx("标准对局"), [settingRow({ title }, warmup.control)]);
}
function commonSettings(match, changed) {
	return settingsGroup(tx("通用设置"), [
		["lockHeroes", tx("开局后锁定英雄")], ["duplicateHeroes", tx("允许重复英雄")], ["intro", tx("开场动画")]
	].map(([key, title]) => matchSwitch(title, match[key], on => { match[key] = on; changed(); })));
}
function detailMatch(box) {
	const { match, brawl } = draft;
	const panel = document.createElement("div");
	panel.className = "match-options";
	box.onclick = null;
	if (isBrawl(draft)) {
		const weights = draftWeights(brawl);
		panel.append(draftSettings(brawl, () => {
			weights.refresh();
			renderRecipe();
		}), weights.control, activitySettings(brawl, true));
	} else {
		panel.append(standardSettings(match, renderRecipe), activitySettings(match, false));
	}
	panel.append(commonSettings(match, renderRecipe));
	box.replaceChildren(panel);
}
function teamSkills(el, p, changed) {
	el.innerHTML = '<div class="team-kits"></div>';
	for (const [i, team] of p.teams.entries()) {
		const side = document.createElement("section");
		side.setAttribute("aria-label", teamNames[i]);
		side.innerHTML = `<h4>${teamNames[i]}</h4><div></div>`;
		$(".team-kits", el).appendChild(side);
		skillPicker($("div", side), team, changed, true, true);
	}
}
// One picker for all assignments. In shared mode an empty slot follows the
// chosen base hero. In team mode it leaves each player's own skill alone.
function skillPicker(el, p, changed, whole, team = false) {
	let open = null;
	const slots = skillSlots;
	const eligible = window.ChaosHeroes.filter(([id]) => window.ChaosHeroKits[id]);
	const hero = () => team ? (p.slots.every(h => h === p.slots[0]) ? p.slots[0] : "") : p.hero;
	const slotSkill = i => team ? window.ChaosHeroKits[p.slots[i]]?.[i] : copySlot(p, i);
	function draw() {
		const base = hero();
		const preserve = team || (whole && Rules.partialKit(p));
		const fallback = preserve ? (p.slots.some(Boolean) ? tx("按槽替换") : tx("保留原技能")) : tx("随机英雄");
		el.innerHTML = `<div class="kit choose-kit${whole ? " kit-caps" : ""}">
			<button type="button" class="kit-who big pick${open === "hero" ? " open" : ""}" data-open="hero" aria-expanded="${open === "hero"}">
				${base ? gameImg(base, "kit-face") : `<span class="kit-face rand">${preserve ? "+" : "?"}</span>`}
				<b>${base ? esc(heroDisplay(base)) : fallback}</b><small>${team ? tx("替换整套") : tx("选择英雄")} ▾</small></button>
			<div class="kit-group well">${slots.map((title, i) => {
				const a = slotSkill(i);
				const name = a ? abilityName(a) : preserve ? tx("保留原技能") : tx("跟随英雄");
				const pick = `<button type="button" class="abil pick${open === i ? " open" : ""}" data-open="${i}" aria-expanded="${open === i}" title="${title} · ${esc(name)}">
					<span class="slot-label">${title}</span>
					<span class="ab-wrap">${a ? abilityImg(a) : `<span class="ab rand">${preserve ? "+" : "?"}</span>`}${p.slots[i] && p.slots[i] !== base ? gameImg(p.slots[i], "ab-hero") : ""}</span>
					<span class="cap">${esc(name)}</span></button>`;
				if (!whole) return pick;
				const cd = window.ChaosAbilities[a]?.[2];
				const original = !a ? tx("随英雄") : cd == null ? tx("原版未知") : tx`原版 ${cd} 秒`;
				return `<div class="kit-slot">${pick}<button type="button" class="kit-original" disabled
					aria-label="${tx`还原${title}冷却上限，${original}`}">${original}</button></div>`;
			}).join("")}</div>${whole ? `<span class="kit-limit">${tx("冷却上限（秒）")}</span>` : ""}</div>
			${open !== null ? `<div class="hero-picker"><div class="row"><input class="small" aria-label="${tx("搜索英雄或技能")}" placeholder="${open === "hero" ? tx("搜索英雄") : tx("搜索英雄或技能")}">
				<button type="button" class="btn small ghost" data-close>${tx("收起")}</button></div><div class="picker shown well"></div></div>` : ""}`;
		if (open !== null) {
			const input = $(".hero-picker input", el);
			input.oninput = () => drawOptions(input.value.trim().toLowerCase());
			drawOptions("");
			input.focus({ preventScroll: true });
		}
		if (!whole) return;
		$$(".kit-slot", el).forEach((cell, i) => {
			const reset = $(".kit-original", cell);
			const field = numberControl({
				title: slots[i] + tx("冷却上限（秒）"), value: p.cooldowns[i],
				min: 0, max: 600, step: 0.1, decimals: 1, time: true
			}, update);
			const input = $("input", field.control);
			input.placeholder = tx("默认");
			input.setAttribute("aria-description", reset.textContent);
			cell.append(field.control);
			function sync(v) {
				input.value = v ? String(v) : "";
				reset.disabled = !v;
				reset.title = v ? tx("还原为默认冷却") : "";
				cell.classList.toggle("modified", !!v);
			}
			function update(v) {
				sync(v);
				if (p.cooldowns[i] === v) return;
				p.cooldowns[i] = v;
				changed();
			}
			reset.onclick = () => { update(0); input.focus({ preventScroll: true }); };
			sync(p.cooldowns[i]);
		});
	}
	function drawOptions(q) {
		const all = open === "hero", current = all ? hero() : p.slots[open];
		const none = team ? (all ? tx("全部保留") : tx("保留原技能")) : all ? tx("每次随机") : whole && !p.hero ? tx("保留原技能") : tx("跟随英雄");
		const buttons = eligible.map(([id, zh, en]) => {
			const ability = all ? null : window.ChaosHeroKits[id][open];
			const name = ability ? abilityName(ability) : zh;
			if (q && ![zh, en, name].join(" ").toLowerCase().includes(q)) return "";
			const art = ability ? `<span class="ab-wrap">${abilityImg(ability)}${gameImg(id, "ab-hero")}</span>` : gameImg(id, "kit-face");
			return `<button data-pick="${id}" aria-pressed="${current === id}" title="${esc(heroName(id))}">${art}${esc(name)}${ability ? `<small>${esc(zh)}</small>` : ""}</button>`;
		}).join("");
		const picker = $(".picker", el);
		picker.innerHTML = (q ? "" : `<button data-pick=""><span class="kit-face rand">${team ? "↶" : "?"}</span>${none}</button>`)
			+ (buttons || `<p class="sub">${tx("未找到匹配项")}</p>`);
		picker.scrollTop = 0;
	}
	el.onclick = e => {
		const b = e.target.closest("[data-open], [data-pick], [data-close]");
		if (!b) return;
		const previous = open;
		if (b.dataset.open !== undefined) {
			const which = b.dataset.open === "hero" ? "hero" : +b.dataset.open;
			open = open === which ? null : which;
		} else {
			const id = b.dataset.pick;
			if (id !== undefined) {
				if (open === "hero") {
					if (!team) p.hero = id;
					p.slots = Array(4).fill(team ? id : "");
				} else {
					p.slots[open] = !team && id === p.hero ? "" : id;
				}
				changed();
			}
			open = null;
		}
		draw();
		if (open === null && previous !== null) $(`[data-open="${previous}"]`, el)?.focus({ preventScroll: true });
	};
	draw();
}
// Controls for one rule's settings, bound to the mode being edited.
function renderParams(el, id, mode, changed, whole = false) {
	const p = mode.params[id];
	const num = (label, key, min, max, step) => {
		const f = document.createElement("label");
		f.className = "field";
		f.innerHTML = `<span>${label}</span>${stepperHtml(min, max, step, step < 0.1 ? 2 : step < 1 ? 1 : 0)}`;
		el.appendChild(f);
		stepper($(".stepper", f), v => { p[key] = v; changed(); }).set(p[key]);
	};
	switch (id) {
		case "legendary_item":
			if (whole) el.append(...legendaryRows(p, changed));
			break;
		case "melee_fists": {
			// The items as the shop shows them, enhanced ones with the shop's cyan corner and arrow.
			const grid = document.createElement("div");
			grid.className = "item-grid";
			const draw = () => {
				grid.classList.toggle("enhanced", !!p.enhanced);
				grid.innerHTML = "";
				for (const [item, name] of window.ChaosMeleeItems) {
					const on = p.items.includes(item);
					const tile = document.createElement("button");
					tile.type = "button";
					tile.className = "item-tile" + (on ? " on" : "");
					tile.setAttribute("aria-pressed", on);
					tile.dataset.melee = item;
					tile.title = on ? tx`${name}（点击去掉）` : tx`${name}（点击加入）`;
					tile.innerHTML = `<span class="art">${gameImg(item)}${gameImg("enhanced_arrow", "enh")}${on ? `<em>${icon("check")}</em>` : ""}</span><span class="name">${esc(name)}</span>`;
					tile.addEventListener("click", () => {
						p.items = on ? p.items.filter(x => x !== item) : window.ChaosMeleeItems.map(i => i[0]).filter(x => x === item || p.items.includes(x));
						draw(); changed();
						$(`[data-melee="${item}"]`, grid)?.focus({ preventScroll: true });
					});
					grid.appendChild(tile);
				}
			};
			draw();
			el.appendChild(grid);
			if (el.closest(".rule-detail")) {
				el.append(settingsGroup(tx("套装效果"), [[tx("加强版装备"), "enhanced"], [tx("沉默"), "silence"], [tx("缴械"), "disarm"]].map(([label, key]) =>
					matchSwitch(label, p[key], on => { p[key] = on; if (key === "enhanced") draw(); changed(); }))));
				break;
			}
			const row = document.createElement("div");
			row.className = "toggle-row";
			el.appendChild(row);
			for (const [label, key] of [[tx("加强版"), "enhanced"], [tx("沉默"), "silence"], [tx("缴械"), "disarm"]]) {
				const f = document.createElement("label");
				f.className = "switch";
				f.innerHTML = `<input type="checkbox" ${p[key] ? "checked" : ""}><span></span>${label}`;
				$("input", f).addEventListener("change", e => { p[key] = e.target.checked; if (key === "enhanced") draw(); changed(); });
				row.appendChild(f);
			}
			break;
		}
		case "shrink":
			if (p.scale > 1) num(tx("全员体型（倍）"), "scale", 1.05, 3, 0.05);
			else num(tx("全员体型（倍）"), "scale", 0.1, 1, 0.05);
			break;
		case "plants_zombies": {
			if (whole && p.teams) { teamSkills(el, p, changed); break; }
			// The two sides' abilities as the game shows them, each with its cooldown.
			const [necro, forge] = [window.ChaosHeroKits.hero_necro, window.ChaosHeroKits.hero_forge];
			el.insertAdjacentHTML("beforeend", `
				<div class="kit-row">${kitWho("hero_necro", tx("僵尸"))}${kitGroup([necro[1], necro[3]], "zombie")}</div>
				<div class="kit-row">${kitWho("hero_forge", tx("植物"))}${kitGroup([forge[0]], "turret")}${kitGroup([forge[2]], "wall")}</div>`);
			bindCooldowns(el);
			break;
		}
		case "lash_kit": {
			const lash = window.ChaosHeroKits.hero_lash;
			el.insertAdjacentHTML("beforeend", `<div class="kit">${kitWho("hero_lash", "", true)}${kitGroup(lash.slice(0, 3), "cooldown", tx("小技能冷却"), true)}
				<div class="kit-group well stack">${kitAbility(lash[3])}<small class="cd-note">${tx("大招冷却不变")}</small></div></div>`);
			bindCooldowns(el);
			break;
		}
		case "stealth": {
			const id = "upgrade_shadow_strike";
			el.innerHTML = `<div class="fx"><div class="fx-side well">
				<div class="fx-head"><span class="fx-icon">${itemArt(id, "normal")}</span>
					<div><b>${tx("暗影突袭")}</b><small>${tx("耐力 +3 · 额外生命 +350")}</small></div></div>
				<p class="sub">${tx("敌人靠近也不会显形。隐身近战可吸取子弹和元灵抗性，并造成持续伤害。")}</p>
				<div class="fx-row"><span>${tx("攻击、放技能或使用物品后重新隐身")}</span><label class="cd" data-key="reveal">${timeInput(0.5, 10, 0.5, 1, "small")}<span>${tx("秒")}</span></label></div>
				</div></div>`;
			$(".cd input", el).setAttribute("aria-label", tx("重新隐身时间（秒）"));
			bindCooldowns(el);
			break;
		}
		case "giants_tiny": {
			const card = side => {
				const { key, name, item } = side;
				const fx = window.ChaosEffectItems[item];
				const row = ([stat, label, unit, game, enhanced, step, min, max], extra = false) => {
					const field = key + "-" + stat;
					const title = extra ? `<label class="switch"><input type="checkbox"><span></span>${esc(label)}</label>` : esc(label);
					const original = tx`游戏 ${fxNum(game, unit)}${enhanced !== game ? tx(" · 加强 ") + fxNum(enhanced, unit) : ""}`;
					return `<div class="fx-row${extra ? " extra" : ""}" data-size-field="${field}" data-k="${stat}">
						<span>${title}<small>${original}</small></span>
						<label class="cd">${stepperHtml(min, max, step, step < 0.1 ? 2 : step < 1 ? 1 : 0, "small")}<span>${unit === "×" ? tx("倍") : tx(unit)}</span></label>
						<button type="button" class="btn xs link reset-stat" aria-label="${tx`还原${name}${label}`}"></button></div>`;
				};
				const scale = fx.values.find(v => v[0] === "ModelScaleGrowth");
				return `<section class="fx-side well size-card" data-side="${key}">
					<div class="fx-head"><span class="fx-icon">${gameImg(item)}</span>
						<div><b>${name}</b><small>${key === "giant" ? tx("抗性与近战伤害") : tx("移速与射速")}</small></div>
						<strong class="scale-value"></strong></div>
					<div class="scale-control">${row(scale)}</div>
					<div class="size-stats"></div>
					<details class="tune"><summary>${tx`微调${name}属性`}<small></small></summary>
						${fx.values.filter(v => v !== scale).map(v => row(v)).join("")}
						${(fx.extras || []).map(v => row(v, true)).join("")}
					</details></section>`;
			};
			el.innerHTML = (whole ? "" : `<p class="sub">${tx("触发时随机分配两队，事件结束后恢复。")}</p>`)
				+ `<div class="fx two">${window.ChaosSizeSides.map(card).join("")}</div>`;
			for (const side of window.ChaosSizeSides) {
				const { key, name, item } = side, fx = window.ChaosEffectItems[item], vals = p[key];
				const panel = $(`[data-side="${key}"]`, el);
				const refresh = () => {
					$(".scale-value", panel).textContent = Math.round(vals.ModelScaleGrowth * 100) + "%";
					$(".size-stats", panel).textContent = sideStats(p, side).join(" · ");
					const n = window.ChaosSizeChanges(p).filter(c => c.key === key && c.stat !== "ModelScaleGrowth").length;
					$("summary small", panel).textContent = n ? tx`已改 ${n} 项` : "";
				};
				for (const r of $$(".fx-row", panel)) {
					const k = r.dataset.k, base = window.ChaosRuleParams.giants_tiny[key][k];
					const [, label, unit, game] = [...fx.values, ...(fx.extras || [])].find(v => v[0] === k);
					const sw = $(".switch input", r), reset = $(".reset-stat", r);
					$(".stepper input", r).setAttribute("aria-label", name + (english ? " · " : "") + label + (english ? " (" : "（") + (unit === "×" ? tx("倍") : tx(unit)) + (english ? ")" : "）"));
					const step = stepper($(".stepper", r), apply);
					function apply(v) {
						vals[k] = v;
						sync();
						refresh();
						changed();
					}
					function sync() {
						if (sw) {
							sw.checked = vals[k] > 0;
							$(".cd", r).hidden = !sw.checked;
						}
						step.set(sw && !vals[k] ? game : vals[k]);
						reset.hidden = vals[k] === base;
						reset.textContent = base ? tx`还原为 ${statText(base, unit)}` : sw ? tx("还原为关闭") : tx("还原为 0%");
					}
					if (sw) sw.onchange = () => apply(sw.checked ? game : 0);
					reset.onclick = () => {
						apply(base);
						(sw || $(".stepper input", r)).focus({ preventScroll: true });
					};
					sync();
				}
				refresh();
			}
			break;
		}
		case "hero_copy":
			skillPicker(el, p, changed, whole);
			break;
	}
	function fxNum(v, unit) {
		return unit === "×" ? `×${v}` : unit === "%" ? `${v}%` : `+${v} ${tx(unit)}`;
	}
	// Ability-kit pieces: a hero, a group of abilities with a cooldown setting bound to p[key].
	function kitWho(hero, role, big) {
		return `<div class="kit-who${big ? " big" : ""}">${gameImg(hero, "kit-face")}<b>${role || esc(heroDisplay(hero))}</b>${role ? `<small>${esc(heroDisplay(hero))}</small>` : ""}</div>`;
	}
	function kitAbility(id, cap) {
		return `<figure class="abil"><span class="ab-wrap">${abilityImg(id)}</span><figcaption class="cap">${esc(cap || abilityName(id))}</figcaption></figure>`;
	}
	function kitGroup(ids, key, label = tx("冷却"), stack = false) {
		return `<div class="kit-group well${stack ? " stack" : ""}"><div class="kit-abils">${ids.map(id => kitAbility(id)).join("")}</div>
			<label class="cd" data-key="${key}"><span>${label}</span>${timeInput(0.5, 120, 0.5, 1, "small")}<span>${tx("秒")}</span></label></div>`;
	}
	function bindCooldowns(box) {
		for (const c of $$(".cd", box)) {
			const key = c.dataset.key;
			const original = window.ChaosRuleParams[id][key];
			const title = c.closest(".fx-row")?.querySelector("span") || $("span", c);
			const hint = document.createElement("small");
			if (title && el.closest(".event-detail")) {
				hint.className = "cd-note";
				hint.textContent = tx`默认 ${original} 秒`;
				hint.hidden = p[key] === original;
				title.append(hint);
			}
			stepper($(".stepper", c), v => {
				p[key] = v;
				hint.hidden = v === original;
				changed();
			}).set(p[key]);
		}
	}
}
// A custom mode's items, picked from the shop as the game lays it out: a tab per category, a row
// per tier (5: the legendaries); each item once.
const ITEM_TEAMS = [["both", tx("两队")], ...Object.entries(TEAM_NAME)];
const { ITEM_CATS, filterItems, tierName } = window.ChaosWeights;
let itemPickCat = "all", itemQuery = "", itemScroll = 0, itemFocus = "";
// An item's picture, with the shop's mark for an enhanced or corrupted one.
const itemArt = (id, version, catalogue = window.ChaosItems) => {
	const it = catalogue[id] || {};
	return `${it.icon ? `<img class="gimg" src="game-image/${it.icon}" alt="" onerror="this.remove()">` : ""}${version === "corrupted" ? gameImg("corrupted_frame", "cframe") : ""}${version === "enhanced" ? `<i class="eglow"></i>${gameImg("enhanced_arrow", "enh")}` : ""}`;
};
function renderItemPicker() {
	const added = new Map((draft.items || []).map(e => [e.item, e]));
	const items = filterItems(Object.entries(window.ChaosItems), itemPickCat, itemQuery, id => added.has(id));
	const tile = ([id, it]) => {
		const entry = added.get(id);
		const name = esc(it.name), label = entry ? name + tx(" · 已添加，点击编辑") : name;
		return `<button type="button" class="ip-item cat-${it.cat}" data-item="${id}" title="${label}" aria-label="${label}">
			<span class="art">${itemArt(id, entry?.give ? entry.version : "normal")}${entry ? '<i class="item-check" aria-hidden="true">✓</i>' : ""}</span>
			<span class="name">${name}</span></button>`;
	};
	$("#itemPick").innerHTML = [1, 2, 3, 4, 5].map(t => {
		const group = items.filter(([, it]) => it.tier === t);
		return group.length ? `<div class="ip-row"><b>${tierName(t)}</b><div>${group.map(tile).join("")}</div></div>` : "";
	}).join("") || `<p class="hint center">${itemPickCat === "edited" && !added.size ? tx("尚未添加物品") : tx("没有符合条件的物品")}</p>`;
}
// A handed-out item's passive stats: the game's value for the chosen version, changed or switched
// off per stat; and what its own code works out, which stays as it is.
const statOf = (s, version) => version === "enhanced" ? s[4] : version === "corrupted" ? s[5] : s[3];
function statRows(e, it) {
	if (!it.stats.length && !it.fixed.length) return "";
	const rows = it.stats.map(s => {
		const [k, label, unit] = s, game = statOf(s, e.version), on = !e.statsOff?.includes(k), v = e.stats?.[k] ?? game;
		const step = unit === "米" ? 0.25 : unit === "秒" ? 0.5 : Math.abs(game) >= 100 ? 5 : Math.abs(game) >= 1 ? 1 : 0.05;
		return `<div class="fx-row extra${on && v !== game ? " diff" : ""}" data-stat="${k}"><span><label class="switch"><input type="checkbox" ${on ? "checked" : ""}><span></span>${esc(label)}</label>
			<small>${tx`原版 ${game}${tx(unit)}`}<em>${on && v !== game ? tx("已改") : ""}</em></small></span>
			<label class="cd"${on ? "" : " hidden"}>${(unit === "秒" ? timeInput : stepperHtml)(-100000, 100000, step, step < 1 ? 2 : 0, "small")}<span>${esc(tx(unit))}</span></label></div>`;
	}).join("");
	return `${rows ? `<details class="tune" data-tune="stats"><summary>${tx("物品属性")}<small></small></summary>${rows}</details>` : ""}
		${it.fixed.length ? `<details class="fx-other"><summary>${tx`固定属性（${it.fixed.length} 项）`}</summary><ul>${it.fixed.map(([l, v]) => `<li>${esc(l)} ${esc(v)}</li>`).join("")}</ul></details>` : ""}`;
}
// What the program needs for the passive: all its values, sent only when one differs from the game.
function syncPassive(e, it) {
	const keys = new Set(it.stats.map(s => s[0]));
	if (e.stats) for (const k of Object.keys(e.stats)) if (!keys.has(k)) delete e.stats[k];
	if (e.statsOff) e.statsOff = e.statsOff.filter(k => keys.has(k));
	const changed = e.give && it.passive && (Object.keys(e.stats || {}).length || e.statsOff?.length);
	if (!changed) { delete e.passive; delete e.passiveValues; delete e.statMeters; return; }
	e.passive = it.passive;
	e.passiveValues = Object.fromEntries(it.stats.map(s => [s[0], e.stats?.[s[0]] ?? statOf(s, e.version)]));
	e.statMeters = it.stats.filter(s => s[2] === "米").map(s => s[0]);
}
const TIMING = [
	{ key: "interval", label: tx("事件间隔（秒）"), min: 10, max: 1800, step: 5 },
	{ key: "first", label: tx("首次触发（秒）"), min: 1, max: 1800, step: 5 },
	{ key: "boost", label: tx("未出现事件加成（倍）"), min: 1, max: 10, step: 0.5, decimals: 1 },
];
function eventPercent(share) {
	return (share * 100).toFixed(2).replace(/\.?0+$/, "") + "%";
}
function eventTriggers(m, changed) {
	function trigger(title, model, fields) {
		const block = document.createElement("div");
		block.className = "event-trigger";
		const children = document.createElement("div");
		children.className = "event-times";
		children.hidden = !model.on;
		block.append(matchSwitch(title, model.on, on => {
			model.on = on;
			children.hidden = !on;
			changed();
		}), children);
		for (const f of fields) {
			const amount = numberControl({ title: f.label, value: model[f.key], ...f, time: true }, v => {
				model[f.key] = v;
				changed();
			});
			children.append(settingRow({ title: f.label }, amount.control));
		}
		return block;
	}
	return [
		trigger(tx("定时更换"), m.random, TIMING.filter(f => f.key !== "boost").reverse()),
		trigger(tx("击败巨像或中路 Boss 追加事件"), m.bonus, [{ key: "duration", label: tx("持续时间（秒）"), min: 10, max: 1800, step: 10 }])
	];
}
function detailRandom(box) {
	const m = draft, view = eventView;
	if (view.id && !EventPool.entries(m).rows.find(r => r.event.id === view.id)?.conflict)
		return eventParameters(box, m, view);
	view.id = "";
	const panel = document.createElement("div");
	panel.className = "event-options";
	panel.append(settingsGroup(tx("触发方式"), eventTriggers(m, () => { sync(); renderRecipe(); })));
	const warning = document.createElement("span");
	warning.className = "event-warning";
	warning.setAttribute("role", "status");
	warning.textContent = tx("没有可抽取的事件");
	const pick = expandableRow({ title: tx("选择事件"), hint: " ", name: "event-options", icon: matchIcon("list") }, []);
	const odds = expandableRow({ title: tx("抽取权重"), hint: " ", name: "event-options", icon: matchIcon("sliders") }, []);
	panel.append(settingsGroup(tx("事件池"), [pick, odds], warning));
	box.replaceChildren(panel);
	const refreshers = [];
	function sync() {
		const pool = EventPool.entries(m);
		const n = pool.live.length;
		warning.hidden = n > 0 || !(m.random.on || m.bonus.on);
		setSummary(pick, tx`已选 ${n} / ${pool.rows.length}`);
		const categories = $(".setting-hint", pick);
		categories.classList.add("event-counts");
		categories.innerHTML = EventPool.categories.map(cat => {
			const count = pool.live.filter(r => r.event.cat === cat).length;
			return `<span class="cat-${cat}"><i class="rdot"></i>${window.ChaosCategories[cat].title} ${count}</span>`;
		}).join("");
		const equal = n && pool.live.every(r => r.setting.weight === pool.live[0].setting.weight);
		setSummary(odds, !n ? tx("未选择事件") : equal ? tx`每项基础占比 ${eventPercent(1 / n)}` : tx("自定义"));
		$(".setting-hint", odds).textContent = tx`未出现事件加成 ×${m.random.boost}`;
		for (const refresh of refreshers) refresh(pool);
	}
	function bind(fold, key) {
		let mounted = false;
		function mount() {
			if (mounted) return;
			mounted = true;
			refreshers.push(eventTable($(".setting-content", fold), m, view, key, () => {
				sync();
				renderRecipe();
			}, id => {
				view.id = id;
				view.scroll = box.scrollTop;
				view.panel = key;
				box.scrollTop = 0;
				detailRandom(box);
				$(".back", box).focus({ preventScroll: true });
			}));
		}
		if (view.panel === key) {
			fold.open = true;
			mount();
		}
		fold.ontoggle = () => {
			if (!fold.isConnected) return;
			if (!fold.open) {
				if (view.panel === key) view.panel = "";
				return;
			}
			const entering = view.panel !== key;
			view.panel = key;
			mount();
			sync();
			if (entering) box.scrollTop += fold.getBoundingClientRect().top - box.getBoundingClientRect().top - 8;
		};
	}
	bind(pick, "pick");
	bind(odds, "odds");
	sync();
}

function eventParameters(box, m, view) {
	const id = view.id, event = EVENTS[id];
	const back = document.createElement("button");
	back.className = "btn small ghost back";
	back.textContent = tx("‹ 返回事件池");
	back.onclick = () => {
		view.id = "";
		detailRandom(box);
		box.scrollTop = view.scroll;
		$('[data-adjust-event="' + id + '"]', box)?.focus({ preventScroll: true });
	};
	const panel = document.createElement("div");
	panel.className = "rule-detail event-detail";
	panel.innerHTML = dHead(esc(event.title), `<button type="button" class="btn small link">${tx("还原参数")}</button>`);
	const reset = $("button", panel);
	const params = document.createElement("div");
	params.className = "params cat-" + event.cat;
	panel.append(params);
	box.replaceChildren(back, panel);
	const sync = () => { reset.disabled = !EventPool.changed(m, id); };
	reset.onclick = () => {
		EventPool.reset(m, id);
		renderRecipe();
		eventParameters(box, m, view);
		$(".back", box).focus({ preventScroll: true });
	};
	renderParams(params, id, m, () => { sync(); renderRecipe(); });
	sync();
}
function eventTable(container, m, view, key, changed, adjust) {
	const weights = key === "odds";
	const tools = document.createElement("div");
	tools.className = "event-tools";
	const list = document.createElement("div");
	list.className = "event-list";
	const filter = choices([["", tx("全部")], ...EventPool.categories.map(cat => [cat, window.ChaosCategories[cat].title])], view[key] || "", cat => {
		view[key] = cat;
		refresh(EventPool.entries(m));
		const detail = container.closest(".detail");
		const offset = container.getBoundingClientRect().top - detail.getBoundingClientRect().top;
		if (offset < 0) detail.scrollTop += offset - 8;
	});
	filter.setAttribute("role", "group");
	filter.setAttribute("aria-label", tx("事件分类"));
	const actions = document.createElement("div");
	actions.className = "event-actions";
	tools.append(filter, actions);
	container.append(tools, list);
	const section = row => !view[key] || row.event.cat === view[key];
	let syncTools;
	if (weights) {
		const { boost } = m.random;
		const f = TIMING.find(f => f.key === "boost");
		const amount = numberControl({ ...f, value: boost, title: f.label }, value => {
			m.random.boost = value;
			changed();
		});
		const options = document.createElement("div");
		options.className = "event-bias";
		options.append(settingRow({ title: f.label, hint: tx("实际抽取会避开冲突，并降低已出现事件的权重。") }, amount.control));
		container.prepend(options);
		actions.innerHTML = `<button class="btn xs link">${tx("还原全部权重")}</button><span>${tx("权重")}</span><span>${tx("基础占比")}</span>`;
		const reset = $("button", actions);
		reset.onclick = () => {
			EventPool.resetWeights(m);
			amount.set(m.random.boost);
			changed();
		};
		syncTools = pool => {
			reset.disabled = m.random.boost === EventPool.defaults.boost &&
				!pool.rows.some(r => !r.conflict && r.setting.weight !== EventPool.defaults.weight);
		};
	} else {
		actions.innerHTML = `<span></span><button class="btn xs link">${tx("全选")}</button><button class="btn xs link">${tx("清空")}</button>`;
		const [all, none] = $$("button", actions);
		for (const b of [all, none]) b.onclick = () => {
			for (const row of EventPool.entries(m).rows.filter(section)) EventPool.enable(row, b === all);
			changed();
		};
		syncTools = pool => {
			const shown = pool.rows.filter(r => section(r) && !r.conflict);
			const count = shown.filter(r => r.selected).length;
			$("span", actions).textContent = view[key] ? tx`本类已选 ${count} / ${shown.length}` : tx`可选 ${shown.length} 项`;
			all.disabled = count === shown.length;
			none.disabled = count === 0;
		};
	}
	const controls = new Map();
	const rows = EventPool.entries(m).rows.sort((a, b) => Number(!!a.conflict) - Number(!!b.conflict));
	for (const row of rows) {
		const { event, setting, conflict } = row;
		const { id, title, cat } = event;
		const node = document.createElement("div");
		node.className = "event-row cat-" + cat;
		node.dataset.event = id;
		const group = conflict && Rules.group(conflict);
		const name = group && group.key !== "shop" ? ruleName(m, group) : EVENTS[conflict]?.title;
		const reason = conflict && (conflict === id ? tx("已设为整局规则") : tx`与「${name}」冲突`);
		const edited = !conflict && !weights && EventPool.changed(m, id);
		const desc = reason || (!weights && (edited ? ruleDesc(id, m.params) : event.desc));
		node.innerHTML = `<i class="rdot"></i><div class="event-name"><b>${esc(title)}</b>${desc ? `<small>${esc(desc)}</small>` : ""}</div>`;
		const sync = {};
		if (weights) {
			node.classList.add("event-weight");
			const amount = numberControl({ title: title + tx("权重"), value: setting.weight, min: 0, max: 100 }, value => {
				EventPool.weight(row, value);
				changed();
			});
			amount.disable(!!conflict);
			node.append(amount.control);
			node.insertAdjacentHTML("beforeend", '<div class="event-share"><span></span><div><i></i></div></div>');
			sync.amount = amount;
		} else {
			if (!conflict && EventPool.fields(id).length) {
				const button = document.createElement("button");
				button.type = "button";
				button.className = "btn xs link";
				button.dataset.adjustEvent = id;
				button.setAttribute("aria-label", tx`调整${title}`);
				button.textContent = edited ? tx("已调整") : tx("调整");
				button.onclick = () => adjust(id);
				node.append(button);
			}
			const toggle = switchControl(row.selected, enabled => {
				EventPool.enable(row, enabled);
				changed();
			});
			sync.input = $("input", toggle);
			sync.input.setAttribute("aria-label", reason ? title + tx("，") + reason : title);
			sync.input.disabled = !!conflict;
			node.append(toggle);
		}
		controls.set(id, { node, ...sync });
		list.append(node);
	}
	function refresh(pool) {
		syncTools(pool);
		for (const row of pool.rows) {
			const { node, input, amount } = controls.get(row.event.id);
			node.hidden = !section(row);
			node.classList.toggle("off", !row.selected);
			node.classList.toggle("blocked", !!row.conflict);
			if (input) input.checked = row.selected;
			if (weights) {
				amount.set(row.setting.weight);
				$(".event-share span", node).textContent = row.conflict ? tx("冲突") : row.selected ? eventPercent(row.share) : tx("未选");
				$(".event-share i", node).style.width = row.share * 100 + "%";
			}
		}
	}
	return refresh;
}
// ── 对局 ──────────────────────────────────────────────────────
// The match: a header, the two teams' heroes on the sides, and the map in the middle with
// heroes, troopers, neutral camps and buildings where they are (the plugin's state, every second).
let live = null, liveAt = 0, liveStep = 250, focusSlot = null;
let watchingMap = false;
function mapVisible() {
	return !document.hidden && $("#page-live").classList.contains("active") && $("#liveOverview").classList.contains("active");
}
function syncMap() {
	const active = serverUp && mapVisible();
	if (watchingMap !== active) {
		watchingMap = active;
		host.send({ type: "watchMap", enabled: active });
		if (!active) {
			cancelFloor();
			live = null;
			liveAt = 0;
			liveStep = 250;
			focusSlot = null;
			clearMovingMarkers();
			setLayer("#mkBase", "");
			setLayer("#mkObjs", "");
			$(".live-actions .menu").open = false;
		}
	}
	if (mapVisible()) renderLive();
}
document.addEventListener("visibilitychange", syncMap);

async function matchAction(message, confirm) {
	if (!live || !watchingMap) return;
	const mode = live.mode;
	const player = message.type === "player" && live.players.find(p => p.slot === message.slot);
	if (confirm && !await confirmBox(...confirm)) return;
	if (!watchingMap || !live || live.mode !== mode) return;
	if (player && !live.players.some(p => p.slot === player.slot && p.ticket === player.ticket && p.name === player.name)) return;
	host.send(message);
}

// Per map: the game's minimap picture (it covers the map's citadel_minimap_boundary square exactly),
// the three lanes in the game's lane colours, and the zipline ropes. The lanes are the centre lines of the map's
// lane_marker_path entities (four per lane, averaged and simplified), in world units.
const MAPS = {
	dl_midtown: {
		image: "panorama/images/minimap/base/minimap_midtown_mid_psd.vtex_c",
		lanes: [
			["#FFDF40", [[-2275,-7401],[-2031,-6817],[-2178,-6643],[-2672,-6559],[-3562,-6609],[-4052,-6481],[-4434,-6160],[-4904,-4852],[-5246,-4698],[-6134,-4639],[-6475,-4492],[-6761,-4078],[-6891,-3074],[-7187,-2847],[-8115,-2452],[-8235,-2238],[-8215,-1859],[-7890,-1333],[-7647,226],[-7030,1116],[-6970,3251],[-6824,3432],[-5983,3695],[-5212,5396],[-4887,5576],[-4393,5624],[-3672,6091],[-1979,6522],[252,6691],[499,6935],[499,7178],[346,7370]]],
			["#2EC7E6", [[-1280,-7440],[-1301,-4098],[-1112,-3648],[-364,-2999],[-112,-2580],[130,2529],[332,2881],[1090,3641],[1307,4172],[1288,7520]]],
			["#6BB247", [[-298,-7390],[-516,-6949],[-524,-6829],[-369,-6662],[2301,-6409],[3075,-6056],[3979,-5236],[5305,-5005],[5510,-4887],[5718,-3936],[6381,-3654],[6853,-3126],[7058,-2041],[7078,-960],[7663,-215],[7869,1144],[8167,1793],[8156,2161],[7994,2471],[7319,2698],[7133,2848],[6999,3189],[6863,4153],[6402,4724],[3978,6386],[3522,6564],[2669,6625],[2215,6789],[2051,7077],[2223,7377]]],
		],
	},
};
const DEFAULT_BOUNDS = [-10752, -10752, 10752, 10752];
// The game's minimap icons (panorama/images/minimap) and its team colours (hud_minimap.vcss).
const MM = "game-image/panorama/images/minimap/";
const TEAM_RGB = { amber: [231, 182, 89], sapphire: [91, 121, 230], none: [200, 200, 200] };
let floorFor = null, pendingFloor = null, mapCrop = [0, 0, 1000, 1000];
let mapTeam = 2;
const ENEMY_RED = "#dc5036";
const CAMP_ICON = { small: "neutral_small_psd", medium: "neutral_medium_psd", large: "neutral_large_psd", vault: "neutral_vault_psd", shop: "minimap_shop_psd" };

// Pick the lane colour from its map geometry. Lane numbers and old internal colour names
// differ between map revisions. The positions are used only for colouring, never ownership.
function laneColour(x, y, lanes) {
	let best = Infinity, colour = "#ddd4b9";
	for (const [candidate, points] of lanes) for (const [px, py] of points) {
		const distance = (px - x) ** 2 + (py - y) ** 2;
		if (distance < best) { best = distance; colour = candidate; }
	}
	return colour;
}

// The server sends [entity index, x, y, team, capture state, capturable, lane, ...connected indices].
// Learn each side's capture value from its permanently owned base nodes. Some maps use the
// same idle state on both sides and report ownership directly in the entity's team number.
function drawZiplines(nodes, lanes, at, friendly) {
	const byId = new Map(nodes.map(n => [n[0], n])), edges = new Set();
	const bases = new Map(), middles = new Map();
	for (const n of nodes) {
		const [, , y, team, state, capturable, lane] = n;
		if (!capturable && (team === 2 || team === 3)) {
			bases.set(state, (bases.get(state) || 0) | (team === 2 ? 1 : 2));
		}
		if (!middles.has(lane) || Math.abs(y) < Math.abs(middles.get(lane)[2])) middles.set(lane, n);
	}
	const calibrated = [...bases.values()].includes(1) && [...bases.values()].includes(2);
	const colours = new Map([...middles].map(([lane, n]) => [lane, laneColour(n[1], n[2], lanes)]));
	function stroke(n) {
		const mask = bases.get(n[4]);
		const owner = calibrated && n[5] ? (mask === 1 ? 2 : mask === 2 ? 3 : 0) : n[3];
		if (owner === friendly) return colours.get(n[6]);
		return owner === 2 || owner === 3 ? ENEMY_RED : "#d7d3c9";
	}
	let out = "";
	for (const n of nodes) for (const id of n.slice(7)) {
		const other = byId.get(id);
		if (!other || id === n[0]) continue;
		const key = n[0] < id ? n[0] + ":" + id : id + ":" + n[0];
		if (edges.has(key)) continue;
		edges.add(key);
		const a = at(n[1], n[2]), b = at(other[1], other[2]);
		const mid = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2].join(" ");
		out += `<path class="mk-zip" stroke="${stroke(n)}" d="M${a.join(" ")}L${mid}"/><path class="mk-zip" stroke="${stroke(other)}" d="M${mid}L${b.join(" ")}"/>`;
	}
	return out;
}

/// Shows the part of the drawing (1000×1000, the whole minimap square) that is the map itself.
function cropMap(x, y, w, h) {
	mapCrop = [x, y, w, h];
	const view = mapTeam === 3 ? [1000 - x - w, 1000 - y - h, w, h] : mapCrop;
	$("#mapMarks").setAttribute("viewBox", view.map(v => +v.toFixed(1)).join(" "));
	$("#liveMapBox").style.setProperty("--map-aspect", (w / h).toFixed(4));
}

function cancelFloor() {
	if (!pendingFloor) return;
	pendingFloor.onload = pendingFloor.onerror = null;
	pendingFloor.removeAttribute("src");
	pendingFloor = floorFor = null;
}

/// The minimap the way the game shows it: streets dark, buildings (the holes inside the map, as
/// opposed to the outside, found by filling in from the edges) a lighter grey. The picture is cut
/// to the map, and the markers' drawing with it, so the map fills its box.
function paintFloor(map) {
	if (!watchingMap || floorFor === map) return;
	cancelFloor();
	floorFor = map;
	const canvas = $("#mapFloor"), c = canvas.getContext("2d");
	c.clearRect(0, 0, canvas.width, canvas.height);
	cropMap(0, 0, 1000, 1000);
	if (!MAPS[map]) return;
	const im = pendingFloor = new Image();
	im.onerror = () => { pendingFloor = null; };
	im.onload = () => {
		if (pendingFloor !== im || !watchingMap) return;
		pendingFloor = null;
		const w = canvas.width = canvas.height = im.width;
		c.drawImage(im, 0, 0);
		const d = c.getImageData(0, 0, w, w), px = d.data;
		const outside = new Uint8Array(w * w), stack = [];
		const open = i => px[i * 4 + 3] < 128;
		for (let k = 0; k < w; k++) stack.push(k, (w - 1) * w + k, k * w, k * w + w - 1);
		while (stack.length) {
			const i = stack.pop();
			if (outside[i] || !open(i)) continue;
			outside[i] = 1;
			const x = i % w, y = (i - x) / w;
			if (x > 0) stack.push(i - 1);
			if (x < w - 1) stack.push(i + 1);
			if (y > 0) stack.push(i - w);
			if (y < w - 1) stack.push(i + w);
		}
		let left = w, top = w, right = 0, bottom = 0;
		for (let i = 0; i < w * w; i++) {
			const o = i * 4;
			if (outside[i]) { px[o + 3] = 0; continue; }
			const street = !open(i), x = i % w, y = (i - x) / w;
			px[o] = street ? 30 : 76; px[o + 1] = street ? 32 : 80; px[o + 2] = street ? 36 : 86; px[o + 3] = 255;
			if (x < left) left = x;
			if (x > right) right = x;
			if (y < top) top = y;
			if (y > bottom) bottom = y;
		}
		if (right < left || floorFor !== map) return;
		// Room around the map for the markers on its edge (the box clips: the bases' launch ropes run off the map).
		const pad = Math.round(w * 0.025);
		left = Math.max(0, left - pad); top = Math.max(0, top - pad);
		right = Math.min(w - 1, right + pad); bottom = Math.min(w - 1, bottom + pad);
		canvas.width = right - left + 1;
		canvas.height = bottom - top + 1;
		c.putImageData(d, -left, -top);
		const k = 1000 / w;
		cropMap(left * k, top * k, canvas.width * k, canvas.height * k);
	};
	im.src = `game-image/${MAPS[map].image}`;
}

/// Older plugins send individual creeps without camp tiers. Neutral creeps stand in camps of a few: one marker per camp (creeps within 700 units).
function campsOf(creeps) {
	const camps = [];
	for (const [x, y] of creeps) {
		const c = camps.find(c => Math.hypot(c.x - x, c.y - y) < 700);
		if (c) { c.x = (c.x * c.n + x) / (c.n + 1); c.y = (c.y * c.n + y) / (c.n + 1); c.n++; }
		else camps.push({ x, y, n: 1 });
	}
	return camps;
}

// Building icons: the game's frame and a fill that empties from the top with the building's health.
// The fill covers only part of its image: its top and bottom, and the frame's bottom, as shares of the image.
const OBJ_ICON = {
	guardian: ["boss_health_psd", "boss_health_fill_psd", 90, 0.281, 0.719, 0.719],
	base: ["boss_health_psd", "boss_health_fill_psd", 34, 0.281, 0.719, 0.719],
	walker: ["boss_health_t2_psd", "boss_health_fill_t2_psd", 140, 0.281, 0.719, 0.719],
	patron: ["boss_health_final_psd", "boss_health_final_fill_psd", 84, 0.133, 0.492, 0.547],
	// The Patron's second phase: a diamond in the middle of a bigger image.
	patron2: ["boss_health_final_stage2_psd", "boss_health_final_stage2_fill_psd", 130, 0.383, 0.617, 0.648],
};

/// The Patron's two health phases as the game's HUD bar shows them: phase 1 on the right empties
/// first, phase 2 on the left waits dimmed until then; a spent phase 1 stays as a dark segment.
function patronBar(o, x, y) {
	const w = 54, h = 9, gap = 4, left = x - w - gap / 2, right = x + gap / 2;
	const rgb = `rgb(${(TEAM_RGB[o.team] || [221, 212, 185]).join(",")})`;
	const seg = (sx, share, dim) => `<rect class="mk-pbar-bg" x="${sx}" y="${y}" width="${w}" height="${h}" rx="2"/>`
		+ (share > 0 ? `<rect x="${sx}" y="${y}" width="${(w * share).toFixed(1)}" height="${h}" rx="2" fill="${rgb}" opacity="${dim ? 0.45 : 1}"/>` : "");
	const phase = o.phase ?? 1;
	return phase === 1 ? seg(left, 1, true) + seg(right, o.hp, false)
		: phase === 2 ? seg(left, o.hp, false) + seg(right, 0, false)
		: seg(left, 1, true) + seg(right, 0, false);
}

// The map's layers. Lanes, camps and buildings are redrawn only when they change; troopers and
// heroes stay the same elements from one state to the next and glide to where they are now
// (CSS transitions over --step, about the time between states).
const mapLayerHtml = {};
function setLayer(sel, html) {
	if (mapLayerHtml[sel] === html) return;
	mapLayerHtml[sel] = html;
	$(sel).innerHTML = html;
}

const SVG_NS = "http://www.w3.org/2000/svg";
// Further than this between two states (in the 1000-wide drawing) is a respawn or a teleport: no glide.
const MAP_JUMP = 120;

/// Moves a marker; it glides unless it is new or jumped.
function moveMarker(el, x, y, jump) {
	el.style.transition = jump ? "none" : "";
	el.style.transform = `translate(${x}px, ${y}px)`;
	if (jump) {
		el.getBoundingClientRect();
		el.style.transition = "";
	}
}

const trooperEls = new Map();
function placeTroopers(list, at) {
	const layer = $("#mkTroopers"), seen = new Set();
	list.forEach((t, i) => {
		// [team, x, y, entity] (the entity index keeps a trooper's marker; older plugins send no index).
		const [team, tx, ty, id] = t;
		const key = id ?? `n${i}`;
		const [x, y] = at(tx, ty);
		let m = trooperEls.get(key);
		const fresh = !m;
		if (fresh) {
			m = { el: document.createElementNS(SVG_NS, "circle") };
			m.el.setAttribute("r", "5");
			trooperEls.set(key, m);
			layer.append(m.el);
		}
		m.el.setAttribute("class", `mk-trooper mk-glide ${team === 2 ? "amber" : "sapphire"}`);
		moveMarker(m.el, x, y, fresh || id == null || Math.hypot(x - m.x, y - m.y) > MAP_JUMP);
		m.x = x; m.y = y;
		seen.add(key);
	});
	for (const [key, m] of trooperEls) if (!seen.has(key)) { m.el.remove(); trooperEls.delete(key); }
}

/// Heroes together (two per lane in 6v6, a fight) would hide each other: markers that overlap move
/// apart, about where they stand, just enough that every portrait shows.
function spreadMarkers(list) {
	for (let pass = 0; pass < 12; pass++) {
		let moved = false;
		for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) {
			const a = list[i], b = list[j];
			let dx = b.x - a.x, dy = b.y - a.y, d = Math.hypot(dx, dy);
			// The health rings just touch.
			const need = a.r + b.r + 10;
			if (d >= need) continue;
			if (d < 0.5) {
				// Exactly together: apart in a direction that stays the same for this pair.
				const t = a.p.slot * 2.39996 + b.p.slot;
				dx = Math.cos(t); dy = Math.sin(t); d = 1;
			}
			const push = (need - d) / 2 / d;
			a.x -= dx * push; a.y -= dy * push;
			b.x += dx * push; b.y += dy * push;
			moved = true;
		}
		if (!moved) break;
	}
}

const HERO_R = 22, FOCUS_R = 32;
const heroEls = new Map();
function placeHeroes(at) {
	const layer = $("#mkHeroes"), seen = new Set();
	const shown = live.players.filter(p => p.x != null && p.team !== "none").map(p => {
		const [x, y] = at(p.x, p.y);
		return { p, x, y, r: focusSlot === p.slot ? FOCUS_R : HERO_R };
	});
	spreadMarkers(shown);
	for (const { p, x, y, r } of shown) {
		let h = heroEls.get(p.slot);
		const fresh = !h;
		if (fresh) {
			h = { el: document.createElementNS(SVG_NS, "g") };
			h.el.dataset.slot = p.slot;
			heroEls.set(p.slot, h);
			layer.append(h.el);
		}
		const look = `${p.team} ${p.heroId} ${r}`;
		if (h.look !== look) {
			h.look = look;
			const pic = p.heroId && window.ChaosGameImages[p.heroId] ? `<image href="game-image/${window.ChaosGameImages[p.heroId]}" x="${-r + 3}" y="${-r + 3}" width="${2 * r - 6}" height="${2 * r - 6}" clip-path="url(#mk-clip-${p.slot})"/>` : "";
			h.el.innerHTML = `<path class="arrow mk-glide" d="M${r + 3} -7L${r + 13} 0L${r + 3} 7Z"/>`
				+ `<clipPath id="mk-clip-${p.slot}"><circle r="${r - 3}"/></clipPath><circle class="ring" r="${r}"/>${pic}`
				+ `<circle class="hparc mk-glide" r="${r + 4}" transform="rotate(-90)"/>`;
			h.r = r;
		}
		h.el.setAttribute("class", `mk-hero mk-glide ${p.team} ${focusSlot === p.slot ? "focus" : ""}`);
		const jump = fresh || Math.hypot(x - h.x, y - h.y) > MAP_JUMP;
		moveMarker(h.el, x, y, jump);
		h.x = x; h.y = y;
		const arrow = h.el.querySelector(".arrow");
		arrow.style.display = p.yaw == null ? "none" : "";
		if (p.yaw != null) {
			// Turn the short way round: keep the angle continuous instead of wrapping at ±180°.
			const want = -p.yaw + (mapTeam === 3 ? 180 : 0);
			h.angle = h.angle == null || jump ? want : h.angle + ((want - h.angle) % 360 + 540) % 360 - 180;
			arrow.style.transition = jump ? "none" : "";
			arrow.style.transform = `rotate(${h.angle}deg)`;
		}
		h.el.querySelector(".hparc").style.strokeDasharray = `${(2 * Math.PI * (h.r + 4) * (p.hp ?? 1)).toFixed(1)} 999`;
		seen.add(p.slot);
	}
	for (const [slot, h] of heroEls) if (!seen.has(slot)) { h.el.remove(); heroEls.delete(slot); }
	// Stacked by slot, so heroes passing each other keep their order, and the one pointed at on top.
	// Moving an element restarts its glide, so only when that order changed.
	const order = [...heroEls.keys()].sort((a, b) => (a === focusSlot) - (b === focusSlot) || a - b).map(slot => heroEls.get(slot).el);
	if (order.some((el, i) => layer.children[i] !== el)) order.forEach(el => layer.append(el));
}

function clearMovingMarkers() {
	heroEls.clear();
	trooperEls.clear();
	$("#mkHeroes").replaceChildren();
	$("#mkTroopers").replaceChildren();
}

function drawMap() {
	if (!watchingMap || !live || live.map === "dl_hideout") return;
	// Flip the world coordinates and the floor together. Keep portraits and icons upright.
	const [a, b, c, d] = live.bounds || DEFAULT_BOUNDS;
	const [x0, y0, x1, y1] = mapTeam === 3 ? [c, d, a, b] : [a, b, c, d];
	const at = (x, y) => [+((x - x0) / (x1 - x0) * 1000).toFixed(1), +((y1 - y) / (y1 - y0) * 1000).toFixed(1)];
	const img = (name, x, y, size, extra = "") => `<image href="${MM}${name}.vtex_c" x="${(x - size / 2).toFixed(1)}" y="${(y - size / 2).toFixed(1)}" width="${size}" height="${size}" ${extra}/>`;
	// Team tints, the way the game washes its white icons.
	const lanes = MAPS[live.map]?.lanes || [];
	const tints = { ...TEAM_RGB };
	for (const hex of [ENEMY_RED, "#ddd4b9", ...lanes.map(l => l[0])]) {
		tints[hex.slice(1)] = hex.slice(1).match(/../g).map(v => parseInt(v, 16));
	}
	let out = `<defs>${Object.entries(tints).map(([t, [r, g, b]]) => `<filter id="tint-${t}"><feColorMatrix type="matrix" values="${r / 255} 0 0 0 0 0 ${g / 255} 0 0 0 0 0 ${b / 255} 0 0 0 0 0 1 0"/></filter>`).join("")}</defs>`;
	for (const [colour, pts] of lanes) {
		const d = pts.map(([x, y], i) => `${i ? "L" : "M"}${at(x, y).join(" ")}`).join("");
		out += `<path class="mk-lane" d="${d}" stroke="${colour}"/>`;
	}
	out += drawZiplines(live.zipNodes || [], lanes, at, mapTeam);
	if (live.mapMarkers) {
		for (const m of live.mapMarkers) {
			if (m.team !== mapTeam || !Object.hasOwn(CAMP_ICON, m.kind)) continue;
			const [x, y] = at(m.x, m.y);
			out += img(CAMP_ICON[m.kind], x, y, m.kind === "shop" ? 56 : 48);
		}
	} else {
		for (const c of campsOf(live.camps || [])) {
			const [x, y] = at(c.x, c.y);
			out += img("npc_marker_neutral_psd", x, y, 46);
		}
	}
	for (const [vx, vy] of live.eventVaults || []) {
		const [x, y] = at(vx, vy);
		out += `<g><title>${tx("迷失者狂欢 · 迷失者抉择")}</title>${img(CAMP_ICON.vault, x, y, 62)}</g>`;
	}
	setLayer("#mkBase", out);
	out = "";
	(live.objectives || []).forEach((o, i) => {
		const [x, y] = at(o.x, o.y);
		if (o.kind === "midboss") {
			out += img("super_neutral_marker_psd", x, y, 78, `class="mk-boss" opacity="${(0.45 + 0.55 * o.hp).toFixed(2)}"`);
			return;
		}
		if (o.kind === "sentry") {
			out += `<circle class="mk-sentry ${o.team}" cx="${x}" cy="${y}" r="5"/>`;
			return;
		}
		const patron = o.kind === "patron";
		const [frame, fill, size, fillTop, fillBottom, frameBottom] = OBJ_ICON[patron && o.phase === 2 ? "patron2" : o.kind] || OBJ_ICON.guardian;
		// The Patron's icon fills with the phase it is in (full while it transforms); the bar under it shows both.
		const share = patron && o.phase === 0 ? 1 : o.hp;
		if (patron) out += patronBar(o, x, y + size * (frameBottom - 0.5) + 8);
		const fillHeight = size * (fillBottom - fillTop) * share;
		const top = y + size * (fillBottom - 0.5) - fillHeight;
		const team = o.team === "amber" ? 2 : o.team === "sapphire" ? 3 : 0;
		const colour = team === mapTeam ? laneColour(o.x, o.y, lanes) : ENEMY_RED;
		const tint = team && ["guardian", "walker"].includes(o.kind) ? colour.slice(1) : o.team;
		out += `<g filter="url(#tint-${tint})"><clipPath id="hp-${i}"><rect x="${x - size / 2}" y="${top.toFixed(1)}" width="${size}" height="${fillHeight.toFixed(1)}"/></clipPath>`
			+ img(frame, x, y, size) + img(fill, x, y, size, `clip-path="url(#hp-${i})"`) + `</g>`;
	});
	setLayer("#mkObjs", out);
	placeTroopers(live.troopers || [], at);
	placeHeroes(at);
}

// The hero's official Chinese name (the plugin sends the English one).
const heroLabel = p => (p.heroId && window.ChaosHeroes.find(h => h[0] === p.heroId)?.[1]) || p.hero || tx("选择英雄中");
const souls = n => n >= 1000 ? `${(n / 1000).toFixed(1)}k` : String(n ?? 0);
/// A player's row in the scoreboard: what stays the same from one state to the next. fillPlayerRow puts
/// in the rest, so the row stays the same element and its health bar can glide.
function playerRow(p) {
	const dead = p.alive === false;
	const status = live.room?.phase === "practice" && !p.bot && p.participant ? (p.ready ? tx("已准备") : tx("未准备")) : "";
	const pic = (p.heroId && gameImg(p.heroId, "hero-pic")) || `<span class="hero-pic"></span>`;
	return `<div class="p-row ${p.team} ${dead ? "dead" : ""}" data-slot="${p.slot}">
		<div class="p-por">${pic}${dead ? "<b></b>" : ""}<em hidden></em><div class="p-hp"><i></i></div></div>
		<div class="p-main">
			<div class="p-name"><b title="${esc(p.name)}">${esc(p.name)}</b>${p.bot ? "<small>BOT</small>" : ""}</div>
			<div class="p-hero">${esc(heroLabel(p))}</div>
		</div>
		${live.room?.phase === "practice" ? `<span class="p-ready${p.ready ? " is-ready" : ""}">${p.ready ? icon("check") : ""}${status || "—"}</span>` : '<span class="p-kda"></span><span class="p-souls"></span>'}
		<span class="p-act"><button class="btn xs icon" data-player="${p.slot}" data-act="team" title="${tx("换到另一队")}" aria-label="${tx`将${esc(p.name)}换到另一队`}">${icon("swap")}</button><button class="btn xs icon" data-player="${p.slot}" data-act="kick" title="${tx("踢出")}" aria-label="${tx`踢出${esc(p.name)}`}">${icon("x")}</button></span>
	</div>`;
}

const setText = (el, t) => { if (el.textContent !== t) el.textContent = t; };

function fillPlayerRow(el, p) {
	const dead = p.alive === false;
	const respawn = el.querySelector(".p-por > b");
	if (respawn) setText(respawn, p.respawn != null ? String(p.respawn) : "");
	const level = el.querySelector(".p-por > em");
	setText(level, p.level ? String(p.level) : "");
	level.hidden = !p.level;
	el.querySelector(".p-hp i").style.width = `${dead ? 0 : (p.hp ?? 1) * 100}%`;
	if (live.room?.phase !== "practice") {
		setText(el.querySelector(".p-kda"), `${p.kills ?? 0}/${p.deaths ?? 0}/${p.assists ?? 0}`);
		setText(el.querySelector(".p-souls"), souls(p.souls));
	}
	el.classList.toggle("focus", focusSlot === p.slot);
}

/// Makes box hold one element per item, in order. An element is rebuilt only when its shape (HTML)
/// changes; fill then updates what is inside it.
function syncKeyed(box, items) {
	const old = new Map([...box.children].map(el => [el.dataset.key, el]));
	let next = box.firstChild;
	for (const { key, shape, fill } of items) {
		let el = old.get(key);
		old.delete(key);
		if (!el || el._shape !== shape) {
			const t = document.createElement("template");
			t.innerHTML = shape.trim();
			const made = t.content.firstElementChild;
			made.dataset.key = key;
			made._shape = shape;
			if (el) {
				// The new element takes the old one's place, also as the next one in order.
				if (next === el) next = made;
				el.replaceWith(made);
			}
			el = made;
		}
		if (el !== next) box.insertBefore(el, next);
		next = el.nextSibling;
		fill?.(el);
	}
	for (const el of old.values()) el.remove();
}

/// Kills and souls of both teams: the score, and who has more souls by how much.
function renderScore(amber, sapphire) {
	const box = $("#liveScore");
	if (!box.firstChild) {
		box.innerHTML = `<div class="score-top"><b class="amber">${gameImg("patron_amber")}${TEAM_NAME.amber}</b><span class="k amber"></span><i>:</i><span class="k sapphire"></span><b class="sapphire">${TEAM_NAME.sapphire}${gameImg("patron_sapphire")}</b></div>`
			+ `<div class="score-bar"><i class="amber"></i><i class="sapphire"></i></div><div class="score-souls"><span></span><em></em><span></span></div>`;
	}
	const kills = list => list.reduce((t, p) => t + (p.kills || 0), 0), total = list => list.reduce((t, p) => t + (p.souls || 0), 0);
	const [ka, ks] = box.querySelectorAll(".k");
	setText(ka, String(kills(amber)));
	setText(ks, String(kills(sapphire)));
	const sa = total(amber), ss = total(sapphire), lead = sa - ss;
	const [ba, bs] = box.querySelectorAll(".score-bar i");
	ba.style.flexGrow = sa || 1;
	bs.style.flexGrow = ss || 1;
	const [la, mid, ls] = box.querySelector(".score-souls").children;
	setText(la, tx`${souls(sa)} 魂`);
	setText(ls, tx`${souls(ss)} 魂`);
	setText(mid, lead ? tx`${TEAM_NAME[lead > 0 ? "amber" : "sapphire"]}领先 ${souls(Math.abs(lead))}` : tx("魂持平"));
}

/// The scoreboard: the score, then each team's players (by slot: rows stay put while the numbers change).
function renderTeams() {
	const teams = { amber: [], sapphire: [] };
	for (const p of live.players) teams[p.team]?.push(p);
	const waiting = live.room?.phase === "practice";
	const pending = $("#pendingPlayers");
	$("#liveScore").hidden = waiting;
	pending.hidden = !waiting;
	if (waiting) {
		const people = live.players.filter(p => !p.bot && p.participant);
		const missing = people.filter(p => !p.ready).map(p => p.name);
		if (live.room.joining) missing.push(tx`${live.room.joining} 人正在加入`);
		const label = missing.length ? tx("未准备") : people.length ? tx("全员已准备") : tx("等待玩家加入");
		setText($("b", pending), label);
		const names = $("span", pending);
		setText(names, missing.join(tx("、")));
		names.title = names.textContent;
	} else renderScore(teams.amber, teams.sapphire);
	for (const [side, el] of [["amber", $("#teamAmber")], ["sapphire", $("#teamSapphire")]]) {
		const list = teams[side].sort((a, b) => a.slot - b.slot);
		syncKeyed(el, [
			{ key: "head", shape: `<div class="team-head"><b>${TEAM_NAME[side]} · ${list.length}</b>${waiting ? `<span class="ready-head">${tx("准备状态")}</span>` : `<span>${tx("杀 / 死 / 助")}</span><span>${tx("魂")}</span>`}</div>` },
			...(list.length
				? list.map(p => ({ key: `p${p.slot}`, shape: playerRow(p), fill: c => fillPlayerRow(c, p) }))
				: [{ key: "none", shape: `<div class="team-none">${tx("还没有玩家")}</div>` }]),
		]);
	}
	const rest = live.players.filter(p => p.team === "none");
	const html = rest.length ? tx`未分队：${rest.map(p => `<span>${esc(p.name)}<button class="btn xs icon ghost" data-player="${p.slot}" data-act="kick" title="${tx("踢出")}" aria-label="${tx`踢出${esc(p.name)}`}">${icon("x")}</button></span>`).join("")}` : "";
	if ($("#unassigned")._html !== html) $("#unassigned").innerHTML = $("#unassigned")._html = html;
}

function renderLive() {
	$("#liveEmpty").hidden = !!live;
	$("#liveBody").hidden = !live;
	if (!live) {
		$("#liveEmptyTitle").textContent = ["stopped", "failed"].includes(serverState) ? tx("还没有开服") : serverUp ? tx("正在获取对局信息…") : STATES[serverState]?.[0] || tx("等待对局");
		return;
	}
	$("#page-live").style.setProperty("--step", `${Math.round(liveStep * 1.2)}ms`);
	const m = modeById(live.mode);
	const title = $("#liveMode");
	setText(title, m ? m.title : live.mode);
	title.title = title.textContent;
	const hideout = live.map === "dl_hideout";
	if (hideout && !live.room) live.room = { phase: "practice", joining: 0 };
	$("#liveBody").classList.toggle("in-hideout", hideout);
	$("#liveMapBox").hidden = $("#matchBots").hidden = hideout;
	if (hideout) $("#matchBots").open = false;
	setText($("#liveMap"), mapLabel(live.map));
	const bots = live.players.filter(p => p.bot).length;
	setText($("#liveCount"), tx`${live.players.length - bots} 人${bots ? tx` + ${bots} 机器人` : ""}`);
	$("#nextEvent").hidden = !!live.room || !!live.idle;
	const pause = $("#pauseMatch");
	const cmd = live.paused ? "chaos_unpause" : "chaos_pause";
	if (pause.dataset.matchCmd !== cmd) {
		pause.dataset.matchCmd = cmd;
		pause.title = live.paused ? tx("继续对局") : tx("暂停对局");
		pause.innerHTML = live.paused ? icon("play") + tx("继续") : icon("pause") + tx("暂停");
	}
	$(".live-bonus").hidden = !live.bonus.length;
	syncKeyed($("#bonusList"), live.bonus.map(b => {
		const event = EVENTS[b.id] || { title: b.id, cat: "ability" };
		return { key: b.id, shape: `<li class="cat-${event.cat}"><b>${esc(event.title)}</b> <span></span></li>` };
	}));
	renderTeams();
	if (hideout) cancelFloor();
	else { paintFloor(live.map); drawMap(); }
	tickLive();
}

/// Clocks between state lines, and whether the server has gone idle (it sleeps with nobody on it).
function tickLive() {
	if (!live) return;
	$("#liveUptime").textContent = fmtTime(live.uptime);
	const m = modeById(live.mode), ev = live.event, room = live.room;
	if (room) {
		const people = live.players.filter(p => !p.bot && p.participant);
		const ready = people.filter(p => p.ready).length;
		const total = people.length + (room.joining || 0);
		let label = tx("等待阶段 · 输入 .r 准备"), name = room.starting ? tx("全员已准备，即将前往中城") : tx`${ready} / ${total} 已准备`;
		let progress = total ? ready / total : 0;
		if (room.phase === "loading") {
			label = tx("等待加载");
			name = tx`${room.loaded} / ${room.total} 已加载`;
			progress = room.total ? room.loaded / room.total : 0;
		} else if (room.phase === "results") {
			label = tx("对局结束");
			name = tx`${room.left} 秒后返回藏身处`;
			progress = room.left / Math.max(1, room.total);
		} else if (room.phase === "warmup") {
			label = tx("热身 · 可换英雄");
			name = tx`${fmtTime(room.left)} 后开始`;
			progress = room.left / Math.max(1, m?.match?.warmup || 25);
		}
		$("#nowLabel").textContent = label;
		$("#nowTitle").textContent = name;
		$("#nowTitle").className = "now-title";
		$("#nowBar").style.width = `${Math.min(100, progress * 100)}%`;
	} else if (ev) {
		const e = EVENTS[ev.id] || { title: ev.id, cat: "ability" };
		$("#nowLabel").textContent = ev.total > 0 ? `${live.paused ? tx("已暂停") : tx("当前事件")} · ${fmtTime(ev.left)}` : tx("当前事件");
		$("#nowTitle").textContent = e.title;
		$("#nowTitle").className = `now-title cat-${e.cat}`;
		$("#nowBar").style.width = ev.total > 0 ? `${Math.min(100, 100 * ev.left / ev.total)}%` : "0";
	} else {
		$("#nowLabel").textContent = live.next != null ? tx`首次触发 · ${fmtTime(live.next)}` : live.idle ? tx("等待加入") : tx("对局进行中");
		$("#nowTitle").textContent = m && !m.random.on ? (isBrawl(m) ? tx("街头乱斗") : tx("标准模式")) : tx("等待随机事件");
		$("#nowTitle").className = "now-title";
		const total = live.nextTotal || m?.random.first;
		$("#nowBar").style.width = live.next != null && total ? `${Math.min(100, 100 * live.next / total)}%` : "0";
	}
	if (live.paused && !(ev?.total > 0 && !room)) $("#nowLabel").textContent = tx("已暂停");
	$("#nowBar").parentElement.hidden = !room && !(ev?.total > 0) && live.next == null;
	$$("#bonusList li span").forEach((s, i) => setText(s, fmtTime(live.bonus[i].left)));
	const stale = Date.now() - liveAt > 5000;
	$("#mapIdle").hidden = !(live.idle || stale);
	setText($("#mapIdle"), stale ? tx("等待对局数据更新") : tx("等待玩家加入"));
}

setInterval(() => {
	if (!watchingMap || !live) return;
	live.uptime++;
	// New plugins supply the match-clock values. Only interpolate legacy and mock feeds.
	if (live.paused == null) {
		if (live.event && --live.event.left <= 0) live.event = null;
		if (live.next != null && live.next > 0) live.next--;
		for (const b of live.bonus) b.left = Math.max(0, b.left - 1);
	}
	tickLive();
}, 1000);

$("#page-live").addEventListener("mouseover", e => {
	const slot = e.target.closest("[data-slot]")?.dataset.slot;
	const next = slot == null ? null : +slot;
	if (next !== focusSlot && live) {
		focusSlot = next;
		drawMap();
		$$(".p-row").forEach(r => r.classList.toggle("focus", +r.dataset.slot === focusSlot));
	}
});
$("#page-live").addEventListener("click", async e => {
	const b = e.target.closest("[data-act]");
	if (b && live) {
		const p = live.players.find(x => x.slot == b.dataset.player);
		if (!p) return;
		await matchAction({ type: "player", act: b.dataset.act, slot: p.slot, ticket: p.ticket },
			b.dataset.act === "kick" ? [tx("踢出玩家"), tx`把 ${p.name} 踢出服务器？`, tx("踢出"), true] : null);
		return;
	}
});
$("#mapPerspective").onclick = e => {
	const button = e.currentTarget;
	mapTeam = mapTeam === 2 ? 3 : 2;
	button.dataset.team = mapTeam;
	button.title = mapTeam === 2 ? tx("翻转地图，切换到源祖视角") : tx("翻转地图，切换到隐王视角");
	button.setAttribute("aria-label", button.title);
	$("#mapFloor").style.transform = mapTeam === 3 ? "rotate(180deg)" : "";
	cropMap(...mapCrop);
	clearMovingMarkers();
	drawMap();
};
for (const button of $$("[data-match-cmd]")) button.onclick = () => {
	const menu = button.closest("details");
	if (menu) {
		menu.open = false;
		$("summary", menu).focus();
	}
	const text = button.dataset.matchCmd;
	matchAction({ type: "command", text }, text === "bot_kick_all"
		? [tx("踢出所有机器人"), tx("两队的机器人都将离开对局。"), tx("踢出"), true] : null);
};
$("#restartMatch").onclick = () => matchAction({ type: "command", text: "chaos_restart" },
	[tx("重开地图"), tx("回到藏身处，所有人需重新输入 .r 准备。"), tx("重开")]);


// ── 高级: log, triggers ───────────────────────────────────────
const LOG_MAX = 30000, DOM_MAX = 4000;
const log = [];
const logEl = $("#log");
const PREFIX = { step: "▶ ", ok: "✔ ", warn: "! ", error: "✘ " };
function lineClass(e) {
	if (e.k !== "server") return e.k;
	if (e.t.includes("[Chaos")) return "plugin";
	return /rror|Exception|Fatal|Assert/.test(e.t) ? "error" : "server";
}
let search = "";
const shows = e => (!$("#keyOnly").checked || e.key) && (!search || e.t.toLowerCase().includes(search));
function lineEl(e) {
	const div = document.createElement("div");
	div.className = lineClass(e);
	const text = (PREFIX[e.k] || "") + e.t;
	if (search) {
		const i = text.toLowerCase().indexOf(search);
		div.innerHTML = esc(text.slice(0, i)) + "<mark>" + esc(text.slice(i, i + search.length)) + "</mark>" + esc(text.slice(i + search.length));
	} else div.textContent = text;
	return div;
}
function appendLog(entries) {
	const stick = logEl.scrollHeight - logEl.scrollTop - logEl.clientHeight < 40;
	log.push(...entries);
	if (log.length > LOG_MAX) log.splice(0, log.length - LOG_MAX);
	const frag = document.createDocumentFragment();
	for (const e of entries) if (shows(e)) frag.appendChild(lineEl(e));
	logEl.appendChild(frag);
	while (logEl.childElementCount > DOM_MAX) logEl.firstElementChild.remove();
	if (stick) logEl.scrollTop = logEl.scrollHeight;
}
function rerenderLog() {
	logEl.textContent = "";
	const frag = document.createDocumentFragment();
	for (const e of log.filter(shows).slice(-DOM_MAX)) frag.appendChild(lineEl(e));
	logEl.appendChild(frag);
	logEl.scrollTop = logEl.scrollHeight;
}
$("#keyOnly").addEventListener("change", rerenderLog);
let searchTimer;
$("#logSearch").addEventListener("input", e => {
	clearTimeout(searchTimer);
	searchTimer = setTimeout(() => { search = e.target.value.trim().toLowerCase(); rerenderLog(); }, 150);
});
$("#commandForm").addEventListener("submit", e => {
	e.preventDefault();
	const input = $("#command");
	if (!input.value.trim() || (!serverUp && serverState !== "loading")) return;
	run(input.value.trim());
	input.value = "";
});
(function buildTriggers() {
	const groups = $("#eventGroups");
	for (const [cat, meta] of Object.entries(window.ChaosCategories)) {
		const g = document.createElement("div");
		g.className = `group cat-${cat}`;
		g.innerHTML = `<div class="group-head"><b>${meta.label}</b>${meta.title}</div><div class="tilegrid"></div>`;
		for (const ev of window.ChaosEvents.filter(e => e.cat === cat)) {
			const b = document.createElement("button");
			b.className = `ev cat-${cat}`;
			b.disabled = true;
			b.innerHTML = `<b>${esc(ev.title)}</b><span>${esc(ev.desc)}</span><code>${ev.id}</code>`;
			b.addEventListener("click", () => {
				run(`chaos_next ${ev.id}`);
				b.classList.remove("fired"); void b.offsetWidth; b.classList.add("fired");
				setStatus(tx`已发送触发请求 · ${ev.title}`);
			});
			$(".tilegrid", g).appendChild(b);
		}
		groups.appendChild(g);
	}
	const pick = $("#bonusPick");
	for (const ev of window.ChaosEvents) pick.add(new Option(ev.title, ev.id));
	$("#bonusRun").addEventListener("click", () => run(`chaos_bonus ${pick.value}`));
})();
$$("[data-cmd]").forEach(b => b.addEventListener("click", () => {
	if (["status", "chaos_list", "net_connections_stats"].includes(b.dataset.cmd)) {
		$('#advTabs [data-tab="log"]').click();
		$("#logSearch").value = "";
		clearTimeout(searchTimer);
		search = "";
		rerenderLog();
	}
	run(b.dataset.cmd);
}));
$$("[data-open]").forEach(b => b.addEventListener("click", e => { e.preventDefault(); host.send({ type: "open", what: b.dataset.open }); }));

// ── 录像 ──────────────────────────────────────────────────────
let replays = null;
function syncReplays() {
	host.send({ type: "watchReplays", enabled: !document.hidden && $("#page-replays").classList.contains("active") });
}
document.addEventListener("visibilitychange", syncReplays);
const fmtSize = b => b >= 1 << 30 ? `${(b / (1 << 30)).toFixed(1)} GB` : b >= 1 << 20 ? `${(b / (1 << 20)).toFixed(1)} MB` : `${Math.max(1, Math.round(b / 1024))} KB`;
// "auto-20261120-2031-dl_midtown-名字.dem": the game's own name for a match's recording.
function replayLabel(name, modified) {
	const m = /^auto-(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})-([A-Za-z0-9_]+)-/.exec(name);
	if (m) return { when: `${m[1]}-${m[2]}-${m[3]} ${m[4]}:${m[5]}`, map: m[6] };
	const d = new Date(modified * 1000), p = n => String(n).padStart(2, "0");
	return { when: `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`, map: "" };
}
function renderReplays() {
	const r = replays;
	if (!r) return;
	$("#recordOn").checked = r.record;
	$("#replayDays").value = String(r.keepDays);
	$("#recDot").hidden = !r.recording;
	$("#recordHint").hidden = r.runningRecords == null || r.runningRecords === r.record;
	const desktop = !!window.ChaosDesktop;
	$("#replayList").innerHTML = r.list.length ? r.list.map(x => {
		const { when, map } = replayLabel(x.name, x.modified);
		const rec = x.name === r.recording;
		const len = rec ? `<span class="rec">${tx("● 录制中")}</span>` : x.seconds != null ? fmtTime(x.seconds) : `<span class="faint" title="${tx("服务器异常退出时可能没录完")}">${tx("未完成")}</span>`;
		const get = desktop
			? `<button class="btn small ghost" data-replay="reveal" title="${tx("在文件夹中显示")}">${icon("folder")}</button>`
			: `<a class="btn small ghost" href="api/replay?name=${encodeURIComponent(x.name)}" download title="${tx("下载")}">${icon("download")}</a>`;
		return `<div class="replay" data-name="${esc(x.name)}">
			<b>${esc(when)}</b><span>${esc(map)}</span><span>${len}</span><span>${fmtSize(x.size)}</span>
			<span class="acts">${get}<button class="btn small ghost" data-replay="delete" title="${tx("删除")}"${rec ? " disabled" : ""}>${icon("trash")}</button></span>
		</div>`;
	}).join("") : `<p class="hint">${tx("还没有录像。")}</p>`;
}
$("#recordOn").addEventListener("change", e => host.send({ type: "setRecord", on: e.target.checked }));
$("#replayDays").addEventListener("change", async e => {
	const days = +e.target.value, older = days && replays?.list.filter(x => x.modified < Date.now() / 1000 - days * 86400).length;
	if (older && !await confirmBox(tx("录像保留时间"), tx`改成保留 ${days} 天后，现有的 ${older} 个更早的录像会马上删除。`, tx("删除并保存"), true)) { e.target.value = String(replays.keepDays); return; }
	host.send({ type: "setReplayDays", days });
});
$("#replayList").addEventListener("click", async e => {
	const b = e.target.closest("[data-replay]");
	if (!b) return;
	const name = b.closest("[data-name]").dataset.name;
	if (b.dataset.replay === "reveal") host.send({ type: "revealReplay", name });
	else if (await confirmBox(tx("删除录像"), tx`删除 ${name}？删除后不能恢复。`, tx("删除"), true)) host.send({ type: "deleteReplay", name });
});

// ── 设置 ──────────────────────────────────────────────────────
const form = $("#serverForm");
const port = stepper($("[name=port]").parentElement);
function fillSettings(s) {
	for (const k of ["name", "deadlockDir"]) form.elements[k].defaultValue = form.elements[k].value = s[k] ?? "";
	directPort = s.port ?? 27015;
	port.set(directPort);
	setDevMode(!!s.devMode);
	fillRoom({ map: s.map || "dl_midtown", maxPlayers: s.maxPlayers ?? 12, password: s.password || "", sdr: s.sdr !== false,
		bots: { ...emptyBots(), ...s.bots }, brawlBots: { ...emptyBots(), ...s.brawlBots } });
}
form.addEventListener("submit", e => {
	e.preventDefault();
	const v = k => form.elements[k].value;
	if (/["\r\n]/.test(v("name"))) { $("#serverStatus").textContent = tx("服务器名称不能包含英文双引号或换行"); return; }
	directPort = port.get();
	setSdr(room.sdr, false);
	host.send({ type: "saveSettings", data: { name: v("name").trim(), port: directPort, deadlockDir: v("deadlockDir").trim() } });
});

const languageButton = $("#language");
if (english) {
	languageButton.textContent = "简体中文";
	languageButton.lang = "zh-CN";
}
languageButton.onclick = async () => {
	if (sideDirty && !await saveSide()) return;
	const settingsChanged = ["name", "deadlockDir"].some(k => form.elements[k].value !== form.elements[k].defaultValue)
		|| port.get() !== directPort;
	if (editorDirty || pendingSave || pendingDelete || settingsChanged) {
		showBanner(tx("请先保存或放弃修改，再切换语言。"), "accent", 5);
		return;
	}
	if (!window.ChaosLang.switchLanguage()) showBanner(tx("无法保存语言设置，请允许本站存储数据。"), "danger", 6);
};

const network = setupNetwork();

// ── Messages from the app ─────────────────────────────────────
host.on(m => {
	switch (m.type) {
		case "state": setState(m.state, hostStatus(m.detail)); break;
		case "stageMap":
			if (serverUp) setText($("#stateText"), STATES.running[0] + " · " + mapLabel(m.map));
			break;
		case "connect": setConnect(m.command); break;
		case "log": appendLog(m.entries); break;
		case "progress": case "status": setStatus(hostStatus(m.text)); break;
		case "versions": $("#versions").textContent = `v${m.app}`; break;
		case "banner": showBanner(hostStatus(m.text), m.tone, m.seconds); break;
		case "settings": fillSettings(m.data); network.setRegion(m.data.relay); break;
		case "relay": network.setRegion(m.region); break;
		case "network": network.receive(m); break;
		case "serverStatus":
			$("#serverStatus").textContent = hostStatus(m.text);
			if (m.text.startsWith("设置已保存")) {
				for (const k of ["name", "deadlockDir"]) form.elements[k].defaultValue = form.elements[k].value;
			}
			break;
		case "readiness": renderReadiness(m.items); break;
		case "replays": replays = m; renderReplays(); break;
		case "disconnected":
			if (sidePending) finishSide(tx("连接断开，快速调整已保留。"));
			if (pendingSave) saveFailed(tx("连接断开，草稿已保留。"));
			if (pendingDelete) finishDelete(tx("连接断开，请重连后核对玩法库。"));
			break;
		case "modeError":
			if (sidePending && m.request === sidePending.request) finishSide(hostStatus(m.text));
			else if (pendingDelete && m.request === pendingDelete.request) finishDelete(hostStatus(m.text));
			else if (pendingSave && m.request === pendingSave.request) saveFailed(hostStatus(m.text));
			else showBanner(hostStatus(m.text), "danger", 8);
			break;
		case "modes": {
			const previous = modeById(selectedId), edited = modeById(editId);
			modes = readModes(m);
			if (edited && !modeById(editId) && pendingDelete?.id !== editId && $("#page-modes").classList.contains("active")) {
				savedDraft = "";
				trackDraft();
				showBanner(tx("另一面板已删除此玩法，编辑内容已保留为草稿。"), "accent", 5);
			}
			if (sideDirty && !modeById(sideMode?.id)) {
				clearTimeout(sideSaveTimer);
				sideSaveTimer = null;
				if (sidePending) finishSide(tx("原玩法已删除。"));
				// Keep the unsaved values in a new, independent editor draft.
				const orphan = sideMode;
				sideDirty = false;
				updateCloseWarning();
				showPage("modes").then(() => newMode(orphan));
				showBanner(tx("原玩法已删除，快速调整已保留为副本。"), "accent", 6);
			}
			if (sidePending && m.request === sidePending.request) finishSide();
			// selected is the last mode the server started. A save reply must not
			// overwrite the host's current selection or rebuild an unrelated editor.
			if (!modeById(selectedId)) selectedId = modeById(m.selected) ? m.selected : modes[0]?.id;
			// Another open panel can also change this mode. Keep our own unflushed
			// controls intact, otherwise pick up its changes on the next launch.
			const selected = modeById(selectedId);
			if (!sideDirty && JSON.stringify(previous) !== JSON.stringify(selected) &&
				JSON.stringify(sideMode) !== JSON.stringify(selected)) sideBuiltFor = null;
			renderModeGrid();
			renderSide();
			renderModeList();
			if (pendingDelete && m.request === pendingDelete.request)
				finishDelete(modeById(pendingDelete.id) ? tx("删除失败，请重试。") : "");
			// Saves are broadcast to every panel. Only our own outstanding save
			// can navigate, and only if the user hasn't continued editing.
			if (m.edit && m.edit === pendingSave?.id && m.request === pendingSave.request && modeById(m.edit)) {
				const sent = pendingSave;
				clearTimeout(sent.timer);
				pendingSave = null;
				savedDraft = sent.value;
				trackDraft();
				if (sent.use && lastDraft === sent.value) useMode(m.edit);
			}
			break;
		}
		case "current": currentId = m.mode; currentPack = m.snapshot ? packOptions(m.snapshot) : m.pack ?? null; renderModeGrid(); renderSide(); renderModeList(); break;
		case "live": {
			if (!watchingMap || !mapVisible()) break;
			// The time between states sets how long markers glide (a little longer, so they never stop between states).
			const now = Date.now(), gap = now - liveAt;
			if (live && gap < 2000) {
				liveStep = 0.8 * liveStep + 0.2 * gap;
			}
			live = m.live;
			liveAt = now;
			renderLive();
			break;
		}
		case "confirmClose":
			confirmClose(m.running);
			break;
	}
});
async function confirmClose(running) {
	if (sideDirty && !await saveSide()) {
		if (await confirmBox(tx("快速调整未保存"), running ? tx("放弃修改并停止服务器？") : tx("放弃修改并关闭窗口？"), tx("放弃修改"), true))
			host.send({ type: "closeConfirmed" });
		return;
	}
	if (!running && !warnOnClose) return host.send({ type: "closeConfirmed" });
	const text = !running ? tx("关闭会丢失未保存的玩法。") : warnOnClose
		? tx("关闭会丢失未保存的玩法并停止服务器。") : tx("服务器正在运行，关闭窗口会同时停止服务器。");
	if (await confirmBox(tx("关闭 Chaoslock"), text, tx("关闭"), true)) host.send({ type: "closeConfirmed" });
}
setState("stopped");
host.send({ type: "ready" });
