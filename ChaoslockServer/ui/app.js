"use strict";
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

const esc = s => String(s).replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);
const run = text => host.send({ type: "command", text });
const Rules = window.ChaosRules;
const EVENTS = Object.fromEntries(window.ChaosEvents.map(e => [e.id, e]));
const icon = id => `<svg class="ic"><use href="#i-${id}"/></svg>`;
// The one chosen button of a segmented control or tabs (aria-pressed; components.css draws it).
const pressOne = (group, chosen) => $$("button", group).forEach(b => b.setAttribute("aria-pressed", b === chosen));
// A segmented control: [value, label, extra classes] each; the value goes in data-<key>.
const segmented = (key, items, current, cls = "", attrs = "") => `<div class="segmented${cls ? " " + cls : ""}"${attrs}>${items.map(([v, label, extra]) =>
	`<button type="button" data-${key}="${v}" aria-pressed="${v === current}"${extra ? ` class="${extra}"` : ""}>${label}</button>`).join("")}</div>`;
// A picture from the player's own game files (the app serves game-image/…); hidden if it can't be had.
const gameImg = (id, cls = "gimg") => window.ChaosGameImages[id]
	? `<img class="${cls}" src="game-image/${window.ChaosGameImages[id]}" alt="" onerror="this.remove()">` : "";
const fmtTime = s => { s = Math.max(0, Math.round(s)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, x = s % 60; return (h ? `${h}:${String(m).padStart(2, "0")}` : `${m}`) + `:${String(x).padStart(2, "0")}`; };

// ── Pages ─────────────────────────────────────────────────────
async function showPage(page, editSelected = false) {
	if ($("#page-" + page).classList.contains("active")) return;
	if ($("#page-modes").classList.contains("active")) {
		if (!await leaveDraft()) return;
		setDraftWarning(false);
	}
	if (page === "modes") {
		if (sideSaveTimer) saveSide();
		if (editSelected && sideMode) editMode(sideMode);
		else newMode();
	}
	$$("#nav button").forEach(b => b.dataset.page === page ? b.setAttribute("aria-current", "page") : b.removeAttribute("aria-current"));
	$$(".page").forEach(s => s.classList.toggle("active", s.id === "page-" + page));
	if (page === "live") renderLive();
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
	stopped: ["未启动", "stopped"], preparing: ["准备中…", "busy"], loading: ["加载地图中…", "busy"],
	running: ["运行中", "running"], stopping: ["停止中…", "busy"], failed: ["启动失败", "failed"],
};
const mapLabel = id => [...$("#roomMap").options].find(o => o.value === id)?.textContent || id;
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
	if (!serverUp) { setConnect(null); live = null; renderLive(); }
	else network.sync();
	renderSide();
}
$("#stopBtn").addEventListener("click", async () => {
	if (await confirmBox("停止服务器", "所有玩家会被断开，当前对局结束。", "停止", true)) host.send({ type: "stop" });
});

let invitation = "", copyTimer;
function setConnect(command) {
	invitation = command || "";
	network.sync();
	$("#connect").hidden = !invitation;
	const locked = invitation.startsWith("password ");
	$("#inviteLabel").textContent = locked ? "含房间密码" : "加入命令";
	const address = invitation.lastIndexOf("; connect ");
	$("#connectCmd").textContent = !locked ? invitation : address < 0 ? "" : invitation.slice(address + 2);
	$("#copy").disabled = !invitation;
	clearTimeout(copyTimer);
	$("#copy").innerHTML = icon("copy") + "复制邀请";
}
$("#copy").addEventListener("click", async () => {
	const text = invitation;
	if (!text) return;
	try {
		await host.send({ type: "copy", text });
		if (text !== invitation) return;
		$("#copy").innerHTML = icon("check") + "已复制";
		clearTimeout(copyTimer);
		copyTimer = setTimeout(() => $("#copy").innerHTML = icon("copy") + "复制邀请", 1600);
	} catch {
		if (text === invitation) dialog("手动复制邀请", "浏览器未能写入剪贴板，请复制下面的加入命令。", { input: text, readonly: true, ok: "完成", cancel: null });
	}
});

// ── Dialogs, banner, status line ──────────────────────────────
function dialog(title, text, { ok = "确定", cancel = "取消", input = null, readonly = false, danger = false } = {}) {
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
			if (e.key === "Escape") (cancel === null ? $("#modalOk") : $("#modalCancel")).click();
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

// ── Steppers ──────────────────────────────────────────────────
let stepperId = 0;
function stepper(el, onChange) {
	const input = $("input", el), [down, up] = $$("button", el);
	// Without an explicit target the label activates the minus button.
	const label = el.closest("label");
	if (label) {
		input.id ||= "stepper-" + ++stepperId;
		label.htmlFor = input.id;
	}
	const name = input.getAttribute("aria-label") || label?.querySelector("span")?.textContent || "";
	if (name) input.setAttribute("aria-label", name);
	down.setAttribute("aria-label", "减少" + name);
	up.setAttribute("aria-label", "增加" + name);
	const min = +el.dataset.min, max = +el.dataset.max, step = +(el.dataset.step || 1), dec = +(el.dataset.decimals || 0);
	const set = v => { input.value = Math.min(max, Math.max(min, Math.round(v / step) * step)).toFixed(dec); onChange && onChange(+input.value); };
	down.addEventListener("click", () => set(+input.value - step));
	up.addEventListener("click", () => set(+input.value + step));
	input.addEventListener("change", () => set(+input.value || min));
	if (el.classList.contains("time")) {
		input.title = "滚轮或 ↑ ↓ 调整时间，按住 Shift 加快";
		const adjust = (direction, fast) => {
			const value = Number.isFinite(+input.value) && input.value !== "" ? +input.value : min;
			set(value + direction * step * (fast ? 5 : 1));
		};
		// Limit capture to the number itself. Accumulate small touchpad movements.
		let distance = 0, last = 0;
		input.addEventListener("wheel", e => {
			if (input.disabled || e.ctrlKey || e.metaKey || e.altKey) return;
			const delta = e.deltaY || (e.shiftKey ? e.deltaX : 0);
			if (!delta) return;
			e.preventDefault();
			if (e.timeStamp - last > 250 || delta * distance < 0) distance = 0;
			last = e.timeStamp;
			distance += e.deltaMode ? Math.sign(delta) * 50 : delta;
			if (Math.abs(distance) < 50) return;
			adjust(-Math.sign(distance), e.shiftKey);
			distance = 0;
		}, { passive: false });
		input.addEventListener("keydown", e => {
			if (e.key !== "ArrowUp" && e.key !== "ArrowDown") return;
			e.preventDefault();
			adjust(e.key === "ArrowUp" ? 1 : -1, e.shiftKey);
		});
	}
	return { get: () => +input.value, set: v => { input.value = (+v).toFixed(dec); }, disable: d => { input.disabled = down.disabled = up.disabled = d; } };
}
const stepperHtml = (min, max, step = 1, decimals = 0, cls = "") =>
	`<span class="stepper ${cls}" data-min="${min}" data-max="${max}" data-step="${step}" data-decimals="${decimals}"><button type="button">−</button><input inputmode="decimal"><button type="button">+</button></span>`;

const timeInput = (min, max, step, decimals = 0, cls = "") =>
	stepperHtml(min, max, step, decimals, "time " + cls);

// ── Modes ─────────────────────────────────────────────────────
let modes = [], selectedId = null, currentId = null, editId = null;
const modeById = id => modes.find(m => m.id === id);
const conflictsOf = id => [...new Set(window.ChaosConflicts.filter(g => g.includes(id)).flat())].filter(x => x !== id);
const heroName = id => { const h = window.ChaosHeroes.find(x => x[0] === id); return h ? `${h[1]}（${h[2]}）` : id; };
const heroZh = id => window.ChaosHeroes.find(x => x[0] === id)?.[1] || id;
const abilityName = id => window.ChaosAbilities[id]?.[0] || id;
// An ability's icon from the player's game files, with its name under it.
const abilityImg = id => window.ChaosAbilities[id] ? `<img class="ab" src="game-image/${window.ChaosAbilities[id][1]}" alt="" onerror="this.remove()">` : `<span class="ab"></span>`;
// hero_copy's ability in slot i: that slot's hero, else everyone's hero; null while that's random.
const copySlot = (p, i) => { const h = p.slots?.[i] || p.hero; return h ? window.ChaosHeroKits[h]?.[i] : null; };
// An event's one-liner, with the mode's settings for it filled in.
function ruleDesc(id, params) {
	const p = params?.[id] || window.ChaosRuleParams[id];
	switch (id) {
		case "lash_kit": return `满级 Lash 技能组，除大招外冷却 ${p.cooldown} 秒`;
		case "plants_zombies": return `一队僵尸（技能冷却 ${p.zombie} 秒），一队植物（迷你炮台 ${p.turret} 秒、灵体墙 ${p.wall} 秒）`;
		case "hero_copy":
			if (p.slots?.some(Boolean)) return `所有人用自选的技能组：${[0, 1, 2, 3].map(i => copySlot(p, i) ? abilityName(copySlot(p, i)) : "随机").join("、")}`;
			return p.hero ? `所有人用${heroName(p.hero)}的技能组` : "所有人用同一位随机英雄的技能组";
		case "stealth": return `暗影突袭 · 无显隐距离，攻击后 ${p.reveal} 秒重新隐身`;
		case "melee_fists": {
			const lock = [p.silence && "沉默", p.disarm && "缴械"].filter(Boolean).join("和");
			return `物品换成 ${p.items.length} 件${p.enhanced ? "加强版" : ""}近战装备${lock ? `，同时被${lock}` : ""}`;
		}
		default: return EVENTS[id].desc;
	}
}
// Every mode carries every rule's settings; ones saved before a setting existed get its default.
function withParams(m) {
	// Old saves can predate an event. Don't inherit another lobby's weights.
	for (const e of window.ChaosEvents) m.random.pool[e.id] ??= { enabled: false, weight: 10 };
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
function poolBlock(m, id) {
	if (m.rules.includes(id)) return "已是整局规则";
	return conflictsOf(id).some(x => m.rules.includes(x)) ? "与整局规则冲突" : null;
}
function availableEvents(m) {
	return window.ChaosEvents.filter(({ id }) => {
		const p = m.random.pool[id];
		return p?.enabled && p.weight > 0 && !poolBlock(m, id);
	});
}
function ruleSummary(m, g) {
	const ids = Rules.active(m, g), id = ids[0], p = m.params[id];
	if (!id) return g.desc;
	if (g.key === "shop") {
		const parts = ids.map(r => g.options[r] || g.toggles[r]);
		if (m.rules.includes("melee_fists")) parts.push("近战套装期间不能买卖");
		return parts.join(" · ");
	}
	switch (id) {
		case "hero_copy": {
			const base = p.hero ? heroZh(p.hero) : Rules.partialKit(p) ? "保留原技能" : "随机英雄";
			const swaps = p.slots.flatMap((h, i) => h ? [`${i === 3 ? "大招" : i + 1 + " 技能"}换成${abilityName(copySlot(p, i)) || heroZh(h)}`] : []);
			const kit = swaps.length > 2 ? p.slots.map((_, i) => abilityName(copySlot(p, i)) || "保留原技能").join("、")
				: [base, ...swaps].join("，");
			const cap = p.cooldown > 0 && !m.rules.includes("no_cooldown") && `小技能冷却 ≤ ${p.cooldown} 秒`;
			return [`全员共用 · ${kit}`, [p.maxLevel && "满级", cap].filter(Boolean).join(" · ")].filter(Boolean).join("\n");
		}
		case "plants_zombies": {
			if (!p.teams) return ruleDesc(id, m.params);
			const teams = p.teams.map((t, i) => {
				const team = (p.swap ? ["甲队", "乙队"] : ["隐王", "源母"])[i];
				const skills = t.slots.flatMap((h, k) => {
					if (!h) return [];
					const name = abilityName(window.ChaosHeroKits[h]?.[k]) || heroZh(h);
					const cap = t.cooldowns[k] && !m.rules.includes("no_cooldown");
					return [cap ? `${name}（≤ ${t.cooldowns[k]} 秒）` : name];
				});
				return [team, skills.join("、") || "保留原技能", skills.length && t.maxLevel && "满级"].filter(Boolean).join(" · ");
			});
			return [...(p.swap ? ["开局随机对调"] : []), ...teams].join("\n");
		}
		case "shrink": return `全员${p.scale > 1 ? "放大" : "缩小"}至 ${p.scale} 倍`;
		case "giants_tiny": return ["随机分队 · 整局生效", ...window.ChaosSizeSides.map(side => {
			const stats = sideStats(p, side).join(" · ");
			return `${side.name} ×${p[side.key].ModelScaleGrowth}` + (stats ? "\n" + stats : "");
		})].join("\n");
		case "stealth": return `暗影突袭 · 无显隐距离\n耐力 +3 · 生命 +350\n隐身近战吸取双抗并造成持续伤害\n显形 ${p.reveal} 秒后重新隐身`;
		case "melee_fists": return ruleDesc(id, m.params) + "，禁止买卖";
		default: return ruleDesc(id, m.params);
	}
}
function ruleName(m, g) {
	const ids = Rules.active(m, g);
	if (ids[0] === "hero_copy") {
		const p = m.params.hero_copy;
		return (p.slots.some(Boolean) ? "混搭" : p.hero ? heroZh(p.hero) : "随机") + "技能组";
	}
	if (ids[0] === "plants_zombies") return "分队技能组";
	if (ids[0] === "shrink" && m.params.shrink.scale > 1) return "全员放大";
	if (ids[0] === "giants_tiny") return EVENTS.giants_tiny.title;
	if (g.key === "shop") return ids.map(id => ({ enhanced_shop: "加强商店", corrupted_shop: "异化商店", duplicate_items: "重购", all_flex_slots: "全槽位" })[id]).join("·");
	return g.options?.[ids[0]] || g.title;
}
const effectiveItem = e => e.give || (e.active && e.modifier);
const Brawl = window.ChaosBrawl;
const isBrawl = m => m?.base === "streetBrawl";
let brawlRound = -1;
function brawlEditor(root, b, changed, compact = false) {
	root.innerHTML = `<div class="brawl-form">
		<div class="brawl-line"><b>每回合选物</b><div class="segmented small" role="group" aria-label="每回合选物轮数">${[3,4,5].map(n => `<button data-hands="${n}" aria-pressed="${b.Hands === n}">${n} 轮</button>`).join("")}</div></div>
		<label class="switch block"><input type="checkbox" data-double ${b.Picks === 2 ? "checked" : ""}><span></span><strong class="switch-label">三选二<em class="badge">实验性</em></strong></label>
		<label class="field"><span>每回合重掷</span>${stepperHtml(0,99)}</label>
		<label class="switch block"><input type="checkbox" data-unlimited ${b.UnlimitedRerolls ? "checked" : ""}><span></span>无限重掷</label>
	</div>`;
	const count = stepper($(".stepper", root), v => { b.Rerolls = v; changed(); });
	count.set(b.Rerolls);
	count.disable(b.UnlimitedRerolls);
	$$("[data-hands]", root).forEach(c => c.onclick = () => {
		b.Hands = +c.dataset.hands;
		pressOne(c.parentElement, c);
		changed();
	});
	$("[data-double]", root).onchange = e => { b.Picks = e.target.checked ? 2 : 1; changed(); };
	$("[data-unlimited]", root).onchange = e => {
		b.UnlimitedRerolls = e.target.checked;
		count.disable(b.UnlimitedRerolls);
		changed();
	};
	if (compact) return;

	const weights = document.createElement("section");
	weights.className = "brawl-weights";
	weights.innerHTML = `<div class="brawl-line"><b>轮盘权重</b><button class="btn xs link" data-reset>还原所有回合</button></div>
		<div class="segmented small" role="group" aria-label="轮盘权重回合">${[-1, ...Brawl.rounds].map(i =>
			`<button data-round="${i}" aria-pressed="${i === brawlRound}" aria-label="${i < 0 ? "所有回合" : `第 ${i+1} 回合`}">${i < 0 ? "所有回合" : `第 ${i+1} 回合`}</button>`).join("")}</div>
		<div class="brawl-line tier-mode"><span>品质分配</span>
			<div class="segmented small" role="group" aria-label="品质分配">
				<button data-native>原版</button><button data-custom>自定义</button>
			</div>
		</div>
		<small class="tier-legacy" hidden></small>
		<div class="tier-allocation" hidden>
			<div class="tier-values">${["普通", "稀有", "传说"].map(name => `<span>${name}<b></b></span>`).join("")}</div>
			<div class="tier-track">
				<div class="tier-strip" aria-hidden="true"><i></i><i></i><i></i></div>
				<button type="button" role="slider" aria-label="普通与稀有的分界线"></button>
				<button type="button" role="slider" aria-label="稀有与传说的分界线"></button>
			</div>
		</div>
		<div class="chance-row">
			<label for="chance-Enhanced">加强概率</label>
			<input class="slider" type="range" id="chance-Enhanced" min="0" max="100" step="1" title="独立判定加强">
			<button class="btn xs link" data-revert title="还原加强概率"></button>
		</div>`;
	root.append(weights);
	const rounds = $$("[data-round]", weights);
	const native = $("[data-native]", weights), custom = $("[data-custom]", weights);
	const legacy = $(".tier-legacy", weights), panel = $(".tier-allocation", weights);
	const input = $(".slider", weights), reset = $("[data-revert]", weights);
	const tiers = tierAllocation(panel, values => {
		Brawl.setDistribution(b, brawlRound, values);
		sync();
		changed("brawl-" + brawlRound + "-tiers");
	});
	function sync() {
		$("[data-reset]", weights).disabled = !Brawl.qualityChanged(b);
		const all = brawlRound === -1, idx = all ? 0 : brawlRound;
		const mixed = all && Brawl.mixed(b, ["Rare", "Legendary", "HandRare"]);
		const mixEnh = all && Brawl.mixed(b, ["Enhanced"]);
		for (const btn of rounds) {
			const i = +btn.dataset.round;
			btn.toggleAttribute("data-edited", Object.keys(b.Chances || {}).some(k => k.endsWith("." + i))
				|| Object.keys(b.Weights || {}).some(k => k.split(".")[1] === String(i)));
		}
		const values = Brawl.distribution(b, brawlRound);
		const rare = b.Chances?.["Rare." + idx], gold = b.Chances?.["Legendary." + idx];
		const old = Brawl.legacy(b, idx, ["Rare", "HandRare"]).length > 0;
		native.setAttribute("aria-pressed", !mixed && !old && rare == null && gold == null);
		custom.setAttribute("aria-pressed", !!values);
		legacy.hidden = !mixed && (!!values || (!old && rare == null && gold == null));
		if (!legacy.hidden) legacy.textContent = mixed ? "各回合不同，修改后统一应用" : `稀有 ${rare == null ? (old ? "已改" : "原版") : rare + "%"} · 传说 ${gold == null ? "原版" : gold + "%"}`;
		panel.hidden = !values;
		if (values) tiers(values);

		const value = mixEnh ? null : b.Chances?.["Enhanced." + idx];
		const enhanced = mixEnh || Brawl.legacy(b, idx, ["Enhanced"]).length > 0;
		const label = mixEnh ? "不同" : value == null ? (enhanced ? "已改" : "原版") : value + "%";
		input.value = value ?? 0;
		input.style.setProperty("--fill", input.value + "%");
		input.toggleAttribute("data-default", value == null);
		input.setAttribute("aria-valuetext", label);
		reset.disabled = value == null && !enhanced;
		reset.textContent = label;
		reset.setAttribute("aria-label", "加强概率 " + label + (reset.disabled ? "" : "，点击还原"));
	}
	for (const btn of rounds) btn.onclick = () => {
		brawlRound = +btn.dataset.round;
		pressOne(btn.parentElement, btn);
		sync();
	};
	native.onclick = () => { Brawl.setDistribution(b, brawlRound, null); sync(); changed(); };
	custom.onclick = () => {
		if (Brawl.distribution(b, brawlRound)) return;
		Brawl.customize(b, brawlRound);
		sync();
		changed();
	};
	const update = value => {
		Brawl.setEnhanced(b, brawlRound, value);
		sync();
		changed("brawl-" + brawlRound + "-enhanced");
	};
	input.oninput = () => update(+input.value);
	// Explicit zero and native odds are distinct.
	input.onclick = () => { if (input.hasAttribute("data-default")) update(+input.value); };
	input.onkeydown = e => {
		if (input.hasAttribute("data-default") && ["Home","ArrowLeft","ArrowDown"].includes(e.key)) update(0);
	};
	input.onchange = endBrawlEdit;
	reset.onclick = () => { update(null); endBrawlEdit(); };
	$("[data-reset]", weights).onclick = () => { b.Weights = {}; delete b.Chances; sync(); changed(); };
	itemWeights(root, b, changed);
	sync();
}

function itemWeights(root, b, changed) {
	const fold = document.createElement("details");
	fold.className = "tune draft-items";
	const filters = [["all", "全部"], ...ITEM_CATS, ["edited", "已修改"]];
	fold.innerHTML = `<summary>物品权重<small></small></summary>
		<div class="draft-head">
			<div class="draft-tools"><label class="search">${icon("search")}<input placeholder="搜索物品" aria-label="搜索乱斗物品"></label>
				<button class="btn xs link" data-clear-items>全部还原</button></div>
			${segmented("filter", filters, "all", "small")}
			<p class="hint">100% 原版 · 0% 禁用 · 滚轮 ±5% · Shift 微调</p>
		</div>
		<div class="draft-grid"></div>`;
	root.append(fold);
	const search = $("input", fold), grid = $(".draft-grid", fold), clear = $("[data-clear-items]", fold);
	const items = Object.entries(window.ChaosItems);
	const weight = id => b.ItemWeights?.[id] ?? 100;
	let filter = "all";
	function summary() {
		const count = Object.keys(b.ItemWeights || {}).length;
		$("summary small", fold).textContent = count ? `已改 ${count} 件` : "默认";
		clear.disabled = !count;
	}
	function tile([id, it]) {
		const name = esc(it.name);
		return `<label class="ip-item draft-tile cat-${it.cat}" data-id="${esc(id)}" data-weight="${weight(id)}"
				title="${name} · 同阶相对权重 0–${Brawl.maxItemWeight}%">
			<span class="art">${itemArt(id)}</span><span class="name">${name}</span>
			<span class="weight-field"><input inputmode="numeric" type="text" aria-label="${name}权重百分比" value="${weight(id)}"><span>%</span></span>
		</label>`;
	}
	function draw() {
		const query = search.value.trim().toLowerCase();
		const entries = items.filter(([id, it]) =>
			(filter === "all" || filter === itemCategory(it) || (filter === "edited" && weight(id) !== 100))
			&& (!query || it.name.toLowerCase().includes(query) || id.includes(query)));
		grid.innerHTML = [1, 2, 3, 4, 5].map(t => {
			const group = entries.filter(([, it]) => it.tier === t);
			return group.length ? `<div class="ip-row"><b>${tierName(t)}</b><div>${group.map(tile).join("")}</div></div>` : "";
		}).join("") || '<p class="hint center">没有符合条件的物品</p>';
	}
	function apply(input, value) {
		const cell = input.closest(".draft-tile"), id = cell.dataset.id;
		value = Math.min(Brawl.maxItemWeight, Math.max(0, value));
		if (!value && weight(id) !== 0) {
			const peers = items.filter(([k, it]) => it.tier === window.ChaosItems[id].tier && weight(k) !== 0);
			if (peers.length <= 3) {
				input.value = weight(id);
				return showBanner("同阶至少保留 3 件物品，供轮盘选取", "danger", 4);
			}
		}
		input.value = value;
		if (weight(id) === value) return;
		Brawl.setItem(b, id, value);
		cell.dataset.weight = value;
		summary();
		changed("brawl-item-" + id);
	}
	// Keep the first matches visible even after filtering from the bottom of a long grid.
	function refilter() {
		const detail = fold.closest(".detail");
		const offset = fold.getBoundingClientRect().top - detail.getBoundingClientRect().top;
		if (offset < 0) detail.scrollTop += offset;
		draw();
	}
	fold.ontoggle = () => { if (fold.open) draw(); };
	search.oninput = refilter;
	fold.onclick = e => {
		const button = e.target.closest("button");
		if (!button) return;
		if (button.dataset.filter) {
			filter = button.dataset.filter;
			pressOne(button.parentElement, button);
		} else if (button === clear) {
			delete b.ItemWeights;
			summary(); changed();
		} else return;
		refilter();
	};
	grid.onfocusin = e => e.target.select();
	grid.oninput = e => {
		const input = e.target;
		if (/^\d+$/.test(input.value)) apply(input, +input.value);
		else if (input.value) input.value = input.closest(".draft-tile").dataset.weight;
	};
	// Keep a restored tile in place while typing 1000 or scrolling past 100.
	function prune(cell) {
		if (filter !== "edited" || cell.dataset.weight !== "100" || cell.matches(":hover, :focus-within")) return;
		const row = cell.closest(".ip-row");
		cell.remove();
		if (!$(".draft-tile", row)) row.remove();
		if (!grid.childElementCount) draw();
	}
	grid.onfocusout = e => {
		const cell = e.target.closest(".draft-tile");
		e.target.value = cell.dataset.weight;
		endBrawlEdit();
		prune(cell);
	};
	grid.onpointerout = e => {
		const cell = e.target.closest(".draft-tile");
		if (cell && !cell.contains(e.relatedTarget)) prune(cell);
	};
	grid.onkeydown = e => {
		if (e.key === "Enter") e.target.blur();
		if (e.key !== "ArrowUp" && e.key !== "ArrowDown") return;
		e.preventDefault();
		apply(e.target, +e.target.closest(".draft-tile").dataset.weight + (e.key === "ArrowUp" ? 1 : -1));
	};
	// Don't let a scroll that started in the gutter change every item it passes.
	let lastCell, distance = 0, last = -Infinity;
	fold.addEventListener("wheel", e => {
		const cell = e.target.closest(".draft-tile");
		const delta = e.deltaY || (e.shiftKey ? e.deltaX : 0);
		if (!delta || e.ctrlKey || e.metaKey || e.altKey) return;
		if (!cell || (!lastCell && e.timeStamp - last < 180)) {
			lastCell = null; last = e.timeStamp;
			return;
		}
		e.preventDefault();
		if (cell !== lastCell || e.timeStamp - last > 250 || delta * distance < 0) distance = 0;
		lastCell = cell; last = e.timeStamp;
		distance += e.deltaMode ? Math.sign(delta) * 50 : delta;
		if (Math.abs(distance) < 50) return;
		apply($("input", cell), weight(cell.dataset.id) - Math.sign(distance) * (e.shiftKey ? 1 : 5));
		distance = 0;
	}, { passive: false });
	summary();
}

function endBrawlEdit() {
	if (undoSteps.length) undoSteps.at(-1).field = "";
}

function tierAllocation(panel, change) {
	const track = $(".tier-track", panel), handles = $$("button", track);
	const labels = $$(".tier-values b", panel), segments = $$(".tier-strip i", panel);
	let values, drag;
	const cut = i => i === 0 ? values[0] : 100 - values[2];
	const percent = e => {
		const rect = track.getBoundingClientRect();
		return (e.clientX - rect.left) * 100 / rect.width;
	};
	function move(i, x) {
		const next = Brawl.moveDivider(values, i, x);
		if (next[1] !== values[1]) change(next);
	}
	track.onpointerdown = e => {
		if (drag || e.button !== 0) return;
		const x = percent(e), hit = handles.indexOf(e.target);
		const i = hit >= 0 ? hit : Number(x > (cut(0) + cut(1)) / 2);
		drag = { pointer: e.pointerId, i, offset: hit >= 0 ? x - cut(i) : 0, round: brawlRound };
		track.setPointerCapture(e.pointerId);
		handles[i].focus({ preventScroll: true });
		move(i, x - drag.offset);
	};
	track.onpointermove = e => {
		if (drag?.pointer === e.pointerId && drag.round === brawlRound && !panel.hidden)
			move(drag.i, percent(e) - drag.offset);
	};
	track.onlostpointercapture = () => { drag = null; endBrawlEdit(); };
	handles.forEach((handle, i) => {
		handle.onkeydown = e => {
			const step = e.shiftKey ? 5 : 1;
			const delta = { ArrowLeft: -step, ArrowDown: -step, ArrowRight: step, ArrowUp: step, Home: -100, End: 100 }[e.key];
			if (delta === undefined) return;
			e.preventDefault();
			move(i, cut(i) + delta);
		};
		handle.onkeyup = handle.onblur = endBrawlEdit;
	});
	return parts => {
		values = parts;
		parts.forEach((p, i) => { labels[i].textContent = segments[i].style.width = p + "%"; });
		track.style.setProperty("--rare-width", parts[1] + "cqw");
		handles.forEach((handle, i) => {
			handle.style.left = cut(i) + "%";
			handle.setAttribute("aria-valuemin", i === 0 ? 0 : cut(0));
			handle.setAttribute("aria-valuemax", i === 0 ? cut(1) : 100);
			handle.setAttribute("aria-valuenow", cut(i));
			handle.setAttribute("aria-valuetext", i === 0 ? `普通 ${parts[0]}%，稀有 ${parts[1]}%` : `稀有 ${parts[1]}%，传说 ${parts[2]}%`);
		});
	};
}

function modeParts(m) {
	const count = m.items?.filter(effectiveItem).length;
	return [isBrawl(m) && "街头乱斗", ...Rules.selected(m).map(g => ruleName(m, g)), count && `${count} 件物品`,
		m.random.on && "随机事件", m.bonus.on && "击败 Boss 追加事件",
		m.match.duplicateHeroes && "允许重复英雄"].filter(Boolean);
}
function modeDescription(m) {
	if (m.desc) return m.desc;
	const extra = modeParts(m).filter(part => !m.title.includes(part));
	if (isBrawl(m)) extra.push(Brawl.summary(m.brawl));
	if (m.rules.includes("giants_tiny")) {
		const p = m.params.giants_tiny, changes = window.ChaosSizeChanges(p);
		const brief = changes.slice(0, 2).map(c => c.name + c.label + " " + statText(c.value, c.unit));
		return [...(brief.length ? brief : [`巨人 ×${p.giant.ModelScaleGrowth} · 小人 ×${p.tiny.ModelScaleGrowth}`]),
			changes.length > 2 && `另有 ${changes.length - 2} 项调整`, ...extra].filter(Boolean).join(" · ");
	}
	return extra.join(" · ") || (Rules.selected(m).length === 1 ? ruleSummary(m, Rules.selected(m)[0]) :
		[`热身 ${m.match.warmup} 秒`, m.match.lockHeroes ? "开局锁定英雄" : "可换英雄"].join(" · "));
}

// 开局: mode cards and the side panel
function renderModeGrid() {
	const grid = $("#modeGrid");
	grid.innerHTML = `<button class="mode create-mode" id="createMode"><div class="mode-top"><b>${icon("plus")}新建玩法</b></div><p>${modes.length ? "从空白开始，自由组合规则" : "选择整局规则、物品或随机事件，保存后就能用它开服。"}</p></button>`;
	$("#createMode").addEventListener("click", () => showPage("modes"));
	for (const m of modes) {
		const card = document.createElement("button");
		card.className = "mode" + (m.id === selectedId ? " selected" : "") + (m.id === currentId ? " current" : "");
		card.dataset.id = m.id;
		card.setAttribute("aria-pressed", m.id === selectedId);
		card.innerHTML = `<div class="mode-top"><b>${esc(m.title)}</b>${m.id === currentId ? `<em class="badge ok">进行中</em>` : ""}</div>
			<p>${esc(modeDescription(m))}</p>`;
		card.addEventListener("click", () => {
			if (m.id === selectedId) return;
			if (sideSaveTimer) saveSide();
			selectedId = m.id;
			$$(".mode[data-id]", grid).forEach(c => {
				c.classList.toggle("selected", c === card);
				c.setAttribute("aria-pressed", c === card);
			});
			renderSide();
		});
		grid.appendChild(card);
	}
}
// The 开局 panel's own copy of the selected mode: its settings (all but the event pool's weights)
// are edited here and saved to the mode, a moment after the last change.
let sideMode = null, sideBuiltFor = null, sideSaveTimer = null;
function needsBrawlRestart(m) {
	const current = modeById(currentId);
	return isBrawl(m) !== isBrawl(current) || (isBrawl(m) && JSON.stringify(m.brawl) !== JSON.stringify(current.brawl));
}
function renderSide() {
	const base = modeById(selectedId);
	$("#roomMap").disabled = isBrawl(base);
	$("#roomMap").value = isBrawl(base) ? "dl_midtown" : room.map;
	$("#toModes").hidden = $("#sideSettings").hidden = !base;
	$("#roomHint").hidden = !serverUp && serverState !== "loading";
	if (!base) {
		sideBuiltFor = sideMode = null;
		$("#sideSettings").open = false;
		$("#sideSettingsBody").replaceChildren();
		$("#sideTitle").textContent = "房间设置";
		$("#launch").disabled = true;
		$("#launch").innerHTML = `${icon("play")}<span>开服</span>`;
		$("#launchHint").hidden = false;
		$("#launchHint").textContent = "先新建并保存一个玩法";
		return;
	}
	if (sideBuiltFor !== selectedId) buildSideSettings(base);
	const m = sideMode;
	$("#sideTitle").textContent = m.title;
	const b = $("#launch"), hint = $("#launchHint");
	const busy = ["preparing", "loading", "stopping"].includes(serverState);
	b.disabled = busy;
	const active = serverUp && m.id === currentId;
	const [art, text] = !serverUp ? ["play", serverState === "failed" ? "重新开服" : "开服"]
		: active ? ["activity", "查看对局"] : ["swap", "切换玩法"];
	b.innerHTML = `${icon(art)}<span>${text}</span>`;
	hint.textContent = active && $("#sideSettings").open ? "玩法改动将在下次使用时生效"
		: serverUp && !active && needsBrawlRestart(m) ? "更改街头乱斗设置需先停服，再重新开服"
		: serverUp && !active ? "切换将重新开局，玩家留在房间内" : "";
	hint.hidden = !hint.textContent;
}
$("#sideSettings").addEventListener("toggle", renderSide);
function buildSideSettings(base) {
	sideMode = structuredClone(base);
	if (sideBuiltFor !== base.id) {
		$("#sideSettings").open = false;
		$(".side-scroll").scrollTop = 0;
	}
	sideBuiltFor = base.id;
	const m = sideMode, body = $("#sideSettingsBody");
	body.innerHTML = "";
	const group = (title, cat) => {
		const g = document.createElement("div");
		g.className = "side-group" + (cat ? ` cat-${cat}` : "");
		if (title) g.innerHTML = `<b>${esc(title)}</b>`;
		body.appendChild(g);
		return g;
	};
	const changed = () => { renderSide(); queueSideSave(); };
	if (isBrawl(m)) {
		const block = document.createElement("div");
		group("街头乱斗").appendChild(block);
		brawlEditor(block, m.brawl, changed, true);
	}
	for (const r of m.rules.filter(r => window.ChaosRuleParams[r])) {
		const g = group(Rules.group(r)?.title || EVENTS[r].title, EVENTS[r].cat);
		const p = document.createElement("div");
		p.className = "params";
		g.appendChild(p);
		if (r === "plants_zombies" && m.params[r].teams) {
			p.textContent = ruleSummary(m, Rules.group(r));
			p.classList.add("sub");
		} else renderParams(p, r, m, changed, true);
	}
	const field = (g, label, html) => { const f = document.createElement("label"); f.className = "field"; f.innerHTML = `<span>${label}</span>${html}`; g.appendChild(f); return f; };
	const toggle = (g, label, get, set) => {
		const f = document.createElement("label");
		f.className = "switch block";
		f.innerHTML = `<input type="checkbox" ${get() ? "checked" : ""}><span></span>${label}`;
		$("input", f).addEventListener("change", e => { set(e.target.checked); changed(); });
		g.appendChild(f);
	};
	const random = group("");
	// Keep the switch focused when expanding or collapsing its options.
	toggle(random, "随机事件", () => m.random.on, v => { m.random.on = v; timing.hidden = !v; });
	const timing = document.createElement("div");
	timing.hidden = !m.random.on;
	random.appendChild(timing);
	for (const f of TIMING.filter(f => f.key !== "boost"))
		stepper($(".stepper", field(timing, f.label, timeInput(f.min, f.max, f.step))), v => { m.random[f.key] = v; changed(); }).set(m.random[f.key]);
	// Events in the pool that have settings, each folded until opened.
	const pooled = availableEvents(m).filter(e => e.id !== "shrink" && window.ChaosRuleParams[e.id]);
	for (const e of pooled) {
		const d = document.createElement("details");
		d.className = `side-sub well cat-${e.cat}`;
		d.innerHTML = `<summary>${esc(e.title)}</summary><div class="params"></div>`;
		d.addEventListener("toggle", () => { const p = $(".params", d); if (d.open && !p.childElementCount) renderParams(p, e.id, m, changed); });
		timing.appendChild(d);
	}
	const bonus = group("");
	toggle(bonus, "Boss 额外事件", () => m.bonus.on, v => { m.bonus.on = v; duration.hidden = !v; });
	const duration = field(bonus, "持续时间（秒）", timeInput(10, 1800, 10));
	duration.hidden = !m.bonus.on;
	stepper($(".stepper", duration), v => { m.bonus.duration = v; changed(); }).set(m.bonus.duration);
	const match = group("对局");
	if (!isBrawl(m)) stepper($(".stepper", field(match, "热身（秒）", timeInput(0, 600, 5))), v => { m.match.warmup = v; changed(); }).set(m.match.warmup);
	toggle(match, "开局后锁定英雄", () => m.match.lockHeroes, v => m.match.lockHeroes = v);
	toggle(match, "允许重复英雄", () => m.match.duplicateHeroes, v => m.match.duplicateHeroes = v);
	toggle(match, "开场动画", () => m.match.intro, v => m.match.intro = v);
}
function queueSideSave() {
	clearTimeout(sideSaveTimer);
	sideSaveTimer = setTimeout(saveSide, 600);
}
function saveSide() {
	clearTimeout(sideSaveTimer);
	sideSaveTimer = null;
	// Switching away and back before the acknowledgement must keep the latest values.
	if (!sideMode || !modeById(sideMode.id)) return;
	modes = modes.map(m => m.id === sideMode.id ? structuredClone(sideMode) : m);
	host.send({ type: "saveMode", mode: sideMode, quiet: true });
}
const room = { map: "dl_midtown", maxPlayers: 12, password: "", sdr: true };
const roomPlayers = stepper($("#roomPlayers").parentElement, v => { room.maxPlayers = v; saveRoom(); });
$("#roomMap").addEventListener("change", e => { room.map = e.target.value; saveRoom(); });
function revealPassword(on) {
	$("#roomPassword").type = on ? "text" : "password";
	$("#showPassword").setAttribute("aria-pressed", on);
	$("#showPassword").textContent = on ? "隐藏" : "显示";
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
	if (room.map === "dl_streetbrawl") room.map = "dl_midtown";
	$("#roomMap").value = isBrawl(modeById(selectedId)) ? "dl_midtown" : room.map;
	roomPlayers.set(room.maxPlayers);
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
	$("#sdrHint").textContent = on ? "" : `跨网络直连需确保 UDP ${directPort} 可达`;
	if (save) { saveRoom(); network.updateOptions(); }
}
$$("#sdrSeg button").forEach(b => b.addEventListener("click", () => setSdr(b.dataset.sdr === "1")));
$("#launch").addEventListener("click", async () => {
	if (sideSaveTimer) saveSide();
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
		showBanner("更改街头乱斗设置需先停服，再重新开服。", "warning", 6);
		return;
	}
	if (await confirmBox(`切换到「${m.title}」？`, "当前对局将结束，所有人回到等待阶段。", "切换并重开") && serverUp)
		host.send({ type: "switchMode", mode: m });
});

// The setup checklist: shown while anything isn't ready; once everything is, the last tick stays
// a moment and the card folds away. Already ready when the window opens: never shown.
let readinessShown = false, readinessFold;
function renderReadiness(items) {
	const card = $("#readiness");
	$("#checks").innerHTML = items.map(i => `<li class="${i.state}"><i>${i.state === "ok" ? icon("check") : ""}</i><b>${esc(i.label)}</b><span>${esc(i.detail || "")}</span></li>`).join("");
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
let draft = null, editSel = "", ruleCat = "";
let savedDraft = "", lastDraft = "", pendingSave = null;
const undoSteps = [];
function renderModeList() {
	const list = $("#modeList");
	if (!list) return;
	const item = m => `<button class="entry mitem" data-id="${esc(m.id)}" aria-current="${m.id === editId}">${icon("layers")}<span>${esc(m.title)}</span>${m.id === currentId ? `<em class="badge ok">进行中</em>` : ""}</button>`;
	list.innerHTML = modes.map(item).join("") || '<p class="rnone">保存后的玩法会出现在这里</p>';
	$$(".mitem[data-id]", list).forEach(b => b.addEventListener("click", async () => {
		const id = b.dataset.id;
		if (id !== editId && await leaveDraft() && modeById(id)) editMode(modeById(id));
	}));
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
		mode.title = uniqueName(source.title.slice(0, 16) + "（副本）");
	}
	mode.items ||= [];
	Rules.upgrade(mode);
	editMode(mode, true, !!source);
}
async function leaveDraft() {
	if (pendingSave) return false;
	if (!draft || lastDraft === savedDraft) return true;
	return confirmBox("放弃未保存的修改？", "放弃后将丢失这次编辑的内容。", "放弃修改", true);
}
function editMode(source, fresh = false, copy = false) {
	brawlRound = -1;
	draft = structuredClone(source);
	editId = draft.id;
	ruleCat = "";
	itemQuery = "";
	editSel = "add-rule";
	undoSteps.length = 0;
	lastDraft = JSON.stringify(draft);
	savedDraft = copy ? "" : lastDraft;
	renderEditor(fresh);
}
// The desktop window can close even when no server is running. Only report
// transitions, never send the contents of a local draft.
let warnOnClose = false;
function setDraftWarning(on) {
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
	$("#mTitle").placeholder = modeParts(draft).length ? defaultTitle() : "给玩法起个名字";
	$("#mUndo").disabled = !undoSteps.length || !!pendingSave;
	$("#mStatus").textContent = pendingSave ? "保存中…" : dirty ? "未保存" : fresh ? "草稿" : "";
	$("#mUse").disabled = !!pendingSave;
	$("#mUse").textContent = dirty || fresh ? "保存并选用" : "用于开局";
	$("#mSave").disabled = !!pendingSave || !(fresh || dirty);
}
function undoDraft() {
	if (!undoSteps.length || pendingSave) return;
	const open = $(".draft-items[open]");
	const scroll = open && $("#detail").scrollTop;
	lastDraft = undoSteps.pop().value;
	draft = JSON.parse(lastDraft);
	renderEditor(!modeById(editId));
	const fold = $(".draft-items");
	if (open && fold) {
		fold.open = true;
		$(".search input", fold).value = $(".search input", open).value;
		const filter = $("[data-filter][aria-pressed=true]", open).dataset.filter;
		$("[data-filter=" + filter + "]", fold).click();
		$("#detail").scrollTop = scroll;
	}
}
const defaultTitle = () => uniqueName(modeParts(draft).slice(0, 2).join(" + ") || "我的玩法");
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
		timer: setTimeout(() => saveFailed("还没收到保存确认。草稿已保留，请检查连接后重试。"), 12000) };
	trackDraft();
	if (undoSteps.length) undoSteps.at(-1).field = "";
	host.send({ ...message, request });
}
function saveDraft(use) {
	if (pendingSave) return;
	if (Rules.emptyTeams(draft)) {
		selectPart("rule:skills");
		$("#mStatus").textContent = "请至少替换一个技能";
		return;
	}
	if (modeById(editId) && lastDraft === savedDraft) return useMode(editId);
	draft.title = draft.title.trim() || defaultTitle();
	$("#mTitle").value = draft.title;
	persistDraft({ type: "saveMode", mode: draft }, use);
}
function renderEditor(fresh) {
	const m = draft, box = $("#modeEdit");
	const title = `<input class="title-input" id="mTitle" aria-label="玩法名称" value="${esc(m.title)}" maxlength="20" placeholder="给玩法起个名字"><input id="mDesc" class="desc-input" aria-label="玩法简介" value="${esc(m.desc || "")}" placeholder="简介选填，留空自动概括" maxlength="60">`;
	box.innerHTML = `
		<div class="card edit-head">
			<details class="menu library"><summary class="btn">${icon("folder")}玩法库 ▾</summary><div class="menu-list" id="modeList"></div></details>
			<button class="btn ghost" id="newMode">${icon("plus")}新建</button>
			<div class="eh-name">${title}</div>
			<span id="mStatus" role="status"></span>
			<button class="btn primary" id="mUse" title="返回开局页选中这个玩法，不会自动开服"></button>
			<details class="menu"><summary class="btn icon" aria-label="更多操作">${icon("dots")}</summary><div class="menu-list">
				<button class="btn small ghost" id="mSave">${icon("save")}仅保存</button>
				${!fresh ? `<button class="btn small ghost" id="mCopy">${icon("copy")}复制为草稿</button>` : ""}
				${!fresh ? `<button class="btn small ghost danger" id="mDelete">${icon("trash")}删除玩法</button>` : ""}
			</div></details>
		</div>
		<div class="recipe-cols">
			<div class="card workspace">
				<div class="base-mode"><b>基础模式</b><div class="segmented small" role="group" aria-label="基础模式">
					<button data-base="standard" aria-pressed="${!isBrawl(m)}">标准模式</button>
					<button data-base="streetBrawl" aria-pressed="${isBrawl(m)}">街头乱斗</button>
				</div></div>
				<div class="tabs big" id="workTabs"></div>
				<div class="detail" id="detail"></div>
			</div>
			<div class="card recipe">
				<div class="recipe-head"><h2 class="title">本局预览</h2>
					<button class="btn small icon ghost" id="mShare" title="复制玩法介绍" aria-label="复制玩法介绍">${icon("copy")}</button>
					<button class="btn small ghost" id="mUndo" title="撤销上一步 (Ctrl+Z)">↶ 撤销</button></div>
				<div id="recipe"></div>
			</div>
		</div>`;
	renderModeList();
	$("#mShare").onclick = async () => {
		try {
			const text = previewText(m);
			if (host === window.MockHost) await navigator.clipboard.writeText(text);
			else await host.send({ type: "copy", text });
			showBanner("已复制玩法介绍", "", 2);
		} catch { showBanner("无法复制，请检查剪贴板权限", "danger", 4); }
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
		const remove = e.target.closest("[data-remove]");
		if (remove) {
			const g = Rules.groups.find(g => g.key === remove.dataset.remove);
			Rules.remove(m, g);
			return selectPart(editSel);
		}
		const b = e.target.closest("[data-sel]");
		if (b) selectPart(b.dataset.sel);
	};
	let standardWarmup = isBrawl(m) ? 25 : m.match.warmup;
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
	$("#mCopy")?.addEventListener("click", () => { if (!pendingSave) newMode(m); });
	$("#mUndo").onclick = undoDraft;
	$("#mUse").onclick = () => saveDraft(true);
	$("#mSave").onclick = () => saveDraft(false);
	$("#mTitle").oninput = e => { m.title = e.target.value; trackDraft("title"); };
	$("#mDesc").oninput = e => { m.desc = e.target.value; trackDraft("desc"); };
	$("#mDelete")?.addEventListener("click", async () => {
		if (pendingSave) return;
		if (m.id === currentId) { $("#mStatus").textContent = "进行中，不能删除"; return; }
		const text = `删除「${m.title}」？删除后不能恢复。`;
		if (await confirmBox("删除玩法", text, "删除", true)) {
			newMode();
			host.send({ type: "deleteMode", id: m.id });
		}
	});
	renderDetail();
	renderRecipe();
}
document.addEventListener("click", e => {
	for (const menu of $$("#modeEdit .menu[open]")) {
		if (!menu.contains(e.target) || e.target.closest("button")) menu.open = false;
	}
});
document.addEventListener("keydown", e => {
	if (!$("#page-modes").classList.contains("active") || !$("#modal").hidden) return;
	if (e.key === "Escape") $$("#modeEdit .menu[open]").forEach(el => el.open = false);
	if (e.ctrlKey && e.key === "z" && !e.target.closest("input,textarea")) { e.preventDefault(); undoDraft(); }
});
async function useMode(id) {
	selectedId = id;
	renderModeGrid();
	renderSide();
	await showPage("home");
	$("#modeGrid .selected")?.scrollIntoView({ block: "nearest" });
}
function statText(value, unit) {
	if (unit === "×") return "×" + value;
	if (unit === "m" || unit === "米/秒") return value + " 米/秒";
	return value + unit;
}
function sideStats(p, { key, item }) {
	const fx = window.ChaosEffectItems[item];
	return [...fx.values, ...(fx.extras || [])].flatMap(([stat, label, unit]) => {
		const value = p[key][stat];
		if (!value || stat === "ModelScaleGrowth") return [];
		const title = stat === "BonusMoveSpeed" ? "移速" : stat === "BonusMeleeDamagePercent" ? "近战" : label;
		return [title + " " + (stat === "BonusMoveSpeed" ? "+" : "") + statText(value, unit)];
	});
}
function itemChanges(e) {
	const it = window.ChaosItems[e.item], fx = window.ChaosItemEffects[e.item], lines = [];
	if (e.give) for (const s of it.stats) {
		const [key, label, unit] = s;
		if (e.statsOff?.includes(key)) lines.push(label + " 已关闭");
		else if (e.stats?.[key] != null && e.stats[key] !== statOf(s, e.version))
			lines.push(label + " " + statText(e.stats[key], unit));
	}
	if (e.active && fx) for (const [key, label, unit, base] of fx.values) {
		if (e.off?.includes(key)) lines.push(label + " 已关闭");
		else if (e.values[key] !== base) lines.push(label + " " + statText(e.values[key], unit));
	}
	return lines;
}
function itemSummary(e) {
	const team = ITEM_TEAMS.find(t => t[0] === e.team)?.[1] || "两队", fx = window.ChaosItemEffects[e.item];
	const parts = [team];
	if (e.give) parts.push({ normal: "普通", enhanced: "加强", corrupted: "异化" }[e.version] || "普通");
	if (e.active && fx) parts.push(fx.debuff ? "减益" : "主动效果常开");
	if (!effectiveItem(e)) parts.push("未启用");
	return [parts.join(" · "), ...itemChanges(e)].join("\n");
}
function previewText(m) {
	const title = m.title.trim() || defaultTitle(), match = m.match;
	const lines = [`【${title}】`, m.desc, isBrawl(m) && ("街头乱斗 · " + Brawl.summary(m.brawl)), [!isBrawl(m) && (match.warmup ? `热身 ${match.warmup} 秒` : "准备后跳过热身"),
		match.lockHeroes ? "锁定英雄" : "可以换英雄", match.duplicateHeroes && "允许重复英雄", !match.intro && "跳过开场"].filter(Boolean).join(" · ")];
	for (const group of Rules.selected(m)) {
		lines.push(group.title + "　" + ruleSummary(m, group));
	}
	for (const e of m.items || []) if (effectiveItem(e) && window.ChaosItems[e.item])
		lines.push(window.ChaosItems[e.item].name + "　" + itemSummary(e));
	if (m.random.on || m.bonus.on) {
		const pool = availableEvents(m);
		if (pool.length) {
			if (m.random.on) lines.push(`开局 ${fmtTime(m.random.first)} 后首次触发，每 ${m.random.interval} 秒更换随机事件`);
			if (m.bonus.on) lines.push(`击败巨像或中路 Boss 追加事件，持续 ${m.bonus.duration} 秒`);
			lines.push(pool.length <= 5 ? pool.map(e => e.title).join("、") : `共 ${pool.length} 个候选事件`);
		} else lines.push("没有可抽取的事件");
	}
	return lines.filter(Boolean).join("\n");
}
function selectPart(key) {
	editSel = key;
	renderDetail();
	renderRecipe();
	if (matchMedia("(max-width: 920px)").matches) $("#workTabs").scrollIntoView({ block: "start" });
}
function renderRecipe(field = "") {
	const m = draft;
	trackDraft(typeof field === "string" ? field : "");
	const row = (key, art, name, sub, extra = "") =>
		`<button type="button" class="entry ritem ${extra}" data-sel="${esc(key)}" aria-current="${key === editSel}">${art}<span><b>${esc(name)}</b>${sub ? `<small>${esc(sub)}</small>` : ""}</span></button>`;
	const dot = cat => `<i class="rdot cat-${cat}"></i>`;
	const group = (title, key, action) => `<div class="rgroup"><span>${title}</span>${action ? `<button class="btn xs link" data-sel="${key}">${icon("plus")}${action}</button>` : ""}</div>`;
	const match = [m.match.lockHeroes ? "锁定英雄" : "可换英雄", m.match.duplicateHeroes && "可重复选人", !m.match.intro && "跳过开场"].filter(Boolean);
	const rules = Rules.selected(m).map(g => {
		const remove = `<button class="btn small icon ghost" data-remove="${g.key}" aria-label="移除${g.title}" title="移除${g.title}">${icon("x")}</button>`;
		const size = g.key === "size" && m.rules.includes("giants_tiny");
		const changes = size ? window.ChaosSizeChanges(m.params.giants_tiny).map(c =>
			`<button class="entry changed-stat" data-size-edit="${c.key}-${c.stat}"><span>${c.name} · ${c.label}</span><b>${statText(c.before, c.unit)} → ${statText(c.value, c.unit)}</b></button>`).join("") : "";
		return `<div class="picked-rule">${row(`rule:${g.key}`, dot(g.cat), size ? EVENTS.giants_tiny.title : g.title, ruleSummary(m, g))}${remove}</div>${changes}`;
	}).join("");
	const items = (m.items || []).map(e => {
		const it = window.ChaosItems[e.item];
		return it ? row(`item:${e.item}`, `<span class="rart cat-${it.cat}">${itemArt(e.item, e.give ? e.version : "normal")}</span>`, it.name, itemSummary(e), effectiveItem(e) ? "" : "warning") : "";
	}).join("");
	const pool = availableEvents(m), count = pool.length;
	const timing = [m.random.on && `${fmtTime(m.random.first)} 首次触发 · 每 ${m.random.interval} 秒更换`,
		m.bonus.on && `击败巨像或中路 Boss 追加 ${m.bonus.duration} 秒`].filter(Boolean);
	if (timing.length && count <= 4 && count) timing.push(pool.map(e => e.title).join("、"));
	const recipe = $("#recipe");
	recipe.innerHTML = (isBrawl(m) ? row("match", icon("layers"), "街头乱斗", Brawl.summary(m.brawl)) : "")
		+ row("match", icon("clock"), isBrawl(m) ? "对局设置" : m.match.warmup ? `热身 ${m.match.warmup} 秒` : "准备后跳过热身", match.join(" · "))
		+ group("整局规则", "add-rule", "添加") + rules
		+ group("物品与效果", "add-item", "添加") + items
		+ group("随机事件", "random", !timing.length && "设置")
		+ (timing.length ? row("random", icon("bolt"), count ? `从 ${count} 个事件中抽取` : "没有可抽取的事件", count ? timing.join("\n") : "", count ? "" : "warning") : "");
}
function renderDetail() {
	const box = $("#detail");
	if (editSel.startsWith("rule:") && !Rules.selected(draft).some(g => g.key === editSel.slice(5))) editSel = "add-rule";
	if (editSel.startsWith("item:") && !draft.items?.some(e => e.item === editSel.slice(5))) editSel = "add-item";
	const tab = editSel.startsWith("rule:") ? "add-rule" : editSel.startsWith("item:") ? "add-item" : editSel;
	const tabs = [["add-rule", "整局规则"], ["add-item", "物品与效果"], ["random", "随机事件"], ["match", isBrawl(draft) ? "乱斗设置" : "对局设置"]];
	$("#workTabs").innerHTML = tabs.map(([id, name]) => `<button data-sel="${id}" aria-pressed="${id === tab}">${name}</button>`).join("");
	box.onclick = null;
	box.scrollTop = 0;
	if (editSel.startsWith("rule:")) detailRule(box, editSel.slice(5));
	else if (editSel.startsWith("item:")) detailItem(box, editSel.slice(5));
	else if (editSel === "add-rule") detailAddRule(box);
	else if (editSel === "add-item") detailAddItem(box);
	else if (editSel === "random") detailRandom(box);
	else detailMatch(box);
	if (tab !== editSel) {
		const back = document.createElement("button");
		back.className = "btn small ghost back";
		back.textContent = tab === "add-rule" ? "‹ 返回规则列表" : "‹ 继续添加物品";
		back.onclick = () => selectPart(tab);
		box.prepend(back);
	}
}
const dHead = (title, extra = "", sub = "") => `<div class="d-head"><div><h3>${title}</h3>${sub}</div>${extra}</div>`;
const removeBtn = `<button type="button" class="btn small ghost d-remove" title="从玩法里去掉">${icon("trash")}去掉</button>`;
// Groups use choice buttons for alternatives and independent buttons for
// options that can stack. Only a selected option can be removed by a click.
function ruleOptions(m, g, detail = false) {
	const reasons = new Set();
	function choice(id, label, grow = false) {
		const on = m.rules.includes(id) && (id !== "shrink" || (m.params.shrink.scale > 1) === grow);
		const conflicts = Rules.conflicts(m, id);
		const reason = conflicts.map(other => {
			const hit = Rules.group(other);
			return hit.options?.[other] || hit.toggles?.[other] || hit.title;
		}).join("、");
		if (reason) reasons.add(`${label}与「${reason}」冲突`);
		const check = g.toggles?.[id] || !g.options;
		return `<button class="btn small rule-option" data-option="${id}" ${grow ? "data-grow" : ""} aria-pressed="${on}" ${!g.options ? `aria-label="${on ? "关闭" : "启用"}${g.title}"` : ""} ${reason ? "disabled" : ""}>
			${check ? icon(on ? "check" : "plus") : ""}${label}</button>`;
	}
	const choices = opts => Object.entries(opts).map(([id, label]) =>
		choice(id, label) + (id === "shrink" ? choice(id, "全员放大", true) : "")).join("");
	const options = g.options ? `<div class="options">${choices(g.options)}</div>` : choice(g.key, m.rules.includes(g.key) ? "已启用" : "启用");
	const extra = g.toggles ? `<div class="options multi">${choices(g.toggles)}</div>` : "";
	const note = reasons.size ? `<small>${[...reasons].join("。")}</small>` : "";
	return `<div class="rule-options${detail ? " full" : ""}">${options}${extra}${note}</div>`;
}
function toggleRule(button, inDetail) {
	const id = button.dataset.option;
	const m = draft, g = Rules.group(id);
	if (!g) return;
	if (id === "shrink" && button.getAttribute("aria-pressed") !== "true") {
		Rules.sizeDirection(m, button.hasAttribute("data-grow"));
		Rules.choose(m, id);
	} else if (m.rules.includes(id)) {
		if (inDetail && g.options?.[id] && !g.toggles) return;
		m.rules = m.rules.filter(r => r !== id);
	} else Rules.choose(m, id);
	if (inDetail || (m.rules.includes(id) && window.ChaosRuleParams[id]))
		selectPart(`rule:${g.key}`);
	else {
		const box = $("#detail"), scroll = box.scrollTop;
		detailAddRule(box);
		renderRecipe();
		box.scrollTop = scroll;
		$(`[data-option="${id}"]`, box)?.focus({ preventScroll: true });
	}
}
function detailRule(box, key) {
	const m = draft, g = Rules.groups.find(g => g.key === key);
	const id = Rules.active(m, g)[0], settings = window.ChaosRuleParams[id];
	let hint = g.desc;
	if (g.key === "shop") hint = m.rules.includes("duplicate_items")
		? "在商店或己方泉水，右键已有商品再买一件，左键出售。未拥有的商品仍可右键加入快速购买。"
		: "再次点击已选版本即可恢复原版。重购和弹性槽位可以单独开关。";
	if (id === "melee_fists") hint = "点选套装中的物品。它们会替换全员背包，整局禁止买卖。";
	if (id === "hero_copy") hint = "只点技能槽，未选的位置保留各自原技能。点英雄可换整套，全部留空则随机一套。";
	if (id === "shrink" && m.params.shrink.scale > 1) hint = "两队按同一倍数放大，不附加巨人的光环、抗性或近战加成。";
	if (id === "giants_tiny") hint = "开局随机分配巨人方和小人方，整局生效。";
	if (id === "plants_zombies" && m.params[id].teams) hint = "";
	if (g.key === "skills" && m.rules.includes("no_cooldown")) hint += "已启用「技能冷却与增益」，意志力与夜枭冷却上限 0.1 秒，护盾不叠加。刷新环、回音碎片和其他指定持续技能保留原冷却。";
	box.innerHTML = dHead(`<i class="rdot cat-${g.cat}"></i>${g.title}`, removeBtn)
		+ ruleOptions(m, g, true)
		+ (hint ? `<p class="sub">${esc(hint)}</p>` : "")
		+ (settings ? `<div class="params" data-rule="${id}"></div>` : "");
	if (settings) renderParams($(".params", box), id, m, renderRecipe, true);
	$$("[data-option]", box).forEach(b => b.onclick = () => toggleRule(b, true));
	$(".d-remove", box)?.addEventListener("click", () => { Rules.remove(m, g); selectPart("add-rule"); });
}
function detailAddRule(box) {
	const m = draft, categories = [["", "全部"], ...Object.entries(window.ChaosCategories).map(([k, v]) => [k, v.title])];
	const rules = Rules.groups;
	box.innerHTML = `<div class="rule-tools">${segmented("cat", categories, ruleCat, "small rule-filter")}</div>`;
	box.insertAdjacentHTML("beforeend", '<div class="rule-list"></div>');
	const list = $(".rule-list", box);
	function draw() {
		const visible = rules.filter(g => !ruleCat || g.cat === ruleCat);
		list.innerHTML = visible.map(g => {
			const active = Rules.active(m, g);
			const adjustable = active.some(id => window.ChaosRuleParams[id]);
			const desc = active.includes("melee_fists") ? ruleSummary(m, g) : g.desc;
			return `<div class="rule-line cat-${g.cat}${active.length ? " chosen" : ""}">
				<div class="rule-info"><b><i class="rdot cat-${g.cat}"></i>${g.title}</b><span>${esc(desc)}</span>
					${adjustable ? `<button class="btn xs link rule-adjust" data-adjust="${g.key}" aria-label="调整${g.title}">${icon("sliders")}调整</button>` : ""}
				</div>${ruleOptions(m, g)}
			</div>`;
		}).join("") || '<p class="sub">本玩法没有整局规则。</p>';
	}
	draw();
	box.onclick = e => {
		const b = e.target.closest("button:not(:disabled)");
		if (!b) return;
		if (b.dataset.adjust) return selectPart("rule:" + b.dataset.adjust);
		if (b.dataset.cat !== undefined) {
			ruleCat = b.dataset.cat;
			pressOne($(".rule-filter", box), b);
			draw();
		} else if (b.dataset.option) toggleRule(b, false);
	};
}
function detailAddItem(box) {
	box.innerHTML = dHead("添加物品", `<input id="itemSearch" aria-label="搜索全部物品" placeholder="搜索全部物品" value="${esc(itemQuery)}">`) + `<div class="item-pick well" id="itemPick"></div>`;
	const search = $("#itemSearch");
	search.oninput = () => { itemQuery = search.value.trim(); renderItemPicker(); };
	renderItemPicker();
	box.onclick = e => {
		const tab = e.target.closest("[data-cat]");
		if (tab) { itemQuery = search.value = ""; itemPickCat = tab.dataset.cat; renderItemPicker(); return; }
		const id = e.target.closest("[data-item]:not(:disabled)")?.dataset.item;
		const m = draft;
		if (!id || (m.items || []).some(x => x.item === id)) return;
		const fx = window.ChaosItemEffects[id];
		// Given by default; a debuff (缴械, 沉默) is its effect on the chosen team instead.
		// meters: effect values shown in meters; the program turns them into the game's units.
		(m.items ||= []).push({ item: id, team: "both", give: !fx?.debuff, version: "normal", active: !!fx?.debuff,
			...(fx ? { modifier: fx.modifier, values: Object.fromEntries(fx.values.map(v => [v[0], v[3]])), off: [], meters: fx.values.filter(v => v[2] === "m").map(v => v[0]) } : {}) });
		selectPart(`item:${id}`);
	};
}
// A custom mode's item: its team, whether it's handed out (which version, its stats) and, for the
// items that have one, its active effect kept on.
function detailItem(box, id) {
	const m = draft, e = m.items.find(x => x.item === id), it = window.ChaosItems[id], fx = window.ChaosItemEffects[id];
	box.onclick = null;
	const versions = [["normal", "普通"], ["enhanced", "加强"], ...(it.corrupt ? [["corrupted", "异化"]] : [])];
	const rows = fx && e.active ? fx.values.map(([k, label, unit, game, enh]) => {
		const u = unit === "m" ? "米/秒" : unit === "×" ? "倍" : unit, on = !e.off?.includes(k);
		const fmt = v => unit === "×" ? `×${v}` : unit === "m" ? `${v} 米/秒` : `${v}${unit}`;
		const step = unit === "×" ? 0.05 : unit === "m" ? 0.25 : Math.abs(game) >= 100 ? 50 : 1;
		return `<div class="fx-row extra" data-k="${k}"><span><label class="switch"><input type="checkbox" ${on ? "checked" : ""}><span></span>${esc(label)}</label>
			<small>游戏里 ${fmt(game)}${enh !== game ? `，加强版 ${fmt(enh)}` : ""}</small></span>
			<label class="cd"${on ? "" : " hidden"}>${(unit === "秒" ? timeInput : stepperHtml)(unit === "×" ? 0.1 : -10000, unit === "×" ? 5 : 10000, step, step < 0.1 ? 2 : step < 1 ? 2 : 0, "small")}<span>${u}</span></label></div>`;
	}).join("") : "";
	const activeLabel = fx?.debuff ? `整局对选中的队伍施加：${fx.special}` : `主动效果整局开着${fx?.special ? `（${fx.special}）` : ""}，不用自己开`;
	box.innerHTML = dHead(`<span class="fx-icon">${itemArt(id, e.give ? e.version : "normal")}</span>${esc(it.name)}<span class="badge plain">${tierName(it.tier)} · ${ITEM_CATS.find(c => c[0] === it.cat)[1]}</span>`, removeBtn)
		+ `<div class="d-opts">${segmented("team", ITEM_TEAMS, e.team, "small", ' title="给哪一队"')}</div>
		<div class="d-sect"><div class="ie-give"><label class="switch"><input type="checkbox" data-opt="give" ${e.give ? "checked" : ""}><span></span>发给玩家这件物品</label>
			${e.give ? segmented("ver", versions, e.version, "small") : ""}</div>
			${e.give ? statRows(e, it) : ""}</div>
		${fx ? `<div class="d-sect"><label class="switch block ie-active"><input type="checkbox" data-opt="active" ${e.active ? "checked" : ""}><span></span>${esc(activeLabel)}</label>${rows ? `<details class="tune" data-tune="active"><summary>微调常驻效果<small></small></summary>${rows}</details>` : ""}</div>` : ""}`;
	function markChanges() {
		for (const group of $$("details.tune", box)) {
			const n = group.dataset.tune === "active"
				? fx.values.filter(([k, , , base]) => e.off?.includes(k) || e.values[k] !== base).length
				: it.stats.filter(s => e.statsOff?.includes(s[0]) || (e.stats?.[s[0]] != null && e.stats[s[0]] !== statOf(s, e.version))).length;
			$("summary small", group).textContent = n ? `已改 ${n} 项` : "默认";
		}
	}
	markChanges();
	const redo = () => { syncPassive(e, it); renderDetail(); renderRecipe(); };
	$$("[data-team]", box).forEach(b => b.addEventListener("click", () => { e.team = b.dataset.team; redo(); }));
	$$("[data-ver]", box).forEach(b => b.addEventListener("click", () => { e.version = b.dataset.ver; redo(); }));
	$$("[data-opt]", box).forEach(c => c.addEventListener("change", () => { e[c.dataset.opt] = c.checked; redo(); }));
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
			$("em", row).textContent = v !== game ? "已改" : "";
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
function detailRandom(box) {
	const { random, bonus } = draft;
	box.innerHTML = `<div class="trigger">
			<label class="switch"><input type="checkbox" id="rOn" ${random.on ? "checked" : ""}><span></span>定时更换事件</label>
			<div class="fields" id="timers"></div>
		</div><div class="trigger">
			<label class="switch"><input type="checkbox" id="bOn" ${bonus.on ? "checked" : ""}><span></span>击败巨像或中路 Boss 追加事件</label>
			<label class="field"><span>额外事件持续（秒）</span>${timeInput(10, 1800, 10)}</label>
		</div><div id="randomBody"></div>`;
	for (const f of TIMING.filter(f => f.key !== "boost").reverse()) {
		const label = document.createElement("label");
		label.innerHTML = `<span>${f.label}</span>${timeInput(f.min, f.max, f.step)}`;
		$("#timers").appendChild(label);
		stepper($(".stepper", label), v => { random[f.key] = v; renderRecipe(); }).set(random[f.key]);
	}
	stepper($(".field .stepper", box), v => { bonus.duration = v; renderRecipe(); }).set(bonus.duration);
	const sync = () => {
		random.on = $("#rOn").checked;
		bonus.on = $("#bOn").checked;
		$("#timers").hidden = !random.on;
		$(".field", box).hidden = !bonus.on;
		renderRandom();
		renderRecipe();
	};
	$("#rOn").onchange = $("#bOn").onchange = sync;
	sync();
}
function detailMatch(box) {
	const m = draft;
	box.onclick = null;
	box.innerHTML = `<div class="match-options">
		${isBrawl(m) ? '<div id="brawlOptions"></div>' : `<label class="field"><span>热身（秒）</span>${timeInput(0, 600, 5)}</label>`}
		<div class="match-switches">
		<label class="switch block"><input type="checkbox" data-k="lockHeroes" ${m.match.lockHeroes ? "checked" : ""}><span></span>开局后锁定英雄</label>
		<label class="switch block"><input type="checkbox" data-k="duplicateHeroes" ${m.match.duplicateHeroes ? "checked" : ""}><span></span>允许重复英雄</label>
		<label class="switch block"><input type="checkbox" data-k="intro" ${m.match.intro ? "checked" : ""}><span></span>开场动画</label></div></div>`;
	if (isBrawl(m)) brawlEditor($("#brawlOptions"), m.brawl, renderRecipe);
	else stepper($(".match-options > .field .stepper", box), v => { m.match.warmup = v; renderRecipe(); }).set(m.match.warmup);
	$$("[data-k]", box).forEach(c => c.addEventListener("change", () => { m.match[c.dataset.k] = c.checked; renderRecipe(); }));
}
function teamSkills(el, p, changed) {
	el.innerHTML = `<label class="switch block"><input type="checkbox" ${p.swap ? "checked" : ""}><span></span>开局随机对调两套技能</label>
		<p class="sub">点头像替换整套，或只换一个技能。没换的槽位保留原技能和等级。</p>
		<div class="team-kits"></div>`;
	const swap = $(".switch input", el);
	const label = () => $$(".team-kits h4", el).forEach((h, i) => {
		h.textContent = (p.swap ? ["甲队", "乙队"] : ["隐王", "源母"])[i];
	});
	swap.onchange = () => { p.swap = swap.checked; label(); changed(); };
	for (const team of p.teams) {
		const side = document.createElement("section");
		side.innerHTML = "<h4></h4><div></div>";
		$(".team-kits", el).appendChild(side);
		skillPicker($("div", side), team, changed, true, true);
	}
	label();
}
// One picker for all assignments. In shared mode an empty slot follows the
// chosen base hero. In team mode it leaves each player's own skill alone.
function skillPicker(el, p, changed, whole, team = false) {
	let open = null;
	const slots = ["1 技能", "2 技能", "3 技能", "大招"];
	const eligible = window.ChaosHeroes.filter(([id]) => window.ChaosHeroKits[id]);
	const hero = () => team ? (p.slots.every(h => h === p.slots[0]) ? p.slots[0] : "") : p.hero;
	const slotSkill = i => team ? window.ChaosHeroKits[p.slots[i]]?.[i] : copySlot(p, i);
	function draw() {
		const base = hero();
		const expanded = $("details.tune", el)?.open;
		const preserve = team || (whole && Rules.partialKit(p));
		const fallback = preserve ? (p.slots.some(Boolean) ? "按槽替换" : "保留原技能") : "随机英雄";
		el.innerHTML = `<div class="kit choose-kit">
			<button type="button" class="kit-who big pick${open === "hero" ? " open" : ""}" data-open="hero" aria-expanded="${open === "hero"}">
				${base ? gameImg(base, "kit-face") : `<span class="kit-face rand">${preserve ? "+" : "?"}</span>`}
				<b>${base ? esc(heroZh(base)) : fallback}</b><small>${team ? "替换整套" : "选择英雄"} ▾</small></button>
			<div class="kit-group well">${slots.map((title, i) => {
				const a = slotSkill(i);
				const name = a ? abilityName(a) : preserve ? "保留原技能" : "跟随英雄";
				return `<button type="button" class="abil pick${open === i ? " open" : ""}" data-open="${i}" aria-expanded="${open === i}" title="${title} · ${esc(name)}">
					<span class="slot-label">${title}</span>
					<span class="ab-wrap">${a ? abilityImg(a) : `<span class="ab rand">${preserve ? "+" : "?"}</span>`}${p.slots[i] && p.slots[i] !== base ? gameImg(p.slots[i], "ab-hero") : ""}</span>
					<span class="cap">${esc(name)}</span></button>`;
			}).join("")}</div></div>
			${open !== null ? `<div class="hero-picker"><div class="row"><input class="small" aria-label="搜索英雄或技能" placeholder="${open === "hero" ? "搜索英雄" : "搜索英雄或技能"}">
				<button type="button" class="btn small ghost" data-close>收起</button></div><div class="picker shown well"></div></div>` : ""}
			${whole ? `<div class="skill-tuning">
				<label class="switch"><input type="checkbox" data-max ${p.maxLevel ? "checked" : ""}><span></span>${preserve ? "替换的技能直接满级" : "技能直接满级"}</label>
				${!team || p.slots.some(Boolean) ? `<details class="tune" ${expanded ? "open" : ""}><summary>调整冷却上限<small></small></summary><div class="cooldown-opts"></div></details>` : ""}
			</div>` : ""}`;
		if (open !== null) {
			const input = $(".hero-picker input", el);
			input.oninput = () => drawOptions(input.value.trim().toLowerCase());
			drawOptions("");
			input.focus({ preventScroll: true });
		}
		if (!whole) return;
		$("[data-max]", el).onchange = e => { p.maxLevel = e.target.checked; changed(); };
		const caps = $(".cooldown-opts", el);
		if (!caps) return;
		const syncCaps = () => {
			const n = team ? p.slots.filter((h, i) => h && p.cooldowns[i]).length : 0;
			$("summary small", el).textContent = team ? (n ? `已改 ${n} 项` : "默认") : p.cooldown ? `${p.cooldown} 秒` : "默认";
		};
		syncCaps();
		for (const i of team ? [0, 1, 2, 3] : [-1]) {
			if (team && !p.slots[i]) continue;
			const get = () => team ? p.cooldowns[i] : p.cooldown;
			const set = v => { if (team) p.cooldowns[i] = v; else p.cooldown = v; syncCaps(); changed(); };
			const row = document.createElement("div");
			const text = team ? slots[i] + "冷却上限" : "小技能冷却上限";
			row.innerHTML = `<label class="switch"><input type="checkbox" ${get() ? "checked" : ""}><span></span>${text}</label>
				<span class="cd" ${get() ? "" : "hidden"}>${timeInput(0.1, 600, 0.1, 1, "small")} 秒</span>`;
			caps.appendChild(row);
			$(".stepper input", row).setAttribute("aria-label", text + "（秒）");
			const control = stepper($(".stepper", row), set);
			control.set(get() || 0.5);
			$(".switch input", row).onchange = e => {
				$(".cd", row).hidden = !e.target.checked;
				set(e.target.checked ? control.get() : 0);
			};
		}
		if (!team) caps.insertAdjacentHTML("beforeend", '<small>只缩短 1–3 技能的冷却与充能，大招保持原样。</small>');
	}
	function drawOptions(q) {
		const all = open === "hero", current = all ? hero() : p.slots[open];
		const none = team ? (all ? "全部保留" : "保留原技能") : all ? "每次随机" : whole && !p.hero ? "保留原技能" : "跟随英雄";
		const buttons = eligible.map(([id, zh, en]) => {
			const ability = all ? null : window.ChaosHeroKits[id][open];
			const name = ability ? abilityName(ability) : zh;
			if (q && ![zh, en, name].join(" ").toLowerCase().includes(q)) return "";
			const art = ability ? `<span class="ab-wrap">${abilityImg(ability)}${gameImg(id, "ab-hero")}</span>` : gameImg(id, "kit-face");
			return `<button data-pick="${id}" aria-pressed="${current === id}" title="${esc(zh)}（${esc(en)}）">${art}${esc(name)}${ability ? `<small>${esc(zh)}</small>` : ""}</button>`;
		}).join("");
		const picker = $(".picker", el);
		picker.innerHTML = (q ? "" : `<button data-pick=""><span class="kit-face rand">${team ? "↶" : "?"}</span>${none}</button>`)
			+ (buttons || '<p class="sub">未找到匹配项</p>');
		picker.scrollTop = 0;
	}
	el.onclick = e => {
		const b = e.target.closest("[data-open], [data-pick], [data-close]");
		if (!b) return;
		if (b.dataset.open !== undefined) {
			const which = b.dataset.open === "hero" ? "hero" : +b.dataset.open;
			open = open === which ? null : which;
		} else {
			const id = b.dataset.pick;
			if (id !== undefined) {
				if (open === "hero") {
					if (!team) p.hero = id;
					p.slots = Array(4).fill(team ? id : "");
					if (team && !id) p.cooldowns.fill(0);
				} else {
					p.slots[open] = !team && id === p.hero ? "" : id;
					if (team && !id) p.cooldowns[open] = 0;
				}
				changed();
			}
			open = null;
		}
		draw();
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
	const toggle = (label, key) => {
		const f = document.createElement("label");
		f.className = "switch block";
		f.innerHTML = `<input type="checkbox" ${p[key] ? "checked" : ""}><span></span>${label}`;
		$("input", f).addEventListener("change", e => { p[key] = e.target.checked; changed(); });
		el.appendChild(f);
	};
	switch (id) {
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
					tile.title = on ? `${name}（点击去掉）` : `${name}（点击加入）`;
					tile.innerHTML = `<span class="art">${gameImg(item)}${gameImg("enhanced_arrow", "enh")}${on ? `<em>${icon("check")}</em>` : ""}</span><span class="name">${esc(name)}</span>`;
					tile.addEventListener("click", () => {
						p.items = on ? p.items.filter(x => x !== item) : window.ChaosMeleeItems.map(i => i[0]).filter(x => x === item || p.items.includes(x));
						draw(); changed();
					});
					grid.appendChild(tile);
				}
			};
			draw();
			el.appendChild(grid);
			const row = document.createElement("div");
			row.className = "toggle-row";
			el.appendChild(row);
			for (const [label, key] of [["加强版", "enhanced"], ["沉默", "silence"], ["缴械", "disarm"]]) {
				const f = document.createElement("label");
				f.className = "switch";
				f.innerHTML = `<input type="checkbox" ${p[key] ? "checked" : ""}><span></span>${label}`;
				$("input", f).addEventListener("change", e => { p[key] = e.target.checked; if (key === "enhanced") draw(); changed(); });
				row.appendChild(f);
			}
			break;
		}
		case "shrink":
			if (p.scale > 1) num("全员体型（倍）", "scale", 1.05, 3, 0.05);
			else num("全员体型（倍）", "scale", 0.1, 1, 0.05);
			break;
		case "plants_zombies": {
			if (whole && p.teams) { teamSkills(el, p, changed); break; }
			// The two sides' abilities as the game shows them, each with its cooldown.
			const [necro, forge] = [window.ChaosHeroKits.hero_necro, window.ChaosHeroKits.hero_forge];
			el.insertAdjacentHTML("beforeend", `
				<div class="kit-row">${kitWho("hero_necro", "僵尸")}${kitGroup([necro[1], necro[3]], "zombie")}</div>
				<div class="kit-row">${kitWho("hero_forge", "植物")}${kitGroup([forge[0]], "turret")}${kitGroup([forge[2]], "wall")}</div>`);
			bindCooldowns(el);
			break;
		}
		case "lash_kit": {
			const lash = window.ChaosHeroKits.hero_lash;
			el.insertAdjacentHTML("beforeend", `<div class="kit">${kitWho("hero_lash", "", true)}${kitGroup(lash.slice(0, 3), "cooldown", "小技能冷却", true)}
				<div class="kit-group well stack">${kitAbility(lash[3])}<small class="cd-note">大招冷却不变</small></div></div>`);
			bindCooldowns(el);
			break;
		}
		case "stealth": {
			const id = "upgrade_shadow_strike";
			el.innerHTML = `<div class="fx"><div class="fx-side well">
				<div class="fx-head"><span class="fx-icon">${itemArt(id, "normal")}</span>
					<div><b>暗影突袭</b><small>耐力 +3 · 额外生命 +350</small></div></div>
				<p class="sub">敌人靠近也不会显形。隐身近战可吸取子弹和元灵抗性，并造成持续伤害。</p>
				<div class="fx-row"><span>攻击、放技能或使用物品后重新隐身</span><label class="cd" data-key="reveal">${timeInput(0.5, 10, 0.5, 1, "small")}<span>秒</span></label></div>
				</div></div>`;
			$(".cd input", el).setAttribute("aria-label", "重新隐身时间（秒）");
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
					const original = `游戏 ${fxNum(game, unit)}${enhanced !== game ? " · 加强 " + fxNum(enhanced, unit) : ""}`;
					return `<div class="fx-row${extra ? " extra" : ""}" data-size-field="${field}" data-k="${stat}">
						<span>${title}<small>${original}</small></span>
						<label class="cd">${stepperHtml(min, max, step, step < 0.1 ? 2 : step < 1 ? 1 : 0, "small")}<span>${unit === "×" ? "倍" : unit}</span></label>
						<button type="button" class="btn xs link reset-stat" aria-label="还原${name}${label}"></button></div>`;
				};
				const scale = fx.values.find(v => v[0] === "ModelScaleGrowth");
				return `<section class="fx-side well size-card" data-side="${key}">
					<div class="fx-head"><span class="fx-icon">${gameImg(item)}</span>
						<div><b>${name}</b><small>${key === "giant" ? "抗性与近战伤害" : "移速与射速"}</small></div>
						<strong class="scale-value"></strong></div>
					<div class="scale-control">${row(scale)}</div>
					<div class="size-stats"></div>
					<details class="tune"><summary>微调${name}属性<small></small></summary>
						${fx.values.filter(v => v !== scale).map(v => row(v)).join("")}
						${(fx.extras || []).map(v => row(v, true)).join("")}
					</details></section>`;
			};
			el.innerHTML = (whole ? "" : '<p class="sub">触发时随机分配两队，事件结束后恢复。</p>')
				+ `<div class="fx two">${window.ChaosSizeSides.map(card).join("")}</div>`;
			for (const side of window.ChaosSizeSides) {
				const { key, name, item } = side, fx = window.ChaosEffectItems[item], vals = p[key];
				const panel = $(`[data-side="${key}"]`, el);
				const refresh = () => {
					$(".scale-value", panel).textContent = Math.round(vals.ModelScaleGrowth * 100) + "%";
					$(".size-stats", panel).textContent = sideStats(p, side).join(" · ");
					const n = window.ChaosSizeChanges(p).filter(c => c.key === key && c.stat !== "ModelScaleGrowth").length;
					$("summary small", panel).textContent = n ? `已改 ${n} 项` : "";
				};
				for (const r of $$(".fx-row", panel)) {
					const k = r.dataset.k, base = window.ChaosRuleParams.giants_tiny[key][k];
					const [, label, unit, game] = [...fx.values, ...(fx.extras || [])].find(v => v[0] === k);
					const sw = $(".switch input", r), reset = $(".reset-stat", r);
					$(".stepper input", r).setAttribute("aria-label", name + label + "（" + (unit === "×" ? "倍" : unit) + "）");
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
						reset.textContent = base ? `还原为 ${statText(base, unit)}` : sw ? "还原为关闭" : "还原为 0%";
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
		return unit === "×" ? `×${v}` : unit === "%" ? `${v}%` : `+${v} ${unit}`;
	}
	// Ability-kit pieces: a hero, a group of abilities with a cooldown setting bound to p[key].
	function kitWho(hero, role, big) {
		return `<div class="kit-who${big ? " big" : ""}">${gameImg(hero, "kit-face")}<b>${role || esc(heroZh(hero))}</b>${role ? `<small>${esc(heroZh(hero))}</small>` : ""}</div>`;
	}
	function kitAbility(id, cap) {
		return `<figure class="abil"><span class="ab-wrap">${abilityImg(id)}</span><figcaption class="cap">${esc(cap || abilityName(id))}</figcaption></figure>`;
	}
	function kitGroup(ids, key, label = "冷却", stack = false) {
		return `<div class="kit-group well${stack ? " stack" : ""}"><div class="kit-abils">${ids.map(id => kitAbility(id)).join("")}</div>
			<label class="cd" data-key="${key}"><span>${label}</span>${timeInput(0.5, 120, 0.5, 1, "small")}<span>秒</span></label></div>`;
	}
	function bindCooldowns(box) {
		$$(".cd", box).forEach(c => stepper($(".stepper", c), v => { p[c.dataset.key] = v; changed(); }).set(p[c.dataset.key]));
	}
}
// A custom mode's items, picked from the shop as the game lays it out: a tab per category, a row
// per tier (5: the legendaries); each item once.
const ITEM_TEAMS = [["both", "两队"], ["amber", "隐王"], ["sapphire", "源母"]];
const ITEM_CATS = [["weapon", "武器"], ["vitality", "生命"], ["spirit", "元灵"], ["legend", "传说"]];
const itemCategory = it => it.tier === 5 ? "legend" : it.cat;
const tierName = t => t === 5 ? "传说" : `T${t}`;
let itemPickCat = "weapon", itemQuery = "";
// An item's picture, with the shop's mark for an enhanced or corrupted one.
const itemArt = (id, version) => {
	const it = window.ChaosItems[id] || {};
	return `${it.icon ? `<img class="gimg" src="game-image/${it.icon}" alt="" onerror="this.remove()">` : ""}${version === "corrupted" ? gameImg("corrupted_frame", "cframe") : ""}${version === "enhanced" ? `<i class="eglow"></i>${gameImg("enhanced_arrow", "enh")}` : ""}`;
};
function renderItemPicker() {
	const added = new Set((draft.items || []).map(e => e.item));
	const items = Object.entries(window.ChaosItems).filter(([, it]) => itemQuery ? it.name.includes(itemQuery) : itemCategory(it) === itemPickCat);
	$("#itemPick").innerHTML = `${segmented("cat", ITEM_CATS.map(([c, n]) => [c, n, `cat-${c}`]), itemQuery ? null : itemPickCat, "ip-tabs")}
		${!items.length ? '<p class="sub">没找到物品，换个名字试试。</p>' : ""}
		${[1, 2, 3, 4, 5].filter(t => items.some(([, it]) => it.tier === t)).map(t => `<div class="ip-row"><b>${tierName(t)}</b><div>${items.filter(([, it]) => it.tier === t).map(([id, it]) =>
			`<button type="button" class="ip-item cat-${it.cat}" data-item="${id}" ${added.has(id) ? "disabled title=\"已经加过了\"" : `title="${esc(it.name)}"`}><span class="art">${itemArt(id)}</span><span class="name">${esc(it.name)}</span></button>`).join("")}</div></div>`).join("")}`;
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
			<small>游戏里 ${game}${unit}<em>${on && v !== game ? "已改" : ""}</em></small></span>
			<label class="cd"${on ? "" : " hidden"}>${(unit === "秒" ? timeInput : stepperHtml)(-100000, 100000, step, step < 1 ? 2 : 0, "small")}<span>${esc(unit)}</span></label></div>`;
	}).join("");
	return `${rows ? `<details class="tune" data-tune="stats"><summary>微调物品属性<small></small></summary>${rows}</details>` : ""}
		${it.fixed.length ? `<details class="fx-other"><summary>照游戏原样，不能改（${it.fixed.length} 项）</summary><ul>${it.fixed.map(([l, v]) => `<li>${esc(l)} ${esc(v)}</li>`).join("")}</ul></details>` : ""}`;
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
	{ key: "interval", label: "事件间隔（秒）", min: 10, max: 1800, step: 5 },
	{ key: "first", label: "开局后首次触发（秒）", min: 1, max: 1800, step: 5 },
	{ key: "boost", label: "未出现事件加成（倍）", min: 1, max: 10, step: 0.5, decimals: 1, tip: "本局还没出现过的事件被抽中的机会乘上这个倍数，出现过的逐次降低" },
];
function renderRandom() {
	const m = draft, box = $("#randomBody");
	if (!m.random.on && !m.bonus.on) {
		box.replaceChildren();
		return;
	}
	const boost = TIMING.find(f => f.key === "boost");
	box.innerHTML = `<div class="pool-tools"><b>可抽事件</b>
		<button class="btn small ghost" id="poolAll">全选</button><button class="btn small ghost" id="poolNone">清空</button>
		<button class="btn small" id="weights" aria-expanded="false">${icon("sliders")}调整权重</button></div>
		<div id="weightOptions" hidden>
			<label class="field"><span title="${boost.tip}">${boost.label}</span>${stepperHtml(boost.min, boost.max, boost.step, boost.decimals)}</label>
			<p class="sub">百分比是基础权重占比，实际抽取会避开冲突，并优先照顾还没出现过的事件。</p>
		</div>
		<p class="pool-warning" role="status" hidden>没有可抽取的事件。勾选事件或点「全选」恢复。</p>
		<div class="pool"></div>`;
	stepper($("#weightOptions .stepper"), v => { m.random.boost = v; renderRecipe(); }).set(m.random.boost);
	$("#weights").onclick = e => {
		const open = box.classList.toggle("show-weights");
		$("#weightOptions").hidden = !open;
		e.currentTarget.setAttribute("aria-expanded", open);
	};
	box.classList.remove("show-weights");
	const rows = [];
	const events = window.ChaosEvents.map(e => ({ e, blocked: poolBlock(m, e.id) }));
	events.sort((a, b) => Number(!!a.blocked) - Number(!!b.blocked));
	for (const { e, blocked } of events) {
		const p = m.random.pool[e.id];
		const row = document.createElement("div");
		row.className = `prow cat-${e.cat}`;
		const settable = !blocked && e.id !== "shrink" && window.ChaosRuleParams[e.id];
		row.innerHTML = `<label class="switch"><input type="checkbox" ${!blocked && p.enabled && p.weight ? "checked" : ""} ${blocked ? "disabled" : ""}><span></span></label>
			<div class="name"><i></i><div><b>${esc(e.title)}</b><small>${esc(blocked || e.desc)}</small></div>${settable ? `<button type="button" class="btn small icon ghost pool-set" title="调整${esc(e.title)}" aria-expanded="false">${icon("sliders")}</button>` : ""}</div>
			${stepperHtml(0, 100, 1, 0, "small")}
			<div class="chance"><em></em><div class="bar"><i></i></div></div>`;
		let pbox = null;
		// Events with settings (the same ones as when they're a rule) open them under the row.
		if (settable) {
			pbox = document.createElement("div");
			pbox.className = `pool-params params cat-${e.cat}`;
			pbox.hidden = true;
			$(".pool-set", row).addEventListener("click", () => {
				pbox.hidden = !pbox.hidden;
				$(".pool-set", row).setAttribute("aria-expanded", !pbox.hidden);
				if (!pbox.hidden && !pbox.childElementCount) renderParams(pbox, e.id, m, renderRecipe);
			});
		}
		const on = $("input[type=checkbox]", row);
		on.setAttribute("aria-label", e.title);
		$(".stepper input", row).setAttribute("aria-label", e.title + "权重");
		const weight = stepper($(".stepper", row), v => { p.weight = v; enable(v > 0); update(); });
		weight.set(p.weight); weight.disable(!!blocked);
		function enable(enabled) {
			p.enabled = on.checked = enabled;
			if (enabled && !p.weight) { p.weight = 10; weight.set(p.weight); }
		}
		on.addEventListener("change", () => { enable(on.checked); update(); });
		rows.push({ p, row, blocked, enable });
		$(".pool", box).appendChild(row);
		if (pbox) $(".pool", box).appendChild(pbox);
	}
	for (const b of [$("#poolAll"), $("#poolNone")]) b.onclick = () => {
		for (const r of rows) if (!r.blocked) r.enable(b.id === "poolAll");
		update();
	};
	function update() {
		renderRecipe();
		$(".pool-warning", box).hidden = !!availableEvents(m).length;
		const live = r => !r.blocked && r.p.enabled && r.p.weight > 0;
		const total = rows.reduce((s, r) => s + (live(r) ? r.p.weight : 0), 0);
		for (const r of rows) {
			const share = live(r) && total ? r.p.weight / total : 0;
			r.row.classList.toggle("off", !share);
			$("em", r.row).textContent = r.blocked || (share ? `${(share * 100).toFixed(1)}%` : "不会出现");
			$(".bar i", r.row).style.width = `${share * 100}%`;
		}
	}
	update();
}
// ── 对局 ──────────────────────────────────────────────────────
// The match: a header, the two teams' heroes on the sides, and the map in the middle with
// heroes, troopers, neutral camps and buildings where they are (the plugin's state, every second).
let live = null, liveAt = 0, liveStep = 250, focusSlot = null;
const TEAM_NAME = { amber: "隐王", sapphire: "源母" };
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
let floorFor = null;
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
	$("#mapMarks").setAttribute("viewBox", [x, y, w, h].map(v => +v.toFixed(1)).join(" "));
	$("#liveMapBox").style.setProperty("--map-aspect", (w / h).toFixed(4));
}

/// The minimap the way the game shows it: streets dark, buildings (the holes inside the map, as
/// opposed to the outside, found by filling in from the edges) a lighter grey. The picture is cut
/// to the map, and the markers' drawing with it, so the map fills its box.
function paintFloor(map) {
	if (floorFor === map) return;
	floorFor = map;
	const canvas = $("#mapFloor"), c = canvas.getContext("2d");
	c.clearRect(0, 0, canvas.width, canvas.height);
	cropMap(0, 0, 1000, 1000);
	if (!MAPS[map]) return;
	const im = new Image();
	im.onload = () => {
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
			const want = -p.yaw;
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

function drawMap() {
	const [x0, y0, x1, y1] = live.bounds || DEFAULT_BOUNDS;
	// World to the 1000×1000 drawing: north up.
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
			out += img(CAMP_ICON[m.kind], x, y, m.kind === "shop" ? 56 : 50);
		}
	} else {
		for (const c of campsOf(live.camps || [])) {
			const [x, y] = at(c.x, c.y);
			out += img("npc_marker_neutral_psd", x, y, 46);
		}
	}
	for (const [vx, vy] of live.eventVaults || []) {
		const [x, y] = at(vx, vy);
		out += `<g><title>迷失者狂欢 · 迷失者抉择</title>${img(CAMP_ICON.vault, x, y, 62)}</g>`;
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
const heroLabel = p => (p.heroId && window.ChaosHeroes.find(h => h[0] === p.heroId)?.[1]) || p.hero || "选择英雄中";
const souls = n => n >= 1000 ? `${(n / 1000).toFixed(1)}k` : String(n ?? 0);
/// A player's row in the scoreboard: what stays the same from one state to the next. fillPlayerRow puts
/// in the rest, so the row stays the same element and its health bar can glide.
function playerRow(p) {
	const dead = p.alive === false;
	const status = live.room?.phase === "practice" && p.participant ? (p.ready ? "已准备" : "未准备") : "";
	const pic = (p.heroId && gameImg(p.heroId, "hero-pic")) || `<span class="hero-pic"></span>`;
	return `<div class="p-row ${p.team} ${dead ? "dead" : ""}" data-slot="${p.slot}">
		<div class="p-por">${pic}${dead ? "<b></b>" : ""}<em hidden></em><div class="p-hp"><i></i></div></div>
		<div class="p-main">
			<div class="p-name"><b>${esc(p.name)}</b>${p.bot ? "<small>BOT</small>" : status ? `<small class="${p.ready ? "is-ready" : ""}">${status}</small>` : ""}</div>
			<div class="p-hero">${esc(heroLabel(p))}</div>
		</div>
		<span class="p-kda"></span><span class="p-souls"></span>
		<span class="p-act"><button class="btn xs icon" data-player="${p.slot}" data-act="team" title="换到另一队">${icon("swap")}</button><button class="btn xs icon" data-player="${p.slot}" data-act="kick" title="踢出">${icon("x")}</button></span>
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
	setText(el.querySelector(".p-kda"), `${p.kills ?? 0}/${p.deaths ?? 0}/${p.assists ?? 0}`);
	setText(el.querySelector(".p-souls"), souls(p.souls));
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
		box.innerHTML = `<div class="score-top"><b class="amber">${TEAM_NAME.amber}</b><span class="k amber"></span><i>:</i><span class="k sapphire"></span><b class="sapphire">${TEAM_NAME.sapphire}</b></div>`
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
	setText(la, `${souls(sa)} 魂`);
	setText(ls, `${souls(ss)} 魂`);
	setText(mid, lead ? `${TEAM_NAME[lead > 0 ? "amber" : "sapphire"]}领先 ${souls(Math.abs(lead))}` : "魂持平");
}

/// The scoreboard: the score, then each team's players (by slot: rows stay put while the numbers change).
function renderTeams() {
	const teams = { amber: [], sapphire: [] };
	for (const p of live.players) teams[p.team]?.push(p);
	renderScore(teams.amber, teams.sapphire);
	for (const [side, el] of [["amber", $("#teamAmber")], ["sapphire", $("#teamSapphire")]]) {
		const list = teams[side].sort((a, b) => a.slot - b.slot);
		syncKeyed(el, [
			{ key: "head", shape: `<div class="team-head"><b>${TEAM_NAME[side]}</b><span>杀/死/助</span><span>魂</span></div>` },
			...(list.length
				? list.map(p => ({ key: `p${p.slot}`, shape: playerRow(p), fill: c => fillPlayerRow(c, p) }))
				: [{ key: "none", shape: `<div class="team-none">还没有玩家</div>` }]),
		]);
	}
	const rest = live.players.filter(p => p.team === "none");
	const html = rest.length ? `未分队：${rest.map(p => `<span>${esc(p.name)}<button class="btn xs icon ghost" data-player="${p.slot}" data-act="kick" title="踢出">${icon("x")}</button></span>`).join("")}` : "";
	if ($("#unassigned")._html !== html) $("#unassigned").innerHTML = $("#unassigned")._html = html;
}

function renderLive() {
	$("#liveEmpty").hidden = !!live;
	$("#liveBody").hidden = !live;
	if (!live) return;
	$("#page-live").style.setProperty("--step", `${Math.round(liveStep * 1.2)}ms`);
	const m = modeById(live.mode);
	$("#liveMode").textContent = m ? m.title : live.mode;
	$("#liveMap").textContent = mapLabel(live.map);
	const bots = live.players.filter(p => p.bot).length;
	$("#liveCount").textContent = `${live.players.length - bots} 人${bots ? ` + ${bots} 机器人` : ""}`;
	const ev2 = id => EVENTS[id] || { title: id, cat: "ability" };
	$("#bonusList").innerHTML = live.bonus.length
		? live.bonus.map(b => `<li class="cat-${ev2(b.id).cat}"><b>${esc(ev2(b.id).title)}</b> <span>${fmtTime(b.left)}</span></li>`).join("")
		: `<li class="none">无</li>`;
	renderTeams();
	paintFloor(live.map);
	drawMap();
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
		let label = "等待阶段 · 聊天输入 .r", name = room.starting ? "全员已准备，即将重开" : `${ready} / ${total} 已准备`;
		let progress = total ? ready / total : 0;
		if (room.phase === "loading") {
			label = "等待加载";
			name = `${room.loaded} / ${room.total} 已加载`;
			progress = room.total ? room.loaded / room.total : 0;
		} else if (room.phase === "results") {
			label = "对局结束";
			name = `${room.left} 秒后返回等待阶段`;
			progress = room.left / room.total;
		} else if (room.phase === "warmup") {
			label = "热身 · 可换英雄";
			name = `${fmtTime(room.left)} 后开始`;
			progress = room.left / Math.max(1, m?.match?.warmup || 25);
		}
		$("#nowLabel").textContent = label;
		$("#nowTitle").textContent = name;
		$("#nowTitle").className = "now-title";
		$("#nowBar").style.width = `${Math.min(100, progress * 100)}%`;
	} else if (ev) {
		const e = EVENTS[ev.id] || { title: ev.id, cat: "ability" };
		$("#nowLabel").textContent = ev.total > 0 ? `${live.paused ? "已暂停" : "当前事件"} · ${fmtTime(ev.left)}` : "当前事件";
		$("#nowTitle").textContent = e.title;
		$("#nowTitle").className = `now-title cat-${e.cat}`;
		$("#nowBar").style.width = ev.total > 0 ? `${Math.min(100, 100 * ev.left / ev.total)}%` : "0";
	} else {
		$("#nowLabel").textContent = live.next != null ? `首次触发 · ${fmtTime(live.next)}` : "当前事件";
		$("#nowTitle").textContent = m && !m.random.on ? "未开启定时事件" : "等待随机事件";
		$("#nowTitle").className = "now-title";
		const total = live.nextTotal || m?.random.first;
		$("#nowBar").style.width = live.next != null && total ? `${Math.min(100, 100 * live.next / total)}%` : "0";
	}
	$$("#bonusList li span").forEach((s, i) => s.textContent = fmtTime(live.bonus[i].left));
	$("#mapIdle").hidden = !(live.idle || Date.now() - liveAt > 5000);
}

setInterval(() => {
	if (!live) return;
	live.uptime++;
	// New plugins supply the match-clock values. Only interpolate legacy and mock feeds.
	if (live.paused == null) {
		if (live.event && --live.event.left <= 0) live.event = null;
		if (live.next != null && live.next > 0) live.next--;
		for (const b of live.bonus) b.left = Math.max(0, b.left - 1);
	}
	if ($("#page-live").classList.contains("active")) tickLive();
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
		if (b.dataset.act === "kick" && !await confirmBox("踢出玩家", `把 ${p.name} 踢出服务器？`, "踢出", true)) return;
		host.send({ type: "player", act: b.dataset.act, slot: p.slot });
		return;
	}
});
$("#mapPerspective").addEventListener("click", e => {
	const b = e.target.closest("button[data-team]");
	if (!b) return;
	mapTeam = +b.dataset.team;
	pressOne($("#mapPerspective"), b);
	if (live) drawMap();
});
// A bot menu item closes the menu.
$$(".live-actions .menu-list button").forEach(b => b.addEventListener("click", () => b.closest("details").open = false));
$("#restartMatch").addEventListener("click", async () => {
	if (await confirmBox("重开地图", "回到等待阶段，所有人需重新准备。", "重开"))
		run("chaos_restart");
});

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
				setStatus(`已发送触发请求 · ${ev.title}`);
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
		const len = rec ? `<span class="rec">● 录制中</span>` : x.seconds != null ? fmtTime(x.seconds) : `<span class="faint" title="服务器异常退出时可能没录完">未完成</span>`;
		const get = desktop
			? `<button class="btn small ghost" data-replay="reveal" title="在文件夹中显示">${icon("folder")}</button>`
			: `<a class="btn small ghost" href="api/replay?name=${encodeURIComponent(x.name)}" download title="下载">${icon("download")}</a>`;
		return `<div class="replay" data-name="${esc(x.name)}">
			<b>${esc(when)}</b><span>${esc(map)}</span><span>${len}</span><span>${fmtSize(x.size)}</span>
			<span class="acts">${get}<button class="btn small ghost" data-replay="delete" title="删除"${rec ? " disabled" : ""}>${icon("trash")}</button></span>
		</div>`;
	}).join("") : `<p class="hint">还没有录像。</p>`;
}
$("#recordOn").addEventListener("change", e => host.send({ type: "setRecord", on: e.target.checked }));
$("#replayDays").addEventListener("change", async e => {
	const days = +e.target.value, older = days && replays?.list.filter(x => x.modified < Date.now() / 1000 - days * 86400).length;
	if (older && !await confirmBox("录像保留时间", `改成保留 ${days} 天后，现有的 ${older} 个更早的录像会马上删除。`, "删除并保存", true)) { e.target.value = String(replays.keepDays); return; }
	host.send({ type: "setReplayDays", days });
});
$("#replayList").addEventListener("click", async e => {
	const b = e.target.closest("[data-replay]");
	if (!b) return;
	const name = b.closest("[data-name]").dataset.name;
	if (b.dataset.replay === "reveal") host.send({ type: "revealReplay", name });
	else if (await confirmBox("删除录像", `删除 ${name}？删除后不能恢复。`, "删除", true)) host.send({ type: "deleteReplay", name });
});

// ── 设置 ──────────────────────────────────────────────────────
const form = $("#serverForm");
const port = stepper($("[name=port]").parentElement);
function fillSettings(s) {
	for (const k of ["name", "deadlockDir"]) form.elements[k].value = s[k] ?? "";
	directPort = s.port ?? 27015;
	port.set(directPort);
	setDevMode(!!s.devMode);
	fillRoom({ map: s.map || "dl_midtown", maxPlayers: s.maxPlayers ?? 12, password: s.password || "", sdr: s.sdr !== false });
}
form.addEventListener("submit", e => {
	e.preventDefault();
	const v = k => form.elements[k].value;
	if (/["\r\n]/.test(v("name"))) { $("#serverStatus").textContent = "服务器名称不能包含英文双引号或换行"; return; }
	directPort = port.get();
	setSdr(room.sdr, false);
	host.send({ type: "saveSettings", data: { name: v("name").trim(), port: directPort, deadlockDir: v("deadlockDir").trim() } });
});

const network = setupNetwork();

// ── Messages from the app ─────────────────────────────────────
host.on(m => {
	switch (m.type) {
		case "state": setState(m.state, m.detail); break;
		case "connect": setConnect(m.command); break;
		case "log": appendLog(m.entries); break;
		case "progress": case "status": setStatus(m.text); break;
		case "versions": $("#versions").textContent = `v${m.app}`; break;
		case "banner": showBanner(m.text, m.tone, m.seconds); break;
		case "settings": fillSettings(m.data); network.setRegion(m.data.relay); break;
		case "relay": network.setRegion(m.region); break;
		case "network": network.receive(m); break;
		case "serverStatus": $("#serverStatus").textContent = m.text; break;
		case "readiness": renderReadiness(m.items); break;
		case "replays": replays = m; renderReplays(); break;
		case "modeError":
			if (pendingSave && m.request === pendingSave.request) saveFailed(m.text);
			else showBanner(m.text, "danger", 8);
			break;
		case "modes": {
			const previous = modeById(selectedId);
			modes = (m.custom || []).map(withParams);
			// A different panel may have deleted the mode while a quiet save was queued.
			if (sideSaveTimer && !modeById(sideMode?.id)) {
				clearTimeout(sideSaveTimer);
				sideSaveTimer = null;
			}
			// selected is the last mode the server started. A save reply must not
			// overwrite the host's current selection or rebuild an unrelated editor.
			if (!modeById(selectedId)) selectedId = modeById(m.selected) ? m.selected : modes[0]?.id;
			// Another open panel can also change this mode. Keep our own unflushed
			// controls intact, otherwise pick up its changes on the next launch.
			if (!sideSaveTimer && JSON.stringify(previous) !== JSON.stringify(modeById(selectedId))) sideBuiltFor = null;
			renderModeGrid();
			renderSide();
			renderModeList();
			// Saves are broadcast to every panel. Only our own outstanding save
			// can navigate, and only if the user hasn't continued editing.
			if (m.edit && m.edit === pendingSave?.id && m.request === pendingSave.request && modeById(m.edit)) {
				const sent = pendingSave;
				clearTimeout(sent.timer);
				pendingSave = null;
				savedDraft = sent.value;
				if (lastDraft !== sent.value) trackDraft();
				else if (sent.use) useMode(m.edit);
				else {
					savedDraft = lastDraft = JSON.stringify(draft);
					undoSteps.length = 0;
					renderEditor(false);
					$("#mStatus").textContent = m.status || "已保存";
				}
			}
			break;
		}
		case "current": currentId = m.mode; renderModeGrid(); renderSide(); renderModeList(); break;
		case "live": {
			// The time between states sets how long markers glide (a little longer, so they never stop between states).
			const now = Date.now(), gap = now - liveAt;
			if (live && gap < 2000) {
				liveStep = 0.8 * liveStep + 0.2 * gap;
			}
			live = m.live;
			liveAt = now;
			if ($("#page-live").classList.contains("active")) renderLive();
			break;
		}
		case "confirmClose":
			confirmBox("关闭 Chaoslock", warnOnClose ? "关闭会丢失未保存的玩法并停止服务器。" : "服务器正在运行，关闭窗口会同时停止服务器。", "关闭", true)
				.then(ok => ok && host.send({ type: "closeConfirmed" }));
			break;
	}
});
setState("stopped");
host.send({ type: "ready" });
