"use strict";
// The window's whole UI. It talks to the app through messages (WebView2's postMessage): the app
// sends state, log lines and settings; the page sends what the user did. Opened in a normal
// browser there's no app, and mock.js plays its part with made-up data.

const $ = (s, el = document) => el.querySelector(s);
const $$ = (s, el = document) => [...el.querySelectorAll(s)];
const host = window.chrome && window.chrome.webview
	? { send: m => window.chrome.webview.postMessage(m), on: fn => window.chrome.webview.addEventListener("message", e => fn(e.data)) }
	: window.MockHost;

const esc = s => String(s).replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);
const run = text => host.send({ type: "command", text });

// ── Pages ─────────────────────────────────────────────────────
let poolLoaded = false;
function showPage(page) {
	$$("#nav button").forEach(b => b.classList.toggle("active", b.dataset.page === page));
	$$(".page").forEach(s => s.classList.toggle("active", s.id === "page-" + page));
	if (page === "pool" && !poolLoaded) host.send({ type: "loadEventConfig" });
}
$$("#nav button").forEach(b => b.addEventListener("click", () => showPage(b.dataset.page)));

// ── Server state ──────────────────────────────────────────────
const STATES = {
	stopped: ["未启动", "stopped"], preparing: ["准备中…", "busy"], loading: ["加载地图中…", "busy"],
	running: ["运行中", "running"], stopping: ["停止中…", "busy"], failed: ["启动失败", "failed"],
};
let serverUp = false;
function setState(state, detail) {
	const [text, look] = STATES[state] || STATES.stopped;
	$("#state").dataset.state = look;
	$("#stateText").textContent = detail ? `${text} · ${detail}` : text;
	serverUp = state === "loading" || state === "running";
	const power = $("#power");
	const stop = serverUp || state === "stopping";
	power.className = stop ? "btn danger" : "btn primary";
	power.innerHTML = stop
		? `<svg class="ic"><use href="#i-stop"/></svg><span>${state === "stopping" ? "停止中…" : "停止"}</span>`
		: `<svg class="ic"><use href="#i-play"/></svg><span>${state === "preparing" ? "准备中…" : "启动服务器"}</span>`;
	power.disabled = state === "preparing" || state === "stopping";
	$$("[data-needs-server]").forEach(b => b.disabled = !serverUp);
	$$(".ev").forEach(b => b.disabled = !serverUp);
	$("#bonusPick").disabled = !serverUp;
	$("#eventsOffline").hidden = serverUp;
	if (!serverUp) setConnect(null);
}
$("#power").addEventListener("click", () => host.send({ type: serverUp ? "stop" : "start" }));

function setConnect(command, hints) {
	const ready = !!command;
	$("#connect").classList.toggle("ready", ready);
	$("#connectCmd").textContent = ready ? command
		: serverUp ? "等待服务器加载…" : "启动服务器后，这里显示朋友的加入命令";
	$("#copy").disabled = !ready;
	const hint = $("#joinHint");
	hint.hidden = !ready || !hints || !hints.length;
	if (!hint.hidden) hint.innerHTML = hints.map(h => esc(h).replace(/(connect \S+)/, "<code>$1</code>")).join(" · ");
}
$("#copy").addEventListener("click", () => {
	host.send({ type: "copy", text: $("#connectCmd").textContent });
	const b = $("#copy");
	b.innerHTML = `<svg class="ic"><use href="#i-check"/></svg>`;
	setStatus("加入命令已复制");
	setTimeout(() => b.innerHTML = `<svg class="ic"><use href="#i-copy"/></svg>`, 1500);
});

// ── More menu, confirmations ──────────────────────────────────
const more = $("#more");
$("#moreBtn").addEventListener("click", e => { e.stopPropagation(); more.hidden = !more.hidden; });
document.addEventListener("click", e => { if (!more.contains(e.target)) more.hidden = true; });
$("#restartMatch").addEventListener("click", async () => {
	more.hidden = true;
	if (await confirmBox("重新开始比赛", "重新加载地图并按标准流程开局：所有人在出生点热身，之后滑索出发，自动分路。当前对局会结束。"))
		run("chaos_restart");
});

function confirmBox(title, text, ok = "确定") {
	$("#modalTitle").textContent = title;
	$("#modalText").textContent = text;
	$("#modalOk").textContent = ok;
	$("#modal").hidden = false;
	return new Promise(resolve => {
		const done = answer => { $("#modal").hidden = true; $("#modalOk").onclick = $("#modalCancel").onclick = null; resolve(answer); };
		$("#modalOk").onclick = () => done(true);
		$("#modalCancel").onclick = () => done(false);
	});
}

// ── Banner, status line, versions ─────────────────────────────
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

$("#restartApp").addEventListener("click", async () => {
	if (serverUp && !await confirmBox("重启以更新", "重启程序会同时停止服务器。", "重启")) return;
	host.send({ type: "restartApp" });
});

// ── Log ───────────────────────────────────────────────────────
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
	} else {
		div.textContent = text;
	}
	return div;
}
const atBottom = () => logEl.scrollHeight - logEl.scrollTop - logEl.clientHeight < 40;
function appendLog(entries) {
	const stick = atBottom();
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
	const visible = log.filter(shows);
	for (const e of visible.slice(-DOM_MAX)) frag.appendChild(lineEl(e));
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

// ── Steppers ──────────────────────────────────────────────────
function stepper(el, onChange) {
	const input = $("input", el), [down, up] = $$("button", el);
	const min = +el.dataset.min, max = +el.dataset.max, step = +(el.dataset.step || 1), dec = +(el.dataset.decimals || 0);
	const set = v => { input.value = Math.min(max, Math.max(min, Math.round(v / step) * step)).toFixed(dec); onChange && onChange(); };
	down.addEventListener("click", () => set(+input.value - step));
	up.addEventListener("click", () => set(+input.value + step));
	input.addEventListener("change", () => set(+input.value || min));
	input.addEventListener("wheel", e => { if (document.activeElement === input) { e.preventDefault(); set(+input.value + (e.deltaY < 0 ? step : -step)); } });
	return { get: () => +input.value, set: v => { input.value = (+v).toFixed(dec); } };
}
const stepperHtml = (min, max, step = 1, decimals = 0, cls = "") =>
	`<span class="stepper ${cls}" data-min="${min}" data-max="${max}" data-step="${step}" data-decimals="${decimals}"><button type="button">−</button><input inputmode="decimal"><button type="button">+</button></span>`;

// ── Events page ───────────────────────────────────────────────
(function buildEvents() {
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
$$("[data-cmd]").forEach(b => b.addEventListener("click", () => { run(b.dataset.cmd); more.hidden = true; }));
$$("[data-open]").forEach(b => b.addEventListener("click", e => { e.preventDefault(); host.send({ type: "open", what: b.dataset.open }); }));

// ── Event pool page ───────────────────────────────────────────
const TIMING = [
	{ key: "IntervalSeconds", label: "定时事件间隔（秒）", min: 10, max: 1800, step: 5 },
	{ key: "FirstEventDelaySeconds", label: "开局后第一个事件（秒）", min: 1, max: 1800, step: 5 },
	{ key: "BonusDurationSeconds", label: "额外事件时长（秒）", min: 10, max: 1800, step: 5 },
	{ key: "WarmupSeconds", label: "热身时长（秒）", min: 0, max: 600, step: 5 },
	{ key: "UnseenEventBoost", label: "未出现事件加成（倍）", min: 1, max: 10, step: 0.5, decimals: 1 },
];
const timing = {}, pool = {};
(function buildPool() {
	const t = $("#timing");
	for (const f of TIMING) {
		const label = document.createElement("label");
		label.innerHTML = `<span>${f.label}</span>${stepperHtml(f.min, f.max, f.step, f.decimals || 0)}`;
		t.appendChild(label);
		timing[f.key] = stepper($(".stepper", label));
	}
	const list = $("#pool");
	for (const ev of window.ChaosEvents) {
		const row = document.createElement("div");
		row.className = `prow cat-${ev.cat}`;
		row.innerHTML = `<label class="switch"><input type="checkbox"><span></span></label>
			<div class="name" title="${ev.id}"><i></i><b>${esc(ev.title)}</b></div>
			${stepperHtml(0, 100, 1, 0, "small")}
			<div class="chance"><em></em><div class="bar"><i></i></div></div>`;
		const on = $("input[type=checkbox]", row);
		const weight = stepper($(".stepper", row), updateChances);
		on.addEventListener("change", updateChances);
		pool[ev.id] = { row, on, weight };
		list.appendChild(row);
	}
})();
function updateChances() {
	const total = Object.values(pool).reduce((s, p) => s + (p.on.checked ? p.weight.get() : 0), 0);
	for (const p of Object.values(pool)) {
		const live = p.on.checked && p.weight.get() > 0 && total > 0;
		const share = live ? p.weight.get() / total : 0;
		p.row.classList.toggle("off", !live);
		$("em", p.row).textContent = live ? `${(share * 100).toFixed(1)}%` : "不会出现";
		$(".bar i", p.row).style.width = `${Math.min(100, share * 100 * 4)}%`;
	}
}
function fillPool(m) {
	poolLoaded = true;
	for (const f of TIMING) if (m.timing && m.timing[f.key] != null) timing[f.key].set(m.timing[f.key]);
	for (const [id, p] of Object.entries(pool)) {
		const e = (m.events || {})[id] || {};
		p.on.checked = e.enabled !== false;
		p.weight.set(e.weight ?? 10);
	}
	updateChances();
}
$("#poolSave").addEventListener("click", () => {
	const events = {};
	for (const [id, p] of Object.entries(pool)) events[id] = { enabled: p.on.checked, weight: p.weight.get() };
	const t = {};
	for (const f of TIMING) t[f.key] = timing[f.key].get();
	host.send({ type: "saveEventConfig", timing: t, events });
});
$("#poolReload").addEventListener("click", () => host.send({ type: "loadEventConfig" }));
$("#poolDefaults").addEventListener("click", () => {
	for (const p of Object.values(pool)) { p.on.checked = true; p.weight.set(10); }
	updateChances();
	$("#poolStatus").textContent = "已恢复默认权重，保存后生效";
});

// ── Server settings page ──────────────────────────────────────
const form = $("#serverForm");
const maxPlayers = stepper($("[name=maxPlayers]").parentElement);
const port = stepper($("[name=port]").parentElement);
let sdr = true;
function setSdr(on) {
	sdr = on;
	$$("#sdrSeg button").forEach(b => b.classList.toggle("on", (b.dataset.sdr === "1") === on));
	$("#sdrHint").textContent = on ? "推荐：不用端口转发，朋友用加入命令连接。中继地址每次开服都会变。"
		: "需要在路由器把 UDP 端口转发到这台电脑，外网朋友用你的公网 IP 连接。";
}
$$("#sdrSeg button").forEach(b => b.addEventListener("click", () => setSdr(b.dataset.sdr === "1")));
function fillSettings(s) {
	for (const k of ["name", "password", "map", "deadlockDir", "updateUrl"]) form.elements[k].value = s[k] ?? "";
	maxPlayers.set(s.maxPlayers ?? 12);
	port.set(s.port ?? 27015);
	setSdr(s.sdr !== false);
}
form.addEventListener("submit", e => {
	e.preventDefault();
	const v = k => form.elements[k].value;
	if (/["\r\n]/.test(v("name") + v("password"))) {
		$("#serverStatus").textContent = "服务器名称和密码不能包含英文双引号或换行";
		return;
	}
	host.send({ type: "saveSettings", data: {
		name: v("name").trim(), password: v("password"), map: v("map"), maxPlayers: maxPlayers.get(),
		sdr, port: port.get(), deadlockDir: v("deadlockDir").trim(), updateUrl: v("updateUrl").trim(),
	} });
});
$("#checkUpdates").addEventListener("click", () => host.send({ type: "checkUpdates" }));

// ── Messages from the app ─────────────────────────────────────
host.on(m => {
	switch (m.type) {
		case "state": setState(m.state, m.detail); break;
		case "connect": setConnect(m.command, m.hints); break;
		case "log": appendLog(m.entries); break;
		case "progress": case "status": setStatus(m.text); break;
		case "versions": $("#versions").textContent = `程序 v${m.app} · 插件 v${m.plugin}`; break;
		case "banner": showBanner(m.text, m.tone, m.seconds); break;
		case "appUpdate":
			$("#restartApp span").textContent = `重启以更新到 v${m.version}`;
			$("#restartApp").hidden = false;
			break;
		case "settings": fillSettings(m.data); break;
		case "serverStatus": $("#serverStatus").textContent = m.text; break;
		case "eventConfig": fillPool(m); $("#poolStatus").textContent = m.error || (m.file ? `已读取 ${m.file}` : ""); break;
		case "poolStatus": $("#poolStatus").textContent = m.text; break;
		case "confirmClose":
			confirmBox("关闭 Chaoslock", "服务器正在运行，关闭窗口会同时停止服务器。", "关闭").then(ok => ok && host.send({ type: "closeConfirmed" }));
			break;
	}
});
setState("stopped");
host.send({ type: "ready" });
