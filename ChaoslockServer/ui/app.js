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
function showPage(page) {
	$$("#nav button").forEach(b => b.classList.toggle("active", b.dataset.page === page));
	$$(".page").forEach(s => s.classList.toggle("active", s.id === "page-" + page));
}
$$("#nav button").forEach(b => b.addEventListener("click", () => showPage(b.dataset.page)));
$$("[data-goto]").forEach(b => b.addEventListener("click", () => showPage(b.dataset.goto)));
$("#toModes").addEventListener("click", e => { e.preventDefault(); editMode(selectedId); showPage("modes"); });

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
let serverState = "stopped", serverUp = false;
function setState(state, detail) {
	serverState = state;
	const [text, look] = STATES[state] || STATES.stopped;
	$("#state").dataset.state = look;
	$("#stateText").textContent = detail ? `${text} · ${detail}` : text;
	serverUp = state === "loading" || state === "running";
	$("#stopBtn").hidden = !(serverUp || state === "stopping");
	$("#stopBtn").disabled = state === "stopping";
	$("#stopBtn span").textContent = state === "stopping" ? "停止中…" : "停止服务器";
	$("#liveDot").hidden = state !== "running";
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

function setConnect(command) {
	const ready = !!command;
	$("#connect").classList.toggle("ready", ready);
	$("#connectCmd").textContent = ready ? command : serverUp ? "等待服务器加载…" : "开服后，这里显示朋友的加入命令";
	$("#copy").disabled = !ready;
}
$("#copy").addEventListener("click", () => {
	host.send({ type: "copy", text: $("#connectCmd").textContent });
	const b = $("#copy");
	b.innerHTML = icon("check");
	setStatus("已复制加入命令");
	setTimeout(() => b.innerHTML = icon("copy"), 1500);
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
	$("#modal").hidden = false;
	if (input !== null) { area.focus(); if (readonly) area.select(); }
	return new Promise(resolve => {
		const done = answer => { $("#modal").hidden = true; $("#modalOk").onclick = $("#modalCancel").onclick = null; resolve(answer); };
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
function stepper(el, onChange) {
	const input = $("input", el), [down, up] = $$("button", el);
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
let modes = [], selectedId = "chaos", currentId = null, editId = null;
const modeById = id => modes.find(m => m.id === id);
const conflictsOf = id => [...new Set(window.ChaosConflicts.filter(g => g.includes(id)).flat())].filter(x => x !== id);
const heroName = id => { const h = window.ChaosHeroes.find(x => x[0] === id); return h ? `${h[1]}（${h[2]}）` : id; };
// An event's one-liner, with the mode's settings for it filled in.
function ruleDesc(id, params) {
	const p = params?.[id] || window.ChaosRuleParams[id];
	switch (id) {
		case "lash_kit": return `满级 Lash 技能组，除大招外冷却 ${p.cooldown} 秒`;
		case "plants_zombies": return `一队僵尸（技能冷却 ${p.zombie} 秒），一队植物（迷你炮台 ${p.turret} 秒、灵体墙 ${p.wall} 秒）`;
		case "hero_copy": return p.hero ? `所有人用${heroName(p.hero)}的技能组` : "所有人用同一位随机英雄的技能组";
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
	return m;
}
function modeSummary(m) {
	const parts = m.rules.map(r => EVENTS[r]?.title).filter(Boolean);
	if (m.random.on) parts.push(`每 ${m.random.interval} 秒随机事件`);
	if (m.bonus.on) parts.push("Boss 额外事件");
	if (m.match.duplicateHeroes) parts.push("允许重复英雄");
	return parts;
}

// 开局: mode cards and the side panel
function renderModeGrid() {
	const grid = $("#modeGrid");
	grid.textContent = "";
	for (const m of modes) {
		const card = document.createElement("button");
		card.className = "mode" + (m.id === selectedId ? " selected" : "") + (m.id === currentId ? " current" : "");
		card.innerHTML = `<div class="mode-top"><b>${esc(m.title)}</b>${m.id === currentId ? `<em class="badge live">进行中</em>` : !m.builtIn ? `<em class="badge custom">自定义</em>` : m.adjusted ? `<em class="badge custom">已调整</em>` : ""}</div>
			<p>${esc(m.desc || "")}</p>`;
		card.addEventListener("click", () => { if (sideSaveTimer) saveSide(); selectedId = m.id; renderModeGrid(); renderSide(); });
		grid.appendChild(card);
	}
}
// The 开局 panel's own copy of the selected mode: its settings (all but random events) are edited
// here and saved to the mode, a moment after the last change.
let sideMode = null, sideBuiltFor = null, sideSaveTimer = null, sideSaving = false;
function renderSide() {
	if (!modeById(selectedId)) return;
	if (sideBuiltFor !== selectedId) buildSideSettings(modeById(selectedId));
	const m = sideMode;
	$("#sideTitle").textContent = m.title;
	$("#sideDesc").textContent = m.desc || "";
	$("#sideRules").innerHTML = (m.rules.length ? m.rules.map(r => `<li><i></i>整局：${esc(EVENTS[r].title)}<small>${esc(ruleDesc(r, m.params))}</small></li>`).join("") : "")
		+ `<li class="${m.random.on ? "" : "off"}"><i></i>${m.random.on ? `随机事件：每 ${m.random.interval} 秒一个` : "没有随机事件"}</li>`
		+ `<li class="${m.bonus.on ? "" : "off"}"><i></i>${m.bonus.on ? `Boss 额外事件：持续 ${Math.round(m.bonus.duration / 60)} 分钟` : "没有 Boss 额外事件"}</li>`
		+ (m.match.duplicateHeroes ? `<li><i></i>允许重复英雄</li>` : "");
	const b = $("#launch"), hint = $("#launchHint");
	b.disabled = serverState === "preparing" || serverState === "stopping" || (serverUp && m.id === currentId);
	if (!serverUp) {
		b.innerHTML = `${icon("play")}<span>${serverState === "preparing" ? "准备中…" : `以「${esc(m.title)}」开服`}</span>`;
		hint.textContent = "";
	} else if (m.id === currentId) {
		b.innerHTML = `${icon("check")}<span>正在进行这个玩法</span>`;
		hint.textContent = $("#sideSettings").open ? "改动在下次开服或切换玩法时生效" : "";
	} else {
		b.innerHTML = `${icon("swap")}<span>切换到「${esc(m.title)}」</span>`;
		hint.textContent = "切换会重新开始比赛";
	}
}
function buildSideSettings(base) {
	sideMode = structuredClone(base);
	sideBuiltFor = base.id;
	const m = sideMode, body = $("#sideSettingsBody");
	body.innerHTML = "";
	const group = (title, cat) => {
		const g = document.createElement("div");
		g.className = "side-group" + (cat ? ` cat-${cat}` : "");
		g.innerHTML = `<b>${esc(title)}</b>`;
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
	const bonus = group("Boss 额外事件");
	toggle(bonus, "开启", () => m.bonus.on, v => m.bonus.on = v);
	stepper($(".stepper", field(bonus, "持续时间（秒）", stepperHtml(10, 1800, 10))), v => { m.bonus.duration = v; changed(); }).set(m.bonus.duration);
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
	sideSaving = true;
	host.send({ type: "saveMode", mode: sideMode, quiet: true });
}
const room = { map: "dl_midtown", maxPlayers: 12, password: "", sdr: true };
const roomPlayers = stepper($("#roomPlayers").parentElement, v => { room.maxPlayers = v; saveRoom(); });
$("#roomMap").addEventListener("change", e => { room.map = e.target.value; saveRoom(); });
$("#roomPassword").addEventListener("change", e => { room.password = e.target.value; saveRoom(); });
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
	$$("#sdrSeg button").forEach(b => b.classList.toggle("on", (b.dataset.sdr === "1") === on));
	$("#sdrHint").textContent = on ? "" : `需要在路由器转发 UDP ${directPort} 端口`;
	if (save) saveRoom();
}
$$("#sdrSeg button").forEach(b => b.addEventListener("click", () => setSdr(b.dataset.sdr === "1")));
$("#launch").addEventListener("click", async () => {
	if (sideSaveTimer) saveSide();
	const m = sideMode;
	if (!serverUp) return host.send({ type: "start", mode: m, room });
	if (await confirmBox("切换玩法", `重新开始比赛并换成「${m.title}」。当前对局会结束，玩家留在服务器里。`, "切换"))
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
	const custom = modes.filter(m => !m.builtIn);
	list.innerHTML = `<div class="list-group">内置</div>${modes.filter(m => m.builtIn).map(item).join("")}
		<div class="list-group">我的玩法</div>${custom.length ? custom.map(item).join("") : `<p class="hint pad">在内置玩法里点「复制为我的玩法」开始自定义。</p>`}`;
	$$(".mitem", list).forEach(b => b.addEventListener("click", () => editMode(b.dataset.id)));
}
let draft = null;
function editMode(id) {
	editId = id;
	draft = structuredClone(modeById(id));
	renderModeList();
	renderEditor();
}
// Built-in modes keep their name, description and rules; everything else can be adjusted (saved
// as an override of the defaults in ui/events.js). Custom modes can change everything.
function renderEditor() {
	const m = draft, box = $("#modeEdit"), builtIn = m.builtIn;
	const head = builtIn ? `
		<div class="edit-title"><h2>${esc(m.title)}</h2><span class="badge">${icon("lock")}内置</span>${m.adjusted ? `<span class="badge custom">已调整</span>` : ""}</div>
		<p class="sub">${esc(m.desc)}</p>
		<div class="row wrap">
			<button class="btn primary" id="mSave">${icon("save")}保存</button>
			${m.adjusted ? `<button class="btn" id="mReset">${icon("refresh")}恢复默认</button>` : ""}
			<button class="btn" id="mCopy">${icon("plus")}复制为我的玩法</button>
			<span class="hint" id="mStatus"></span>
		</div>` : `
		<input class="title-input" id="mTitle" value="${esc(m.title)}" maxlength="20">
		<input id="mDesc" class="desc-input" value="${esc(m.desc || "")}" placeholder="一句话介绍这个玩法" maxlength="60">
		<div class="row wrap">
			<button class="btn primary" id="mSave">${icon("save")}保存</button>
			<button class="btn" id="mCopy">${icon("plus")}复制一份</button>
			<button class="btn danger" id="mDelete">${icon("trash")}删除</button>
			<span class="hint" id="mStatus"></span>
		</div>`;
	const rules = builtIn
		? (m.rules.length
			? `<ul class="explain">${m.rules.map(r => `<li class="cat-${EVENTS[r].cat}"><b>${esc(EVENTS[r].title)}</b><span data-desc="${r}">${esc(ruleDesc(r, m.params))}</span>${window.ChaosRuleParams[r] ? `<div class="params" data-rule="${r}"></div>` : ""}</li>`).join("")}</ul>`
			: `<p class="sub">没有整局规则，靠随机事件和 Boss 额外事件。</p>`)
		: `<div id="ruleChips"></div><div id="ruleParams"></div>`;
	box.innerHTML = `
		<div class="card edit-head">${head}</div>
		<div class="card">
			<h2 class="title"><small>RULES</small>整局规则</h2>
			${rules}
		</div>
		<div class="card">
			<div class="section-head"><h2 class="title"><small>RANDOM EVENTS</small>随机事件</h2><label class="switch"><input type="checkbox" id="rOn" ${m.random.on ? "checked" : ""}><span></span>开启</label></div>
			<div id="randomBody"></div>
		</div>
		<div class="grid2">
			<div class="card">
				<div class="section-head"><h2 class="title"><small>BONUS</small>Boss 额外事件</h2><label class="switch"><input type="checkbox" id="bOn" ${m.bonus.on ? "checked" : ""}><span></span>开启</label></div>
				<label class="field"><span>持续时间（秒）</span>${stepperHtml(10, 1800, 10)}</label>
			</div>
			<div class="card">
				<h2 class="title"><small>MATCH</small>对局</h2>
				<label class="field"><span>热身时长（秒）</span>${stepperHtml(0, 600, 5)}</label>
				<label class="switch block"><input type="checkbox" id="lockHeroes" ${m.match.lockHeroes ? "checked" : ""}><span></span>开局后锁定英雄</label>
				<label class="switch block"><input type="checkbox" id="dupHeroes" ${m.match.duplicateHeroes ? "checked" : ""}><span></span>允许重复英雄</label>
				<label class="switch block"><input type="checkbox" id="intro" ${m.match.intro ? "checked" : ""}><span></span>开场动画</label>
			</div>
		</div>`;
	box.scrollTop = 0;

	if (builtIn) $$(".params", box).forEach(el => renderParams(el, el.dataset.rule));
	else renderRuleChips();
	renderRandom();
	const [bonusEl, warmEl] = $$(".grid2 .stepper", box);
	stepper(bonusEl, v => m.bonus.duration = v).set(m.bonus.duration);
	stepper(warmEl, v => m.match.warmup = v).set(m.match.warmup);
	$("#bOn").addEventListener("change", e => m.bonus.on = e.target.checked);
	$("#rOn").addEventListener("change", e => { m.random.on = e.target.checked; renderRandom(); });
	$("#lockHeroes").addEventListener("change", e => m.match.lockHeroes = e.target.checked);
	$("#dupHeroes").addEventListener("change", e => m.match.duplicateHeroes = e.target.checked);
	$("#intro").addEventListener("change", e => m.match.intro = e.target.checked);
	$("#mCopy").addEventListener("click", () => copyMode(m));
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
		$("#mDelete").addEventListener("click", async () => {
			if (await confirmBox("删除玩法", `删除「${m.title}」？删除后不能恢复。`, "删除")) host.send({ type: "deleteMode", id: m.id });
		});
	}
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
			const row = document.createElement("div");
			row.className = "chiprow items";
			const draw = () => {
				row.innerHTML = "";
				for (const [item, name] of window.ChaosMeleeItems) {
					const on = p.items.includes(item);
					const chip = document.createElement("button");
					chip.className = "chip" + (on ? " on" : "");
					chip.innerHTML = `${gameImg(item)}<span>${esc(name)}</span>${on ? icon("check") : ""}`;
					chip.addEventListener("click", () => {
						p.items = on ? p.items.filter(x => x !== item) : window.ChaosMeleeItems.map(i => i[0]).filter(x => x === item || p.items.includes(x));
						draw(); changed();
					});
					row.appendChild(chip);
				}
			};
			draw();
			el.appendChild(row);
			toggle("加强版", "enhanced");
			toggle("沉默", "silence");
			toggle("缴械", "disarm");
			break;
		}
		case "plants_zombies":
			num("僵尸技能冷却（秒）", "zombie", 0.5, 120, 0.5);
			num("迷你炮台冷却（秒）", "turret", 0.5, 120, 0.5);
			num("灵体墙冷却（秒）", "wall", 0.5, 120, 0.5);
			break;
		case "lash_kit":
			num("小技能冷却（秒）", "cooldown", 0.5, 60, 0.5);
			break;
		case "stealth":
			num("攻击后重新隐身（秒）", "reveal", 0.5, 10, 0.5);
			break;
		case "hero_copy": {
			const f = document.createElement("label");
			f.className = "field";
			f.innerHTML = `<span>英雄</span><span class="hero-pick"><span class="portrait"></span><select><option value="">每次随机</option>${window.ChaosHeroes.map(([hid, zh, en]) => `<option value="${hid}">${esc(zh)}（${esc(en)}）</option>`).join("")}</select></span>`;
			const sel = $("select", f), portrait = $(".portrait", f);
			const show = () => portrait.innerHTML = p.hero ? gameImg(p.hero, "hero-img") : "";
			sel.value = p.hero;
			show();
			sel.addEventListener("change", () => { p.hero = sel.value; show(); changed(); });
			el.appendChild(f);
			break;
		}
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
function renderRuleChips() {
	const m = draft, box = $("#ruleChips");
	const paramBox = $("#ruleParams");
	paramBox.innerHTML = m.rules.filter(r => window.ChaosRuleParams[r]).map(r =>
		`<div class="param-block cat-${EVENTS[r].cat}"><b>${esc(EVENTS[r].title)}</b><div class="params" data-rule="${r}"></div></div>`).join("");
	$$(".params", paramBox).forEach(el => renderParams(el, el.dataset.rule));
	box.innerHTML = "";
	for (const [cat, meta] of Object.entries(window.ChaosCategories)) {
		const evs = window.ChaosEvents.filter(e => e.cat === cat && e.rule);
		const g = document.createElement("div");
		g.className = `chipgroup cat-${cat}`;
		g.innerHTML = `<div class="group-head"><b>${meta.label}</b>${meta.title}</div><div class="chiprow"></div>`;
		for (const e of evs) {
			const on = m.rules.includes(e.id);
			const clash = conflictsOf(e.id).find(x => m.rules.includes(x));
			const chip = document.createElement("button");
			chip.className = "chip" + (on ? " on" : "");
			chip.disabled = e.rule === "soon" || (!on && !!clash);
			chip.title = e.rule === "soon" ? "还需要插件支持，即将加入" : clash && !on ? `和「${EVENTS[clash].title}」冲突` : e.desc;
			chip.innerHTML = `${on ? icon("check") : "<i></i>"}<span>${esc(e.title)}</span>${e.rule === "soon" ? "<small>即将支持</small>" : clash && !on ? "<small>冲突</small>" : ""}`;
			chip.addEventListener("click", () => {
				m.rules = on ? m.rules.filter(x => x !== e.id) : [...m.rules, e.id];
				renderRuleChips(); renderRandom();
			});
			$(".chiprow", g).appendChild(chip);
		}
		box.appendChild(g);
	}
}
const TIMING = [
	{ key: "interval", label: "事件间隔（秒）", min: 10, max: 1800, step: 5 },
	{ key: "first", label: "开局后第一个事件（秒）", min: 1, max: 1800, step: 5 },
	{ key: "boost", label: "未出现事件加成（倍）", min: 1, max: 10, step: 0.5, decimals: 1, tip: "本局还没出现过的事件被抽中的机会乘上这个倍数，出现过的逐次降低" },
];
function renderRandom() {
	const m = draft, box = $("#randomBody");
	if (!m.random.on) { box.innerHTML = ""; return; }
	box.innerHTML = `<div class="fields"></div><p class="sub top">权重越高越容易被抽到。</p><div class="pool"></div>`;
	for (const f of TIMING) {
		const label = document.createElement("label");
		label.innerHTML = `<span${f.tip ? ` title="${f.tip}"` : ""}>${f.label}</span>${stepperHtml(f.min, f.max, f.step, f.decimals || 0)}`;
		$(".fields", box).appendChild(label);
		stepper($(".stepper", label), v => m.random[f.key] = v).set(m.random[f.key]);
	}
	const rows = [];
	for (const e of window.ChaosEvents) {
		const p = m.random.pool[e.id];
		const blocked = m.rules.includes(e.id) ? "已是整局规则" : (conflictsOf(e.id).find(x => m.rules.includes(x)) ? "和整局规则冲突" : null);
		const row = document.createElement("div");
		row.className = `prow cat-${e.cat}`;
		row.innerHTML = `<label class="switch"><input type="checkbox" ${p.enabled ? "checked" : ""} ${blocked ? "disabled" : ""}><span></span></label>
			<div class="name" title="${e.id}"><i></i><b>${esc(e.title)}</b></div>
			${stepperHtml(0, 100, 1, 0, "small")}
			<div class="chance"><em></em><div class="bar"><i></i></div></div>`;
		const on = $("input[type=checkbox]", row);
		const weight = stepper($(".stepper", row), v => { p.weight = v; update(); });
		weight.set(p.weight); weight.disable(!!blocked);
		on.addEventListener("change", () => { p.enabled = on.checked; update(); });
		rows.push({ e, p, row, blocked });
		$(".pool", box).appendChild(row);
	}
	function update() {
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
let live = null, liveAt = 0, focusSlot = null;
const TEAM_NAME = { amber: "隐王", sapphire: "源母" };
const mapLayers = { heroes: true, troopers: true, camps: true, objectives: true };
// Per map: the game's minimap picture (it covers the map's citadel_minimap_boundary square exactly),
// the three lanes in the game's lane colours, and the zipline ropes. The lanes are the centre lines of the map's
// lane_marker_path entities (four per lane, averaged and simplified), in world units.
const MAPS = {
	dl_midtown: {
		image: "panorama/images/minimap/base/minimap_midtown_mid_psd.vtex_c",
		// The zipline ropes, node by node from 隐王's base to 源母's (citadel_zipline_path_node):
		// [x, y, team, capturable, guards…]. Team 4 is the middle both teams may ride; a
		// capturable node opens to the other team once its guards (guardian, walker, base
		// guardians, by their map names) have fallen.
		zips: [
			[[-1472,-10790,2,0],[-1680,-9616,2,0],[-1760,-9088,2,0],[-1744,-8320,2,0],[-1776,-7488,2,0],[-2592,-6848,2,0],[-3232,-6608,2,0],[-3840,-6398,2,1,"rebels_watcher_yellow"],[-4352,-5888,2,1],[-4672,-5696,2,1],[-4992,-5376,2,1],[-5440,-5184,2,1],[-6144,-4864,2,1,"rebels_t2_boss_yellow"],[-6528,-4352,2,1,"rebels_t2_boss_yellow"],[-6784,-3712,2,1,"rebels_t2_boss_yellow"],[-6912,-3200,2,1,"rebels_t2_boss_yellow"],[-7216,-2984,2,1,"rebels_t2_boss_yellow"],[-7552,-2816,2,1,"rebels_t2_boss_yellow"],[-8156,-2448,2,1,"rebels_t2_boss_yellow"],[-8224,-2208,2,1,"rebels_t2_boss_yellow"],[-8181,-1870,2,1,"boss_rebel_t1_yellow"],[-7942,-1280,4,1,"boss_combine_t1_yellow","boss_rebel_t1_yellow"],[-7794,-389,4,1,"boss_combine_t1_yellow","boss_rebel_t1_yellow"],[-7616,0,4,1,"boss_combine_t1_yellow","boss_rebel_t1_yellow"],[-7437,387,4,1,"boss_rebel_t1_yellow","boss_combine_t1_yellow"],[-7278,1152,4,1,"boss_rebel_t1_yellow","boss_combine_t1_yellow"],[-7168,1920,3,1,"boss_combine_t1_yellow"],[-6994,2560,3,1,"combine_t2_boss_yellow"],[-6464,3052,3,1,"combine_t2_boss_yellow"],[-6144,3520,3,1,"combine_t2_boss_yellow"],[-5779,3968,3,1,"combine_t2_boss_yellow"],[-5680,4608,3,1,"combine_t2_boss_yellow"],[-5528,4984,3,1,"combine_t2_boss_yellow"],[-5120,5234,3,1],[-4752,5403,3,1],[-4251,5711,3,1],[-3196,6432,3,1],[-2322,6541,3,1,"combine_watcher_yellow"],[-1696,6487,3,0],[-512,6592,3,0],[784,7488,3,0],[816,8320,3,0],[880,9088,3,0],[960,9616,3,0],[1072,10502,3,0],[1218,10784,3,0]],
			[[-1280,-10774,2,0],[-1280,-9616,2,0],[-1280,-8927,2,0],[-1280,-7728,2,0],[-1280,-6832,2,0],[-1280,-6128,2,0],[-1280,-5664,2,0],[-1280,-4835,2,1],[-1280,-4352,2,1],[-1264,-3880,2,1],[-1184,-3448,2,1],[-976,-3152,2,1,"rebels_t2_boss_blue"],[-544,-2872,2,1,"rebels_t2_boss_blue"],[0,-2560,2,1,"rebels_t2_boss_blue"],[128,-1696,2,1,"boss_rebel_t1_blue"],[128,-1216,4,1,"boss_rebel_t1_blue","boss_combine_t1_blue"],[128,-736,4,1,"boss_rebel_t1_blue","boss_combine_t1_blue"],[64,-384,4,1,"boss_rebel_t1_blue","boss_combine_t1_blue"],[0,0,4,1,"boss_rebel_t1_blue","boss_combine_t1_blue"],[-64,384,4,1,"boss_combine_t1_blue","boss_rebel_t1_blue"],[-128,736,4,1,"boss_combine_t1_blue","boss_rebel_t1_blue"],[-128,1216,4,1,"boss_combine_t1_blue","boss_rebel_t1_blue"],[-128,1696,3,1,"boss_combine_t1_blue"],[0,2560,3,1,"combine_t2_boss_blue"],[544,2872,3,1,"combine_t2_boss_blue"],[976,3152,3,1,"combine_t2_boss_blue"],[1200,3440,3,1],[1272,3856,3,1],[1280,4352,3,1],[1280,4832,3,1],[1280,5920,3,0],[1280,6832,3,0],[1254,7907,3,0],[1280,8768,3,0],[1280,9616,3,0],[1280,10554,3,0],[1280,10784,3,0]],
			[[-1088,-10790,2,0],[-880,-9616,2,0],[-800,-9088,2,0],[-816,-8320,2,0],[-784,-7488,2,0],[288,-6592,2,0],[1696,-6352,2,0],[2315,-6272,2,1,"rebels_watcher_purple"],[3082,-6016,2,1],[4078,-5120,2,1],[4752,-5104,2,1],[5131,-5106,2,1],[5392,-4992,2,1,"rebels_t2_boss_purple"],[5610,-4608,2,1,"rebels_t2_boss_purple"],[5696,-3968,2,1,"rebels_t2_boss_purple"],[6400,-3520,2,1,"rebels_t2_boss_purple"],[6539,-3116,2,1,"rebels_t2_boss_purple"],[7197,-2560,2,1,"rebels_t2_boss_purple"],[7179,-1920,2,1,"boss_rebel_t1_purple"],[7289,-1152,4,1,"boss_combine_t1_purple","boss_rebel_t1_purple"],[7448,-388,4,1,"boss_combine_t1_purple","boss_rebel_t1_purple"],[7627,0,4,1,"boss_rebel_t1_purple","boss_combine_t1_purple"],[7805,388,4,1,"boss_rebel_t1_purple","boss_combine_t1_purple"],[7953,1280,4,1,"boss_rebel_t1_purple","boss_combine_t1_purple"],[8192,1870,3,1,"boss_combine_t1_purple"],[8224,2208,3,1,"combine_t2_boss_purple"],[8167,2448,3,1,"combine_t2_boss_purple"],[7552,2816,3,1,"combine_t2_boss_purple"],[7216,2984,3,1,"combine_t2_boss_purple"],[6912,3200,3,1,"combine_t2_boss_purple"],[6769,3712,3,1,"combine_t2_boss_purple"],[6848,4352,3,1,"combine_t2_boss_purple"],[6464,4800,3,1,"combine_t2_boss_purple"],[5888,5184,3,1],[5320,5582,3,1],[4929,5888,3,1],[4416,6208,3,1],[4027,6452,3,1,"combine_watcher_purple"],[3232,6608,3,0],[2592,6848,3,0],[1776,7488,3,0],[1728,8128,3,0],[1680,9088,3,0],[1600,9616,3,0],[1478,10502,3,0],[1334,10800,3,0]],
		],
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
/// A stretch of rope: one team's colour, or gold and blue stripes where both may ride.
const zipPiece = (team, a, b) => {
	const d = `M${a.join(" ")}L${b.join(" ")}`;
	return team === 4 ? `<path class="mk-zip t2" d="${d}"/><path class="mk-zip t3 both" d="${d}"/>` : `<path class="mk-zip t${team}" d="${d}"/>`;
};

/// Who may ride each node of a rope now: 2, 3, or 4 for both. Walking from the shared middle to
/// each base, a capturable node opens to the other team once every guard so far has fallen.
function zipRiders(rope, alive) {
	const riders = rope.map(n => n[2]);
	const mid = rope.map((n, i) => n[2] === 4 ? i : -1).filter(i => i >= 0);
	const first = mid.length ? mid[0] : rope.findIndex(n => n[2] === 3), last = mid.length ? mid[mid.length - 1] : first - 1;
	for (const [from, step] of [[first - 1, -1], [last + 1, 1]]) {
		let cleared = true;
		for (let i = from; i >= 0 && i < rope.length; i += step) {
			const guards = rope[i].slice(4);
			if (guards.length) cleared = cleared && guards.every(g => !alive.has(g));
			if (rope[i][3] && cleared) riders[i] = 4;
		}
	}
	return riders;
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

/// Neutral creeps stand in camps of a few: one marker per camp (creeps within 700 units).
function campsOf(creeps) {
	const camps = [];
	for (const [x, y] of creeps) {
		const c = camps.find(c => Math.hypot(c.x - x, c.y - y) < 700);
		if (c) { c.x = (c.x * c.n + x) / (c.n + 1); c.y = (c.y * c.n + y) / (c.n + 1); c.n++; }
		else camps.push({ x, y, n: 1 });
	}
	return camps;
}

// Building icons: the game's frame and a fill that empties with the building's health.
const OBJ_ICON = {
	guardian: ["boss_health_psd", "boss_health_fill_psd", 46],
	base: ["boss_health_psd", "boss_health_fill_psd", 34],
	walker: ["boss_health_t2_psd", "boss_health_fill_t2_psd", 70],
	patron: ["boss_health_final_psd", "boss_health_final_fill_psd", 84],
};

function drawMap() {
	const [x0, y0, x1, y1] = live.bounds || DEFAULT_BOUNDS;
	// World to the 1000×1000 drawing: north up.
	const at = (x, y) => [+((x - x0) / (x1 - x0) * 1000).toFixed(1), +((y1 - y) / (y1 - y0) * 1000).toFixed(1)];
	const img = (name, x, y, size, extra = "") => `<image href="${MM}${name}.vtex_c" x="${(x - size / 2).toFixed(1)}" y="${(y - size / 2).toFixed(1)}" width="${size}" height="${size}" ${extra}/>`;
	// Team tints, the way the game washes its white icons.
	let out = `<defs>${Object.entries(TEAM_RGB).map(([t, [r, g, b]]) => `<filter id="tint-${t}"><feColorMatrix type="matrix" values="${r / 255} 0 0 0 0 0 ${g / 255} 0 0 0 0 0 ${b / 255} 0 0 0 0 0 1 0"/></filter>`).join("")}</defs>`;
	for (const [colour, pts] of MAPS[live.map]?.lanes || []) {
		const d = pts.map(([x, y], i) => `${i ? "L" : "M"}${at(x, y).join(" ")}`).join("");
		out += `<path class="mk-lane" d="${d}" stroke="${colour}"/>`;
	}
	// Ziplines in the colour of the team that may ride each stretch (white: both).
	// Buildings standing now, by their map names (none known: an older plugin, so all stand).
	const named = (live.objectives || []).filter(o => o.name);
	const alive = named.length ? new Set(named.map(o => o.name)) : { has: () => true };
	for (const rope of MAPS[live.map]?.zips || []) {
		const riders = zipRiders(rope, alive), owner = n => riders[rope.indexOf(n)];
		for (let i = 0; i + 1 < rope.length; i++) {
			const a = at(rope[i][0], rope[i][1]), b = at(rope[i + 1][0], rope[i + 1][1]);
			const mid = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
			// Each half takes its own end's owner, so a change of hands shows where it happens.
			out += zipPiece(owner(rope[i]), a, mid) + zipPiece(owner(rope[i + 1]), mid, b);
		}
	}
	if (mapLayers.camps) for (const c of campsOf(live.camps || [])) {
		const [x, y] = at(c.x, c.y);
		out += img(c.n >= 3 ? "neutral_large_psd" : c.n === 2 ? "neutral_medium_psd" : "neutral_small_psd", x, y, 36, `class="mk-camp"`);
	}
	if (mapLayers.troopers) for (const [team, tx, ty] of live.troopers || []) {
		const [x, y] = at(tx, ty);
		out += `<circle class="mk-trooper ${team === 2 ? "amber" : "sapphire"}" cx="${x}" cy="${y}" r="5"/>`;
	}
	if (mapLayers.objectives) {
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
			const [frame, fill, size] = OBJ_ICON[o.kind] || OBJ_ICON.guardian;
			const top = y + size / 2 - size * o.hp;
			out += `<g filter="url(#tint-${o.team})"><clipPath id="hp-${i}"><rect x="${x - size / 2}" y="${top.toFixed(1)}" width="${size}" height="${(size * o.hp).toFixed(1)}"/></clipPath>`
				+ img(frame, x, y, size) + img(fill, x, y, size, `clip-path="url(#hp-${i})"`) + `</g>`;
		});
	}
	if (mapLayers.heroes) for (const p of live.players) {
		if (p.x == null || p.team === "none") continue;
		const [x, y] = at(p.x, p.y), r = focusSlot === p.slot ? 34 : 24;
		const pic = p.heroId && window.ChaosGameImages[p.heroId] ? `<image href="game-image/${window.ChaosGameImages[p.heroId]}" x="${-r + 3}" y="${-r + 3}" width="${2 * r - 6}" height="${2 * r - 6}" clip-path="url(#mk-clip-${p.slot})"/>` : "";
		out += `<g class="mk-hero ${p.team} ${focusSlot === p.slot ? "focus" : ""}" transform="translate(${x} ${y})">`
			+ (p.yaw != null ? `<path class="arrow" d="M${r + 3} -7L${r + 13} 0L${r + 3} 7Z" transform="rotate(${-p.yaw})"/>` : "")
			+ `<clipPath id="mk-clip-${p.slot}"><circle r="${r - 3}"/></clipPath><circle class="ring" r="${r}"/>${pic}`
			+ `<circle class="hparc" r="${r + 4}" stroke-dasharray="${(2 * Math.PI * (r + 4) * (p.hp ?? 1)).toFixed(1)} 999" transform="rotate(-90)"/></g>`;
	}
	$("#mapMarks").innerHTML = out;
}

// The hero's official Chinese name (the plugin sends the English one).
const heroLabel = p => (p.heroId && window.ChaosHeroes.find(h => h[0] === p.heroId)?.[1]) || p.hero || "选择英雄中";
const souls = n => n >= 1000 ? `${(n / 1000).toFixed(1)}k` : String(n ?? 0);
function heroCard(p) {
	const dead = p.alive === false;
	const pic = p.heroId ? gameImg(p.heroId, "hero-pic") : "";
	return `<div class="hero-card ${p.team} ${dead ? "dead" : ""}" data-slot="${p.slot}">
		<div class="hero-por">${pic}${dead && p.respawn != null ? `<b>${p.respawn}</b>` : ""}${p.level ? `<em>${p.level}</em>` : ""}</div>
		<div class="hero-info">
			<div class="hero-name"><b>${esc(p.name)}</b>${p.bot ? "<small>BOT</small>" : ""}</div>
			<div class="hero-sub">${esc(heroLabel(p))}</div>
			<div class="hero-hp"><i style="width:${dead ? 0 : (p.hp ?? 1) * 100}%"></i></div>
			<div class="hero-stats"><span>${p.kills ?? 0}/${p.deaths ?? 0}/${p.assists ?? 0}</span><span class="souls">${souls(p.souls)} 魂</span></div>
		</div>
		<span class="hero-act"><button data-player="${p.slot}" data-act="team" title="换到另一队">${icon("swap")}</button><button data-player="${p.slot}" data-act="kick" title="踢出">${icon("x")}</button></span>
	</div>`;
}

function renderTeams() {
	for (const [side, el] of [["amber", $("#teamAmber")], ["sapphire", $("#teamSapphire")]]) {
		const list = live.players.filter(p => p.team === side);
		const kills = list.reduce((t, p) => t + (p.kills || 0), 0), total = list.reduce((t, p) => t + (p.souls || 0), 0);
		el.innerHTML = `<div class="team-head"><b>${TEAM_NAME[side]}</b><span>${kills} 杀 · ${souls(total)} 魂</span></div>`
			+ (list.length ? list.map(heroCard).join("") : `<div class="team-none">还没有玩家</div>`);
	}
	const rest = live.players.filter(p => p.team === "none");
	$("#unassigned").innerHTML = rest.length ? `未分队：${rest.map(p => `<span>${esc(p.name)}<button data-player="${p.slot}" data-act="kick" title="踢出">${icon("x")}</button></span>`).join("")}` : "";
}

function renderLive() {
	$("#liveEmpty").hidden = !!live;
	$("#liveBody").hidden = !live;
	if (!live) return;
	const m = modeById(live.mode);
	$("#liveMode").textContent = m ? m.title : live.mode;
	$("#liveMap").textContent = live.map;
	const bots = live.players.filter(p => p.bot).length;
	$("#liveCount").textContent = `${live.players.length - bots} 人${bots ? ` + ${bots} 机器人` : ""}`;
	const ev2 = id => EVENTS[id] || { title: id, cat: "ability" };
	$("#bonusList").innerHTML = live.bonus.length
		? live.bonus.map(b => `<li class="cat-${ev2(b.id).cat}" data-left="${b.left}"><b>${esc(ev2(b.id).title)}</b> <span>${fmtTime(b.left)}</span></li>`).join("")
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
	$$("#bonusList li[data-left] span").forEach(s => s.textContent = fmtTime(+s.parentElement.dataset.left));
	$("#mapIdle").hidden = !(live.idle || Date.now() - liveAt > 5000);
}

setInterval(() => {
	if (!live) return;
	live.uptime++;
	if (live.event && --live.event.left <= 0) live.event = null;
	if (live.next != null && live.next > 0) live.next--;
	for (const li of $$("#bonusList li[data-left]")) li.dataset.left = Math.max(0, li.dataset.left - 1);
	tickLive();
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
	const layer = e.target.closest("[data-layer]");
	if (layer) {
		mapLayers[layer.dataset.layer] = !mapLayers[layer.dataset.layer];
		layer.classList.toggle("on", mapLayers[layer.dataset.layer]);
		if (live) drawMap();
	}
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
	if (!input.value.trim() || !serverUp) return;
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
				setStatus(`已触发：${ev.title}`);
			});
			$(".tilegrid", g).appendChild(b);
		}
		groups.appendChild(g);
	}
	const pick = $("#bonusPick");
	for (const ev of window.ChaosEvents) pick.add(new Option(ev.title, ev.id));
	$("#bonusRun").addEventListener("click", () => run(`chaos_bonus ${pick.value}`));
})();
$$("[data-cmd]").forEach(b => b.addEventListener("click", () => run(b.dataset.cmd)));
$$("[data-open]").forEach(b => b.addEventListener("click", e => { e.preventDefault(); host.send({ type: "open", what: b.dataset.open }); }));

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
		case "modes":
			modes = [...window.ChaosBuiltinModes.map(b => withAdjustments(b, (m.adjusted || {})[b.id])), ...(m.custom || [])].map(withParams);
			if (m.selected) selectedId = m.selected;
			if (!modeById(selectedId)) selectedId = modes[0].id;
			if (m.edit) editId = m.edit;
			if (!modeById(editId)) editId = selectedId;
			if (!sideSaving) sideBuiltFor = null;
			sideSaving = false;
			renderModeGrid(); renderSide(); editMode(editId);
			if (m.status) $("#mStatus").textContent = m.status;
			break;
		case "current": currentId = m.mode; renderModeGrid(); renderSide(); renderModeList(); break;
		case "live":
			live = m.live;
			liveAt = Date.now();
			renderLive();
			break;
		case "confirmClose":
			confirmBox("关闭 Chaoslock", "服务器正在运行，关闭窗口会同时停止服务器。", "关闭").then(ok => ok && host.send({ type: "closeConfirmed" }));
			break;
	}
});
setState("stopped");
host.send({ type: "ready" });
