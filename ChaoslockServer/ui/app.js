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
const EVENTS = Object.fromEntries(window.ChaosEvents.map(e => [e.id, e]));
const icon = id => `<svg class="ic"><use href="#i-${id}"/></svg>`;
// A picture from the player's own game files (the app serves game-image/…); hidden if it can't be had.
const gameImg = (id, cls = "gimg") => window.ChaosGameImages[id]
	? `<img class="${cls}" src="game-image/${window.ChaosGameImages[id]}" alt="" onerror="this.remove()">` : "";
const fmtTime = s => { s = Math.max(0, Math.round(s)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, x = s % 60; return (h ? `${h}:${String(m).padStart(2, "0")}` : `${m}`) + `:${String(x).padStart(2, "0")}`; };

// ── Pages ─────────────────────────────────────────────────────
async function showPage(page) {
	if ($("#page-" + page).classList.contains("active")) return;
	if ($("#page-modes").classList.contains("active") && !await leaveDraft()) return;
	if (page === "modes" && sideMode) {
		if (sideSaveTimer) saveSide();
		editMode(selectedId, sideMode);
	}
	$$("#nav button").forEach(b => b.classList.toggle("active", b.dataset.page === page));
	$$(".page").forEach(s => s.classList.toggle("active", s.id === "page-" + page));
	if (page === "live") renderLive();
}
$$("#nav button").forEach(b => b.addEventListener("click", () => showPage(b.dataset.page)));
$$("[data-goto]").forEach(b => b.addEventListener("click", () => showPage(b.dataset.goto)));
$("#toModes").addEventListener("click", () => showPage("modes"));

let devMode = false;
function setDevMode(on) {
	devMode = on;
	$("#devMode").checked = on;
	$$("[data-dev]").forEach(el => el.hidden = !on);
	if (!on && $("#page-advanced").classList.contains("active")) showPage("settings");
}
$("#devMode").addEventListener("change", e => { setDevMode(e.target.checked); host.send({ type: "setDevMode", on: e.target.checked }); });

$$("#advTabs button").forEach(b => b.addEventListener("click", () => {
	$$("#advTabs button").forEach(x => x.classList.toggle("active", x === b));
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
	renderSide();
}
$("#stopBtn").addEventListener("click", async () => {
	if (await confirmBox("停止服务器", "所有玩家会被断开，当前对局结束。", "停止")) host.send({ type: "stop" });
});

let invitation = "", copyTimer;
function setConnect(command) {
	invitation = command || "";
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
function dialog(title, text, { ok = "确定", cancel = "取消", input = null, readonly = false } = {}) {
	$("#modalTitle").textContent = title;
	$("#modalText").textContent = text;
	$("#modalOk").textContent = ok;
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
const confirmBox = (title, text, ok) => dialog(title, text, { ok });

let bannerTimer;
function showBanner(text, tone, seconds) {
	$("#bannerText").textContent = text;
	$("#banner").className = "banner" + (tone === "accent" ? " accent" : "");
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
	return { get: () => +input.value, set: v => { input.value = (+v).toFixed(dec); }, disable: d => { input.disabled = down.disabled = up.disabled = d; } };
}
const stepperHtml = (min, max, step = 1, decimals = 0, cls = "") =>
	`<span class="stepper ${cls}" data-min="${min}" data-max="${max}" data-step="${step}" data-decimals="${decimals}"><button type="button">−</button><input inputmode="decimal"><button type="button">+</button></span>`;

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
		case "stealth": return `所有人隐身，攻击后 ${p.reveal} 秒重新隐身`;
		case "melee_fists": {
			const lock = [p.silence && "沉默", p.disarm && "缴械"].filter(Boolean).join("和");
			return `物品换成 ${p.items.length} 件${p.enhanced ? "加强版" : ""}近战装备${lock ? `，同时被${lock}` : ""}`;
		}
		default: return EVENTS[id].desc;
	}
}
// Every mode carries every rule's settings; ones saved before a setting existed get its default.
function withParams(m) {
	m.params = Object.fromEntries(Object.entries(window.ChaosRuleParams).map(([k, v]) => [k, { ...structuredClone(v), ...(m.params?.[k] || {}) }]));
	// Rebuild cached values against today's item definitions, keeping explicit overrides.
	for (const e of m.items || []) {
		const it = window.ChaosItems[e.item];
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
function modeDescription(m) {
	if (!m.builtIn) return m.desc || m.rules.map(id => EVENTS[id]?.title).filter(Boolean).join(" · ");
	if (m.id !== "chaos") return m.desc;
	return [m.random.on && `每 ${m.random.interval} 秒触发随机事件`, m.bonus.on && "击败 Boss 追加事件"].filter(Boolean).join("，") || "随机和额外事件均已关闭";
}

// 开局: mode cards and the side panel
function renderModeGrid() {
	const grid = $("#modeGrid");
	grid.textContent = "";
	for (const m of modes) {
		const card = document.createElement("button");
		card.className = "mode" + (m.id === selectedId ? " selected" : "") + (m.id === currentId ? " current" : "");
		card.setAttribute("aria-pressed", m.id === selectedId);
		card.innerHTML = `<div class="mode-top"><b>${esc(m.title)}</b>${m.id === currentId ? `<em class="badge live">进行中</em>` : !m.builtIn ? `<em class="badge custom">自定义</em>` : m.adjusted ? `<em class="badge custom">已调整</em>` : ""}</div>
			<p>${esc(modeDescription(m))}</p>`;
		card.addEventListener("click", () => {
			if (m.id === selectedId) return;
			if (sideSaveTimer) saveSide();
			selectedId = m.id;
			$$(".mode", grid).forEach(c => {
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
function renderSide() {
	if (!modeById(selectedId)) return;
	if (sideBuiltFor !== selectedId) buildSideSettings(modeById(selectedId));
	const m = sideMode;
	$("#sideTitle").textContent = m.title;
	const b = $("#launch"), hint = $("#launchHint");
	const busy = ["preparing", "loading", "stopping"].includes(serverState);
	b.disabled = busy;
	$("#roomHint").hidden = !serverUp && serverState !== "loading";
	const active = serverUp && m.id === currentId;
	const [art, text] = !serverUp ? ["play", serverState === "failed" ? "重新开服" : "开服"]
		: active ? ["activity", "查看对局"] : ["swap", "切换玩法"];
	b.innerHTML = `${icon(art)}<span>${text}</span>`;
	hint.textContent = active && $("#sideSettings").open ? "玩法改动将在下次使用时生效"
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
	for (const r of m.rules.filter(r => window.ChaosRuleParams[r])) {
		const g = group(EVENTS[r].title, EVENTS[r].cat);
		const p = document.createElement("div");
		p.className = "params";
		g.appendChild(p);
		renderParams(p, r, m, changed);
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
		stepper($(".stepper", field(timing, f.label, stepperHtml(f.min, f.max, f.step))), v => { m.random[f.key] = v; changed(); }).set(m.random[f.key]);
	// Events in the pool that have settings, each folded until opened.
	const pooled = availableEvents(m).filter(e => window.ChaosRuleParams[e.id]);
	for (const e of pooled) {
		const d = document.createElement("details");
		d.className = `side-sub cat-${e.cat}`;
		d.innerHTML = `<summary>${esc(e.title)}</summary><div class="params"></div>`;
		d.addEventListener("toggle", () => { const p = $(".params", d); if (d.open && !p.childElementCount) renderParams(p, e.id, m, changed); });
		timing.appendChild(d);
	}
	const bonus = group("");
	toggle(bonus, "Boss 额外事件", () => m.bonus.on, v => { m.bonus.on = v; duration.hidden = !v; });
	const duration = field(bonus, "持续时间（秒）", stepperHtml(10, 1800, 10));
	duration.hidden = !m.bonus.on;
	stepper($(".stepper", duration), v => { m.bonus.duration = v; changed(); }).set(m.bonus.duration);
	const match = group("对局");
	stepper($(".stepper", field(match, "热身时长（秒）", stepperHtml(0, 600, 5))), v => { m.match.warmup = v; changed(); }).set(m.match.warmup);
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
	if (sideMode.builtIn) sideMode.adjusted = true;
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
	$("#roomMap").value = room.map;
	roomPlayers.set(room.maxPlayers);
	$("#roomPassword").value = room.password;
	setSdr(room.sdr !== false, false);
}
let directPort = 27015;
function setSdr(on, save = true) {
	room.sdr = on;
	$$("#sdrSeg button").forEach(b => {
		const selected = (b.dataset.sdr === "1") === on;
		b.classList.toggle("on", selected);
		b.setAttribute("aria-pressed", selected);
	});
	$("#sdrHint").textContent = on ? "" : `跨网络直连需确保 UDP ${directPort} 可达`;
	if (save) saveRoom();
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
	if (await confirmBox(`切换到「${m.title}」？`, "当前对局将结束，所有玩家留在房间内。", "切换并重开") && serverUp)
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

// 玩法: list and editor
function renderModeList() {
	const list = $("#modeList");
	const item = m => `<button class="mitem${m.id === editId ? " active" : ""}" data-id="${m.id}">${m.builtIn ? icon("lock") : icon("layers")}<span>${esc(m.title)}</span>${m.id === currentId ? `<em class="badge live">进行中</em>` : ""}</button>`;
	const builtIn = modes.filter(m => m.builtIn), custom = modes.filter(m => !m.builtIn);
	const restore = deletedBuiltIns ? `<button class="mitem restore" id="restoreModes">${icon("refresh")}<span>恢复 ${deletedBuiltIns} 个删除的内置玩法</span></button>` : "";
	list.innerHTML = `<div class="list-group">内置</div>${builtIn.map(item).join("")}${restore}
		<div class="list-group">我的玩法</div>${custom.map(item).join("")}
		<button class="mitem new" id="newMode">${icon("plus")}<span>新建玩法</span></button>`;
	$$(".mitem[data-id]", list).forEach(b => b.addEventListener("click", async () => {
		if (b.dataset.id !== editId && await leaveDraft()) editMode(b.dataset.id);
	}));
	$("#newMode").addEventListener("click", async () => { if (await leaveDraft()) newMode(); });
	$("#restoreModes")?.addEventListener("click", () => host.send({ type: "restoreModes" }));
}
let deletedBuiltIns = 0;
function newMode() {
	const names = new Set(modes.map(m => m.title));
	let title = "新玩法";
	for (let n = 2; names.has(title); n++) title = `新玩法 ${n}`;
	host.send({ type: "saveMode", mode: window.ChaosNewMode("custom-" + Date.now().toString(36), title), edit: true, status: "已新建，起个名字、选好规则后保存" });
}
let draft = null, savedDraft = "";
async function leaveDraft() {
	if (!draft || JSON.stringify(draft) === savedDraft) return true;
	if (!await confirmBox("放弃未保存的修改？", "取消后可继续编辑并保存。", "放弃修改")) return false;
	editMode(editId);
	return true;
}
// What the editor's right side shows: "rule:<id>", "item:<item>", "random", "bonus", "match",
// "add-rule" or "add-item"; null for the first thing the mode has.
let editSel = null;
function editMode(id, source = modeById(id)) {
	if (id !== editId) editSel = null;
	editId = id;
	draft = structuredClone(source);
	renderModeList();
	renderEditor();
	savedDraft = JSON.stringify(draft);
}
// The editor: the mode's name on top; on the left, a list of what the mode has (its rules, items,
// random events, boss bonus and match settings), each with a one-line summary; on the right, the
// settings of the one picked there. Built-in modes keep their name, description and rules;
// everything else can be adjusted (saved as an override of the defaults in ui/events.js). Custom
// modes can change everything.
function renderEditor() {
	const m = draft, box = $("#modeEdit"), builtIn = m.builtIn;
	const title = builtIn
		? `<div class="edit-title"><h2>${esc(m.title)}</h2><span class="badge">${icon("lock")}内置</span>${m.adjusted ? `<span class="badge custom">已调整</span>` : ""}</div>`
		: `<input class="title-input" id="mTitle" value="${esc(m.title)}" maxlength="20" title="玩法名称"><input id="mDesc" class="desc-input" value="${esc(m.desc || "")}" placeholder="一句话介绍这个玩法" maxlength="60">`;
	box.innerHTML = `
		<div class="card edit-head"><div class="eh">
			<div class="eh-name">${title}</div>
			<div class="eh-acts"><span class="hint" id="mStatus"></span>
				<button class="btn" id="mUse" title="在开局页选中此玩法，不会启动或重开服务器">用于开局</button>
				<button class="btn primary" id="mSave">${icon("save")}保存</button>
				<details class="menu"><summary class="btn icon" title="更多">${icon("dots")}</summary><div class="menu-list">
					${builtIn && m.adjusted ? `<button class="btn small ghost" id="mReset">${icon("refresh")}恢复默认</button>` : ""}
					<button class="btn small ghost" id="mCopy">${icon("plus")}${builtIn ? "复制为我的玩法" : "复制一份"}</button>
					<button class="btn small ghost danger" id="mDelete">${icon("trash")}删除</button>
				</div></details>
			</div>
		</div></div>
		<div class="recipe-cols">
			<div class="card recipe" id="recipe"></div>
			<div class="card detail" id="detail"></div>
		</div>`;
	box.scrollTop = 0;
	$("#recipe").addEventListener("click", e => {
		const b = e.target.closest("[data-sel]");
		if (!b) return;
		editSel = b.dataset.sel;
		renderRecipe(); renderDetail();
		if (matchMedia("(max-width: 1140px)").matches) $("#detail").scrollIntoView({ block: "start" });
	});
	$("#mCopy").addEventListener("click", () => copyMode(m));
	$("#mUse").addEventListener("click", async () => {
		if (JSON.stringify(m) !== savedDraft) {
			if (!m.title.trim()) { $("#mStatus").textContent = "先给玩法起个名字"; return; }
			if (!await confirmBox("保存并选用？", "保存当前修改并返回开局页，不会影响正在进行的对局。", "保存并选用")) return;
			modeToUse = m.id;
			host.send({ type: "saveMode", mode: m });
			return;
		}
		useMode(m.id);
	});
	$("#mSave").addEventListener("click", () => {
		if (!m.title.trim()) { $("#mStatus").textContent = "先给玩法起个名字"; return; }
		host.send({ type: "saveMode", mode: m });
	});
	if (builtIn) {
		$("#mReset")?.addEventListener("click", async () => {
			if (await confirmBox("恢复默认", `把「${m.title}」的设置恢复成默认？`, "恢复")) host.send({ type: "resetMode", id: m.id });
		});
	} else {
		$("#mTitle").addEventListener("input", e => m.title = e.target.value);
		$("#mDesc").addEventListener("input", e => m.desc = e.target.value);
	}
	$("#mDelete").addEventListener("click", async () => {
		$(".edit-head .menu").open = false;
		if (m.id === currentId) { $("#mStatus").textContent = "正在进行的玩法不能删除"; return; }
		if (modes.length <= 1) { $("#mStatus").textContent = "至少要留一个玩法"; return; }
		const text = builtIn ? `删除内置玩法「${m.title}」？之后可以在列表里恢复。` : `删除「${m.title}」？删除后不能恢复。`;
		if (await confirmBox("删除玩法", text, "删除")) host.send({ type: "deleteMode", id: m.id });
	});
	renderRecipe();
	renderDetail();
}
let modeToUse = null;
async function useMode(id) {
	selectedId = id;
	renderModeGrid();
	renderSide();
	await showPage("home");
	$("#modeGrid .selected")?.scrollIntoView({ block: "nearest" });
}
// The first thing the mode has, for when nothing (or something since removed) is picked.
function editorSel() {
	const m = draft, s = editSel || "";
	const valid = s.startsWith("rule:") ? m.rules.includes(s.slice(5))
		: s.startsWith("item:") ? (m.items || []).some(e => e.item === s.slice(5))
		: ["random", "bonus", "match"].includes(s) || (!m.builtIn && (s === "add-rule" || s === "add-item"));
	if (valid) return s;
	const rule = m.rules.find(r => !m.builtIn || window.ChaosRuleParams[r]);
	return editSel = rule ? `rule:${rule}` : m.items?.length ? `item:${m.items[0].item}` : m.random.on ? "random" : "match";
}
// One line per thing; what it is in a few words.
function itemSummary(e) {
	const team = ITEM_TEAMS.find(t => t[0] === e.team)[1], fx = window.ChaosItemEffects[e.item];
	const parts = [team];
	if (e.give) parts.push({ normal: "普通", enhanced: "加强", corrupted: "异化" }[e.version] || "普通");
	const changed = Object.keys(e.stats || {}).length + (e.statsOff?.length || 0);
	if (e.give && changed) parts.push(`改了 ${changed} 项`);
	if (e.active && fx) parts.push(fx.debuff ? "减益" : "主动效果常开");
	if (!e.give && !e.active) parts.push("没有效果");
	return parts.join(" · ");
}
function renderRecipe() {
	const m = draft, builtIn = m.builtIn, sel = editorSel();
	const row = (key, art, name, sub, cls = "") =>
		`<button type="button" class="ritem${key === sel ? " on" : ""} ${cls}" data-sel="${key}">${art}<span><b>${esc(name)}</b><small>${esc(sub)}</small></span></button>`;
	const dot = cat => `<i class="rdot cat-${cat}"></i>`;
	const group = (name, add) => `<div class="rgroup"><span>${name}</span>${add && !builtIn ? `<button type="button" class="radd${sel === add ? " on" : ""}" data-sel="${add}">${icon("plus")}添加</button>` : ""}</div>`;
	const matchSum = [`热身 ${m.match.warmup} 秒`, m.match.lockHeroes && "锁英雄", m.match.duplicateHeroes && "可重复英雄", !m.match.intro && "无开场动画"].filter(Boolean).join(" · ");
	const enabled = availableEvents(m).length;
	const rules = m.rules.map(r => {
		const ev = EVENTS[r];
		if (!ev) return "";
		const label = ruleDesc(r, m.params);
		if (builtIn && !window.ChaosRuleParams[r]) {
			const title = m.title === ev.title ? "" : `<b>${esc(ev.title)}</b>`;
			return `<div class="ritem fixed">${dot(ev.cat)}<span>${title}<small>${esc(label)}</small></span></div>`;
		}
		return row(`rule:${r}`, dot(ev.cat), ev.title, label);
	}).join("");
	$("#recipe").innerHTML = (builtIn && !rules ? "" : group("整局规则", "add-rule") + rules)
		+ (builtIn ? "" : group("物品", "add-item") + ((m.items || []).length
			? m.items.map(e => window.ChaosItems[e.item] ? row(`item:${e.item}`, `<span class="rart cat-${window.ChaosItems[e.item].cat}">${itemArt(e.item, e.give ? e.version : "normal")}</span>`, window.ChaosItems[e.item].name, itemSummary(e)) : "").join("")
			: `<p class="rnone">没有</p>`))
		+ group("节奏")
		+ row("random", dot("ability"), "随机事件", m.random.on ? `间隔 ${m.random.interval} 秒 · 可抽取 ${enabled} 个` : "关", m.random.on ? "" : "dim")
		+ row("bonus", dot("item"), "Boss 额外事件", m.bonus.on ? `持续 ${Math.round(m.bonus.duration / 6) / 10} 分钟` : "关", m.bonus.on ? "" : "dim")
		+ row("match", dot("world"), "对局", matchSum);
}
function renderDetail() {
	const sel = editorSel(), box = $("#detail");
	if (sel.startsWith("rule:")) detailRule(box, sel.slice(5));
	else if (sel.startsWith("item:")) detailItem(box, sel.slice(5));
	else if (sel === "add-rule") detailAddRule(box);
	else if (sel === "add-item") detailAddItem(box);
	else if (sel === "random") detailRandom(box);
	else if (sel === "bonus") detailBonus(box);
	else detailMatch(box);
}
const dHead = (title, extra = "", sub = "") => `<div class="d-head"><div><h3>${title}</h3>${sub}</div>${extra}</div>`;
const removeBtn = `<button type="button" class="btn small ghost d-remove" title="从玩法里去掉">${icon("trash")}去掉</button>`;
function detailRule(box, r) {
	const m = draft, ev = EVENTS[r];
	box.innerHTML = dHead(`<i class="rdot cat-${ev.cat}"></i>${esc(ev.title)}`, m.builtIn ? "" : removeBtn, `<p class="sub" data-desc="${r}">${esc(ruleDesc(r, m.params))}</p>`)
		+ (window.ChaosRuleParams[r] ? `<div class="params" data-rule="${r}"></div>` : `<p class="hint">这条规则没有可调的设置。</p>`);
	const p = $(".params", box);
	if (p) renderParams(p, r, m, () => { $("[data-desc]", box).textContent = ruleDesc(r, m.params); renderRecipe(); });
	$(".d-remove", box)?.addEventListener("click", () => { m.rules = m.rules.filter(x => x !== r); editSel = null; renderRecipe(); renderDetail(); });
}
// The rules not in the mode yet, by category; ones that clash with a chosen rule are greyed out.
function detailAddRule(box) {
	const m = draft;
	box.innerHTML = dHead("添加整局规则", "", `<p class="sub">整局都生效；和已选规则冲突的不能选。</p>`) + Object.entries(window.ChaosCategories).map(([cat, meta]) => {
		const evs = window.ChaosEvents.filter(e => e.cat === cat && e.rule && !m.rules.includes(e.id));
		return evs.length ? `<div class="chipgroup cat-${cat}"><div class="group-head"><b>${meta.label}</b>${meta.title}</div><div class="chiprow">${evs.map(e => {
			const clash = conflictsOf(e.id).find(x => m.rules.includes(x)), soon = e.rule === "soon";
			return `<button type="button" class="chip" data-rule="${e.id}" ${soon || clash ? "disabled" : ""} title="${esc(soon ? "还需要插件支持，即将加入" : clash ? `和「${EVENTS[clash].title}」冲突` : e.desc)}"><i></i><span>${esc(e.title)}</span>${soon ? "<small>即将支持</small>" : clash ? "<small>冲突</small>" : ""}</button>`;
		}).join("")}</div></div>` : "";
	}).join("");
	box.onclick = e => {
		const id = e.target.closest("[data-rule]:not(:disabled)")?.dataset.rule;
		if (!id) return;
		m.rules = [...m.rules, id];
		editSel = `rule:${id}`;
		box.onclick = null;
		renderRecipe(); renderDetail();
	};
}
function detailAddItem(box) {
	box.innerHTML = dHead("添加物品", "", `<p class="sub">开局发给玩家（可以只给一队），不能卖，比赛结束收回。每件只能加一次。</p>`) + `<div class="item-pick" id="itemPick"></div>`;
	renderItemPicker();
	box.onclick = e => {
		const tab = e.target.closest("[data-cat]");
		if (tab) { itemPickCat = tab.dataset.cat; renderItemPicker(); return; }
		const id = e.target.closest("[data-item]:not(:disabled)")?.dataset.item;
		const m = draft;
		if (!id || (m.items || []).some(x => x.item === id)) return;
		const fx = window.ChaosItemEffects[id];
		// Given by default; a debuff (缴械, 沉默) is its effect on the chosen team instead.
		// meters: effect values shown in meters; the program turns them into the game's units.
		(m.items ||= []).push({ item: id, team: "both", give: !fx?.debuff, version: "normal", active: !!fx?.debuff,
			...(fx ? { modifier: fx.modifier, values: Object.fromEntries(fx.values.map(v => [v[0], v[3]])), off: [], meters: fx.values.filter(v => v[2] === "m").map(v => v[0]) } : {}) });
		editSel = `item:${id}`;
		box.onclick = null;
		renderRecipe(); renderDetail();
	};
}
// A custom mode's item: its team, whether it's handed out (which version, its stats) and, for the
// items that have one, its active effect kept on.
function detailItem(box, id) {
	const m = draft, e = m.items.find(x => x.item === id), it = window.ChaosItems[id], fx = window.ChaosItemEffects[id];
	box.onclick = null;
	if (e.give === undefined) Object.assign(e, { give: false, active: true, version: "normal" }); // saved by 1.0.4
	const versions = [["normal", "普通"], ["enhanced", "加强"], ...(it.corrupt ? [["corrupted", "异化"]] : [])];
	const rows = fx && e.active ? fx.values.map(([k, label, unit, game, enh]) => {
		const u = unit === "m" ? "米/秒" : unit === "×" ? "倍" : unit, on = !e.off?.includes(k);
		const fmt = v => unit === "×" ? `×${v}` : unit === "m" ? `${v} 米/秒` : `${v}${unit}`;
		const step = unit === "×" ? 0.05 : unit === "m" ? 0.25 : Math.abs(game) >= 100 ? 50 : 1;
		return `<div class="fx-row extra" data-k="${k}"><span><label class="switch"><input type="checkbox" ${on ? "checked" : ""}><span></span>${esc(label)}</label>
			<small>游戏里 ${fmt(game)}${enh !== game ? `，加强版 ${fmt(enh)}` : ""}</small></span>
			<label class="cd"${on ? "" : " hidden"}>${stepperHtml(unit === "×" ? 0.1 : -10000, unit === "×" ? 5 : 10000, step, step < 0.1 ? 2 : step < 1 ? 2 : 0, "small")}<span>${u}</span></label></div>`;
	}).join("") : "";
	const activeLabel = fx?.debuff ? `整局对选中的队伍施加：${fx.special}` : `主动效果整局开着${fx?.special ? `（${fx.special}）` : ""}，不用自己开`;
	box.innerHTML = dHead(`<span class="fx-icon">${itemArt(id, e.give ? e.version : "normal")}</span>${esc(it.name)}<span class="tag">${tierName(it.tier)} · ${ITEM_CATS.find(c => c[0] === it.cat)[1]}</span>`, removeBtn)
		+ `<div class="d-opts"><div class="segmented" title="给哪一队">${ITEM_TEAMS.map(([t, n]) => `<button type="button" data-team="${t}" class="${e.team === t ? "on" : ""}">${esc(n)}</button>`).join("")}</div></div>
		<div class="d-sect"><div class="ie-give"><label class="switch"><input type="checkbox" data-opt="give" ${e.give ? "checked" : ""}><span></span>发给玩家这件物品</label>
			${e.give ? `<div class="segmented ie-ver">${versions.map(([v, n]) => `<button type="button" data-ver="${v}" class="${e.version === v ? "on" : ""}">${n}</button>`).join("")}</div>` : ""}</div>
			${e.give ? statRows(e, it) : ""}</div>
		${fx ? `<div class="d-sect"><label class="switch ie-active"><input type="checkbox" data-opt="active" ${e.active ? "checked" : ""}><span></span>${esc(activeLabel)}</label>${rows}</div>` : ""}`;
	const redo = () => { renderRecipe(); detailItem(box, id); };
	$$("[data-team]", box).forEach(b => b.addEventListener("click", () => { e.team = b.dataset.team; redo(); }));
	$$("[data-ver]", box).forEach(b => b.addEventListener("click", () => { e.version = b.dataset.ver; redo(); }));
	$$("[data-opt]", box).forEach(c => c.addEventListener("change", () => { e[c.dataset.opt] = c.checked; redo(); }));
	$(".d-remove", box).addEventListener("click", () => { m.items = m.items.filter(x => x !== e); editSel = null; renderRecipe(); renderDetail(); });
	syncPassive(e, it);
	for (const row of $$("[data-stat]", box)) {
		const k = row.dataset.stat, s = it.stats.find(x => x[0] === k);
		stepper($(".stepper", row), v => {
			const game = statOf(s, e.version);
			e.stats ||= {};
			if (v === game) delete e.stats[k]; else e.stats[k] = v;
			row.classList.toggle("diff", v !== game);
			$("em", row).textContent = v !== game ? "已改" : "";
			syncPassive(e, it); renderRecipe();
		}).set(e.stats?.[k] ?? statOf(s, e.version));
		$(".switch input", row).addEventListener("change", ev => {
			e.statsOff = (e.statsOff || []).filter(x => x !== k).concat(ev.target.checked ? [] : [k]);
			$(".cd", row).hidden = !ev.target.checked;
			syncPassive(e, it); renderRecipe();
		});
	}
	for (const row of $$(".fx-row[data-k]", box)) {
		const k = row.dataset.k;
		stepper($(".stepper", row), v => e.values[k] = v).set(e.values[k]);
		$(".switch input", row).addEventListener("change", ev => {
			e.off = (e.off || []).filter(x => x !== k).concat(ev.target.checked ? [] : [k]);
			$(".cd", row).hidden = !ev.target.checked;
		});
	}
}
function detailRandom(box) {
	const m = draft;
	box.onclick = null;
	box.innerHTML = dHead("事件间隔与权重", `<label class="switch"><input type="checkbox" id="rOn" ${m.random.on ? "checked" : ""}><span></span>开启</label>`, `<p class="sub">权重越高，抽中概率越大。</p>`) + `<div id="randomBody"></div>`;
	$("#rOn").addEventListener("change", e => { m.random.on = e.target.checked; renderRandom(); renderRecipe(); });
	renderRandom();
}
function detailBonus(box) {
	const m = draft;
	box.onclick = null;
	box.innerHTML = dHead("Boss 额外事件", `<label class="switch"><input type="checkbox" id="bOn" ${m.bonus.on ? "checked" : ""}><span></span>开启</label>`, `<p class="sub">打倒巨像或中路 Boss 时，再来一个额外事件。</p>`)
		+ `<label class="field"><span>持续时间（秒）</span>${stepperHtml(10, 1800, 10)}</label>`;
	stepper($(".stepper", box), v => { m.bonus.duration = v; renderRecipe(); }).set(m.bonus.duration);
	$(".field", box).hidden = !m.bonus.on;
	$("#bOn").addEventListener("change", e => {
		m.bonus.on = e.target.checked;
		$(".field", box).hidden = !m.bonus.on;
		renderRecipe();
	});
}
function detailMatch(box) {
	const m = draft;
	box.onclick = null;
	box.innerHTML = dHead("对局") + `<label class="field"><span>热身时长（秒）</span>${stepperHtml(0, 600, 5)}</label>
		<label class="switch block"><input type="checkbox" data-k="lockHeroes" ${m.match.lockHeroes ? "checked" : ""}><span></span>开局后锁定英雄</label>
		<label class="switch block"><input type="checkbox" data-k="duplicateHeroes" ${m.match.duplicateHeroes ? "checked" : ""}><span></span>允许重复英雄</label>
		<label class="switch block"><input type="checkbox" data-k="intro" ${m.match.intro ? "checked" : ""}><span></span>开场动画</label>`;
	stepper($(".stepper", box), v => { m.match.warmup = v; renderRecipe(); }).set(m.match.warmup);
	$$("[data-k]", box).forEach(c => c.addEventListener("change", () => { m.match[c.dataset.k] = c.checked; renderRecipe(); }));
}
// Controls for one rule's settings, bound to the mode being edited.
function renderParams(el, id, mode = draft, onChange) {
	const p = mode.params[id];
	const changed = onChange || (() => { const d = $(`[data-desc="${id}"]`); if (d) d.textContent = ruleDesc(id, mode.params); });
	const num = (label, key, min, max, step) => {
		const f = document.createElement("label");
		f.className = "field";
		f.innerHTML = `<span>${label}</span>${stepperHtml(min, max, step, step < 1 ? 1 : 0)}`;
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
		case "plants_zombies": {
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
				<div class="kit-group stack">${kitAbility(lash[3])}<small class="cd-note">大招冷却不变</small></div></div>`);
			bindCooldowns(el);
			break;
		}
		case "stealth": {
			const item = window.ChaosEffectItems.upgrade_cloaking_device_active;
			el.insertAdjacentHTML("beforeend", `<div class="fx"><div class="fx-side">
				${fxHead("upgrade_cloaking_device_active", "所有人", "一直隐身")}
				<div class="fx-row"><span>攻击、放技能、用物品后重新隐身<small>${esc(item.game)}</small></span><label class="cd" data-key="reveal">${stepperHtml(0.5, 10, 0.5, 1, "small")}<span>秒</span></label></div>
				<div class="fx-sub">物品自带的效果</div>
				${item.toggles.map(([k, text]) => `<label class="fx-toggle switch"><input type="checkbox" data-k="${k}" ${p[k] ? "checked" : ""}><span></span>${esc(text)}</label>`).join("")}
				${fxOther("隐身本身带的（不能关）", item.fixed)}</div></div>`);
			bindCooldowns(el);
			$$(".fx-toggle input", el).forEach(i => i.addEventListener("change", () => { p[i.dataset.k] = i.checked; changed(); }));
			break;
		}
		case "giants_tiny": {
			// Each side: the item, the values the mode gives with the game's beside them, and what
			// else the item does in the game (not given here).
			const row = (side, [k, label, unit, game, enh, step, min, max], extra) => `<div class="fx-row${extra ? " extra" : ""}" data-side="${side}" data-k="${k}">
				<span>${extra ? `<label class="switch"><input type="checkbox"><span></span>${esc(label)}</label>` : esc(label)}<small>游戏里 ${fxNum(game, unit)}${enh !== game ? `，加强版 ${fxNum(enh, unit)}` : ""}<em></em></small></span>
				<label class="cd">${stepperHtml(min, max, step, step < 0.1 ? 2 : step < 1 ? 1 : 0, "small")}<span>${unit === "×" ? "倍" : unit}</span></label></div>`;
			const side = (key, itemId, who) => {
				const item = window.ChaosEffectItems[itemId];
				return `<div class="fx-side">${fxHead(itemId, who, "整个事件期间对自己生效")}
					${item.values.map(v => row(key, v)).join("")}
					${item.extras ? `<div class="fx-sub">物品的其他效果（勾选才给）</div>${item.extras.map(v => row(key, v, true)).join("")}` : ""}
					${fxOther("物品的主动使用（这里不用）", item.active)}</div>`;
			};
			el.insertAdjacentHTML("beforeend", `<div class="fx two">${side("giant", "upgrade_colossus", "巨人方")}${side("tiny", "upgrade_shrink_ray", "小人方")}</div>`);
			for (const r of $$(".fx-row", el)) {
				const vals = p[r.dataset.side], k = r.dataset.k, item = window.ChaosEffectItems[r.dataset.side === "giant" ? "upgrade_colossus" : "upgrade_shrink_ray"];
				const [, , , game, enh] = [...item.values, ...(item.extras || [])].find(v => v[0] === k);
				const step = stepper($(".stepper", r), v => { vals[k] = v; mark(); changed(); });
				const mark = () => {
					const v = vals[k], same = Math.abs(v - enh) < 1e-6 ? (enh === game ? "同游戏" : "同加强版") : Math.abs(v - game) < 1e-6 ? "同游戏" : "和游戏不同";
					$("em", r).textContent = r.classList.contains("extra") && !v ? "" : same;
					r.classList.toggle("diff", same === "和游戏不同" && !(r.classList.contains("extra") && !v));
				};
				// An extra is off at 0; switching it on starts from the game's value.
				const sw = $(".switch input", r);
				if (sw) {
					const show = () => { sw.checked = vals[k] > 0; $(".cd", r).hidden = !sw.checked; };
					sw.addEventListener("change", () => { vals[k] = sw.checked ? game : 0; step.set(vals[k]); show(); mark(); changed(); });
					show();
				}
				step.set(sw && !vals[k] ? game : vals[k]);
				mark();
			}
			break;
		}
		case "hero_copy": {
			// Everyone's hero on the left (or random), the four abilities on the right; each slot can
			// take the same slot's ability of another hero. The list opens under it.
			if (!Array.isArray(p.slots)) p.slots = ["", "", "", ""];
			let open = null;
			const draw = () => {
				const face = p.hero ? gameImg(p.hero, "kit-face") : `<span class="kit-face rand">?</span>`;
				el.innerHTML = `<div class="kit">
					<button type="button" class="kit-who big pick${open === "hero" ? " open" : ""}" data-open="hero" title="换英雄">${face}<b>${p.hero ? esc(heroZh(p.hero)) : "每次随机"}</b><small>换英雄 ▾</small></button>
					<div class="kit-group">${[0, 1, 2, 3].map(i => {
						const a = copySlot(p, i), own = p.slots[i] && p.slots[i] !== p.hero;
						return `<button type="button" class="abil pick${open === i ? " open" : ""}" data-open="${i}" title="${i === 3 ? "大招" : `${i + 1} 技能`}：点击换成别的英雄的">
							<span class="ab-wrap">${a ? abilityImg(a) : `<span class="ab rand">?</span>`}${own ? gameImg(p.slots[i], "ab-hero") : ""}</span>
							<span class="cap">${a ? esc(abilityName(a)) : "随机"}</span></button>`;
					}).join("")}</div></div>
					<div class="picker${open === null ? "" : " shown"}">${open === null ? "" : pickerHtml()}</div>`;
			};
			const pickerHtml = () => {
				if (open === "hero")
					return `<button type="button" data-pick="" class="${p.hero ? "" : "on"}"><span class="kit-face rand">?</span>每次随机</button>`
						+ window.ChaosHeroes.map(([id, zh]) => `<button type="button" data-pick="${id}" class="${p.hero === id ? "on" : ""}">${gameImg(id, "kit-face")}${esc(zh)}</button>`).join("");
				const i = open, base = p.hero ? window.ChaosHeroKits[p.hero]?.[i] : null;
				return `<button type="button" data-pick="" class="${p.slots[i] ? "" : "on"}"><span class="ab-wrap">${base ? abilityImg(base) : `<span class="ab rand">?</span>`}</span>跟随英雄</button>`
					+ window.ChaosHeroes.filter(([id]) => window.ChaosHeroKits[id]).map(([id, zh]) => {
						const a = window.ChaosHeroKits[id][i];
						return `<button type="button" data-pick="${id}" class="${p.slots[i] === id ? "on" : ""}" title="${esc(zh)}：${esc(abilityName(a))}"><span class="ab-wrap">${abilityImg(a)}${gameImg(id, "ab-hero")}</span>${esc(abilityName(a))}</button>`;
					}).join("");
			};
			el.onclick = e => {
				const b = e.target.closest("[data-open], [data-pick]");
				if (!b) return;
				if (b.dataset.open !== undefined) {
					const which = b.dataset.open === "hero" ? "hero" : +b.dataset.open;
					open = open === which ? null : which;
				} else if (open === "hero") {
					p.hero = b.dataset.pick;
					p.slots = ["", "", "", ""]; // a new hero brings their whole kit
					open = null;
					changed();
				} else {
					p.slots[open] = b.dataset.pick === p.hero ? "" : b.dataset.pick;
					open = null;
					changed();
				}
				draw();
			};
			draw();
			break;
		}
	}
	// Item effects (巨人国与小人国, 隐身对决): the item and who gets it, then what else it does.
	function fxHead(itemId, who, how) {
		return `<div class="fx-head"><span class="fx-icon">${gameImg(itemId)}</span><div><b>${esc(who)}</b><small>物品「${esc(window.ChaosEffectItems[itemId].name)}」 · ${esc(how)}</small></div></div>`;
	}
	function fxOther(title, list) {
		return `<div class="fx-other"><b>${esc(title)}</b><ul>${list.map(x => `<li>${esc(x)}</li>`).join("")}</ul></div>`;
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
		return `<div class="kit-group${stack ? " stack" : ""}"><div class="kit-abils">${ids.map(id => kitAbility(id)).join("")}</div>
			<label class="cd" data-key="${key}"><span>${label}</span>${stepperHtml(0.5, 120, 0.5, 1, "small")}<span>秒</span></label></div>`;
	}
	function bindCooldowns(box) {
		$$(".cd", box).forEach(c => stepper($(".stepper", c), v => { p[c.dataset.key] = v; changed(); }).set(p[c.dataset.key]));
	}
}
function copyMode(m) {
	const copy = structuredClone(m);
	Object.assign(copy, { id: "custom-" + Date.now().toString(36), title: m.title + "（副本）", builtIn: false });
	delete copy.adjusted;
	host.send({ type: "saveMode", mode: copy, edit: true });
}
// A built-in mode with the host's adjustments (random, bonus, match) laid over its defaults.
function withAdjustments(base, adj) {
	if (!adj) return base;
	const m = structuredClone(base);
	for (const k of ["random", "bonus", "match"]) if (adj[k]) Object.assign(m[k], adj[k]);
	m.random.pool = { ...base.random.pool, ...(adj.random?.pool || {}) };
	for (const [id, v] of Object.entries(adj.params || {})) m.params[id] = { ...m.params[id], ...v };
	m.adjusted = true;
	return m;
}
// A custom mode's items, picked from the shop as the game lays it out: a tab per category, a row
// per tier (5: the legendaries); each item once.
const ITEM_TEAMS = [["both", "两队"], ["amber", "隐王"], ["sapphire", "源母"]];
const ITEM_CATS = [["weapon", "武器"], ["vitality", "生命"], ["spirit", "元灵"]];
const tierName = t => t === 5 ? "传说" : `T${t}`;
let itemPickCat = "weapon";
// An item's picture, with the shop's mark for an enhanced or corrupted one.
const itemArt = (id, version) => {
	const it = window.ChaosItems[id] || {};
	return `${it.icon ? `<img class="gimg" src="game-image/${it.icon}" alt="" onerror="this.remove()">` : ""}${version === "corrupted" ? gameImg("corrupted_frame", "cframe") : ""}${version === "enhanced" ? `<i class="eglow"></i>${gameImg("enhanced_arrow", "enh")}` : ""}`;
};
function renderItemPicker() {
	const added = new Set((draft.items || []).map(e => e.item));
	const items = Object.entries(window.ChaosItems).filter(([, it]) => it.cat === itemPickCat);
	$("#itemPick").innerHTML = `<div class="segmented ip-tabs">${ITEM_CATS.map(([c, n]) => `<button type="button" data-cat="${c}" class="${c === itemPickCat ? "on" : ""} cat-${c}">${n}</button>`).join("")}</div>
		${[1, 2, 3, 4, 5].map(t => `<div class="ip-row"><b>${tierName(t)}</b><div>${items.filter(([, it]) => it.tier === t).map(([id, it]) =>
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
			<label class="cd"${on ? "" : " hidden"}>${stepperHtml(-100000, 100000, step, step < 1 ? 2 : 0, "small")}<span>${esc(unit)}</span></label></div>`;
	}).join("");
	return `${rows ? `<div class="fx-sub">物品属性（可以改、可以关）</div>${rows}` : ""}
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
	{ key: "first", label: "开局后第一个事件（秒）", min: 1, max: 1800, step: 5 },
	{ key: "boost", label: "未出现事件加成（倍）", min: 1, max: 10, step: 0.5, decimals: 1, tip: "本局还没出现过的事件被抽中的机会乘上这个倍数，出现过的逐次降低" },
];
function renderRandom() {
	const m = draft, box = $("#randomBody");
	if (!m.random.on) { box.innerHTML = ""; return; }
	box.innerHTML = `<div class="fields"></div><div class="pool"></div>`;
	for (const f of TIMING) {
		const label = document.createElement("label");
		label.innerHTML = `<span${f.tip ? ` title="${f.tip}"` : ""}>${f.label}</span>${stepperHtml(f.min, f.max, f.step, f.decimals || 0)}`;
		$(".fields", box).appendChild(label);
		stepper($(".stepper", label), v => { m.random[f.key] = v; renderRecipe(); }).set(m.random[f.key]);
	}
	const rows = [];
	for (const e of window.ChaosEvents) {
		const p = m.random.pool[e.id] ??= { enabled: false, weight: 10 };
		const blocked = poolBlock(m, e.id);
		const row = document.createElement("div");
		row.className = `prow cat-${e.cat}`;
		const settable = !blocked && window.ChaosRuleParams[e.id];
		row.innerHTML = `<label class="switch"><input type="checkbox" ${p.enabled ? "checked" : ""} ${blocked ? "disabled" : ""}><span></span></label>
			<div class="name" title="${e.id}"><i></i><b>${esc(e.title)}</b>${settable ? `<button type="button" class="btn small ghost pool-set" title="调整${esc(e.title)}" aria-expanded="false">${icon("sliders")}</button>` : ""}</div>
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
				$(".pool-set", row).classList.toggle("on", !pbox.hidden);
				$(".pool-set", row).setAttribute("aria-expanded", !pbox.hidden);
				if (!pbox.hidden && !pbox.childElementCount) renderParams(pbox, e.id);
			});
		}
		const on = $("input[type=checkbox]", row);
		on.setAttribute("aria-label", e.title);
		$(".stepper input", row).setAttribute("aria-label", e.title + "权重");
		const weight = stepper($(".stepper", row), v => { p.weight = v; update(); });
		weight.set(p.weight); weight.disable(!!blocked);
		on.addEventListener("change", () => { p.enabled = on.checked; update(); });
		rows.push({ e, p, row, blocked });
		$(".pool", box).appendChild(row);
		if (pbox) $(".pool", box).appendChild(pbox);
	}
	function update() {
		renderRecipe();
		const live = r => !r.blocked && r.p.enabled && r.p.weight > 0;
		const total = rows.reduce((s, r) => s + (live(r) ? r.p.weight : 0), 0);
		for (const r of rows) {
			const share = live(r) && total ? r.p.weight / total : 0;
			r.row.classList.toggle("off", !share);
			$("em", r.row).textContent = r.blocked || (share ? `${(share * 100).toFixed(1)}%` : "不会出现");
			$(".bar i", r.row).style.width = `${Math.min(100, share * 400)}%`;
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

/// The minimap the way the game shows it: streets dark, buildings (the holes inside the map, as
/// opposed to the outside, found by filling in from the edges) a lighter grey.
function paintFloor(map) {
	if (floorFor === map) return;
	floorFor = map;
	const canvas = $("#mapFloor"), c = canvas.getContext("2d");
	c.clearRect(0, 0, canvas.width, canvas.height);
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
		for (let i = 0; i < w * w; i++) {
			const o = i * 4;
			if (outside[i]) { px[o + 3] = 0; continue; }
			const street = !open(i);
			px[o] = street ? 30 : 76; px[o + 1] = street ? 32 : 80; px[o + 2] = street ? 36 : 86; px[o + 3] = 255;
		}
		c.putImageData(d, 0, 0);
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

const heroEls = new Map();
function placeHeroes(at) {
	const layer = $("#mkHeroes"), seen = new Set();
	for (const p of live.players) {
		if (p.x == null || p.team === "none") continue;
		const [x, y] = at(p.x, p.y), r = focusSlot === p.slot ? 34 : 24;
		let h = heroEls.get(p.slot);
		const fresh = !h;
		if (fresh) {
			h = { el: document.createElementNS(SVG_NS, "g") };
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
	// Stacked by slot, so heroes passing each other keep their order. Moving an element restarts
	// its glide, so only when a new hero came in out of order.
	const order = [...heroEls.keys()].sort((a, b) => a - b).map(slot => heroEls.get(slot).el);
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
/// A hero card's shape: what stays the same from one state to the next. fillHeroCard puts in the rest,
/// so the card stays the same element and its health bar can glide.
function heroCard(p) {
	const dead = p.alive === false;
	const pic = p.heroId ? gameImg(p.heroId, "hero-pic") : "";
	return `<div class="hero-card ${p.team} ${dead ? "dead" : ""}" data-slot="${p.slot}">
		<div class="hero-por">${pic}${dead ? "<b></b>" : ""}<em hidden></em></div>
		<div class="hero-info">
			<div class="hero-name"><b>${esc(p.name)}</b>${p.bot ? "<small>BOT</small>" : ""}</div>
			<div class="hero-sub">${esc(heroLabel(p))}</div>
			<div class="hero-hp"><i></i></div>
			<div class="hero-stats"><span class="kda"></span><span class="souls"></span></div>
		</div>
		<span class="hero-act"><button data-player="${p.slot}" data-act="team" title="换到另一队">${icon("swap")}</button><button data-player="${p.slot}" data-act="kick" title="踢出">${icon("x")}</button></span>
	</div>`;
}

const setText = (el, t) => { if (el.textContent !== t) el.textContent = t; };

function fillHeroCard(el, p) {
	const dead = p.alive === false;
	const respawn = el.querySelector(".hero-por > b");
	if (respawn) setText(respawn, p.respawn != null ? String(p.respawn) : "");
	const level = el.querySelector(".hero-por > em");
	setText(level, p.level ? String(p.level) : "");
	level.hidden = !p.level;
	el.querySelector(".hero-hp i").style.width = `${dead ? 0 : (p.hp ?? 1) * 100}%`;
	setText(el.querySelector(".kda"), `${p.kills ?? 0}/${p.deaths ?? 0}/${p.assists ?? 0}`);
	setText(el.querySelector(".souls"), `${souls(p.souls)} 魂`);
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
			if (el) el.replaceWith(made);
			el = made;
		}
		if (el !== next) box.insertBefore(el, next);
		next = el.nextSibling;
		fill?.(el);
	}
	for (const el of old.values()) el.remove();
}

function renderTeams() {
	for (const [side, el] of [["amber", $("#teamAmber")], ["sapphire", $("#teamSapphire")]]) {
		const list = live.players.filter(p => p.team === side);
		const kills = list.reduce((t, p) => t + (p.kills || 0), 0), total = list.reduce((t, p) => t + (p.souls || 0), 0);
		syncKeyed(el, [
			{ key: "head", shape: `<div class="team-head"><b>${TEAM_NAME[side]}</b><span></span></div>`, fill: h => setText(h.lastElementChild, `${kills} 杀 · ${souls(total)} 魂`) },
			...(list.length
				? list.map(p => ({ key: `p${p.slot}`, shape: heroCard(p), fill: c => fillHeroCard(c, p) }))
				: [{ key: "none", shape: `<div class="team-none">还没有玩家</div>` }]),
		]);
	}
	const rest = live.players.filter(p => p.team === "none");
	const html = rest.length ? `未分队：${rest.map(p => `<span>${esc(p.name)}<button data-player="${p.slot}" data-act="kick" title="踢出">${icon("x")}</button></span>`).join("")}` : "";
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
	const m = modeById(live.mode), ev = live.event;
	if (ev) {
		const e = EVENTS[ev.id] || { title: ev.id, cat: "ability" };
		$("#nowLabel").textContent = `当前事件 · 还剩 ${fmtTime(ev.left)}`;
		$("#nowTitle").textContent = e.title;
		$("#nowTitle").className = `now-title cat-${e.cat}`;
		$("#nowBar").style.width = `${100 * ev.left / ev.total}%`;
	} else {
		$("#nowLabel").textContent = live.next != null ? `${fmtTime(live.next)} 后开始` : "当前事件";
		$("#nowTitle").textContent = m && !m.random.on ? "这个玩法没有随机事件" : "等待第一个事件";
		$("#nowTitle").className = "now-title";
		$("#nowBar").style.width = "0";
	}
	$$("#bonusList li span").forEach((s, i) => s.textContent = fmtTime(live.bonus[i].left));
	$("#mapIdle").hidden = !(live.idle || Date.now() - liveAt > 5000);
}

setInterval(() => {
	if (!live) return;
	live.uptime++;
	if (live.event && --live.event.left <= 0) live.event = null;
	if (live.next != null && live.next > 0) live.next--;
	for (const b of live.bonus) b.left = Math.max(0, b.left - 1);
	if ($("#page-live").classList.contains("active")) tickLive();
}, 1000);

$("#page-live").addEventListener("mouseover", e => {
	const slot = e.target.closest("[data-slot]")?.dataset.slot;
	const next = slot == null ? null : +slot;
	if (next !== focusSlot && live) { focusSlot = next; drawMap(); }
});
$("#page-live").addEventListener("click", async e => {
	const b = e.target.closest("[data-act]");
	if (b && live) {
		const p = live.players.find(x => x.slot == b.dataset.player);
		if (!p) return;
		if (b.dataset.act === "kick" && !await confirmBox("踢出玩家", `把 ${p.name} 踢出服务器？`, "踢出")) return;
		host.send({ type: "player", act: b.dataset.act, slot: p.slot });
		return;
	}
});
$("#mapPerspective").addEventListener("click", () => {
	mapTeam = mapTeam === 2 ? 3 : 2;
	$("#mapPerspective").textContent = mapTeam === 2 ? "隐王视角" : "源母视角";
	if (live) drawMap();
});
// A bot menu item closes the menu.
$$(".live-actions .menu-list button").forEach(b => b.addEventListener("click", () => b.closest("details").open = false));
$("#restartMatch").addEventListener("click", async () => {
	if (await confirmBox("重新开始比赛", "重新加载地图并按标准流程开局：所有人在出生点热身，之后滑索出发，自动分路。当前对局会结束。"))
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
	if (older && !await confirmBox("录像保留时间", `改成保留 ${days} 天后，现有的 ${older} 个更早的录像会马上删除。`, "删除并保存")) { e.target.value = String(replays.keepDays); return; }
	host.send({ type: "setReplayDays", days });
});
$("#replayList").addEventListener("click", async e => {
	const b = e.target.closest("[data-replay]");
	if (!b) return;
	const name = b.closest("[data-name]").dataset.name;
	if (b.dataset.replay === "reveal") host.send({ type: "revealReplay", name });
	else if (await confirmBox("删除录像", `删除 ${name}？删除后不能恢复。`, "删除")) host.send({ type: "deleteReplay", name });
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
$("#checkUpdates").addEventListener("click", () => host.send({ type: "checkUpdates" }));

// ── Messages from the app ─────────────────────────────────────
host.on(m => {
	switch (m.type) {
		case "state": setState(m.state, m.detail); break;
		case "connect": setConnect(m.command); break;
		case "log": appendLog(m.entries); break;
		case "progress": case "status": setStatus(m.text); break;
		case "versions": $("#versions").textContent = `v${m.app}`; break;
		case "banner": showBanner(m.text, m.tone, m.seconds); break;
		case "settings": fillSettings(m.data); break;
		case "serverStatus": $("#serverStatus").textContent = m.text; break;
		case "readiness": renderReadiness(m.items); break;
		case "replays": replays = m; renderReplays(); break;
		case "modes": {
			const previous = modeById(selectedId);
			const gone = new Set(m.deleted || []);
			const builtIn = window.ChaosBuiltinModes.filter(b => !gone.has(b.id));
			deletedBuiltIns = window.ChaosBuiltinModes.length - builtIn.length;
			modes = [...builtIn.map(b => withAdjustments(b, (m.adjusted || {})[b.id])), ...(m.custom || [])].map(withParams);
			// selected is the last mode the server started. A save reply must not
			// overwrite the host's current selection or rebuild an unrelated editor.
			if (!modeById(selectedId)) selectedId = modeById(m.selected) ? m.selected : modes[0]?.id;
			if (!selectedId) break;
			// Another open panel can also change this mode. Keep our own unflushed
			// controls intact, otherwise pick up its changes on the next launch.
			if (!sideSaveTimer && JSON.stringify(previous) !== JSON.stringify(modeById(selectedId))) sideBuiltFor = null;
			renderModeGrid();
			renderSide();
			if (m.edit && modeById(m.edit)) editMode(m.edit);
			else if (!modeById(editId)) editMode(selectedId);
			else renderModeList();
			if (m.status) $("#mStatus").textContent = m.status;
			if (m.edit && modeToUse === m.edit) {
				modeToUse = null;
				useMode(m.edit);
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
			confirmBox("关闭 Chaoslock", "服务器正在运行，关闭窗口会同时停止服务器。", "关闭").then(ok => ok && host.send({ type: "closeConfirmed" }));
			break;
	}
});
setState("stopped");
host.send({ type: "ready" });
