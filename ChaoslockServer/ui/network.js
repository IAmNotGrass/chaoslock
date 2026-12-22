"use strict";

// Only request socket summaries while the network view is visible. A probe may need
// multiple reads before Steam finishes measuring, but an old request cannot replace a new one.
function setupNetwork() {
	const regions = { "": "自动选择", hkg: "香港", sgp: "新加坡", tyo: "东京", seo: "首尔" };
	const group = $("#relayOptions"), probe = $("#relayProbe"), panel = $("#liveNetwork");
	const status = $("#relayStatus"), note = $("#relayNote"), info = $("#netState");
	let region = "", results = {}, sample = null, statsError = "", lastTime = "";
	const menu = $("#relayMenu"), choices = $("#relayChoices"), refresh = $("#relayRefresh"), message = $("#relayMessage");
	let sequence = 0, measuring = false, started = 0, retry, interval, measuredAt = 0;
	const pending = new Map();
	const active = () => !document.hidden && panel.classList.contains("active") && $("#page-live").classList.contains("active");
	const sdr = () => serverUp && invitation ? /(?:^|; )connect \[A:/.test(invitation) : room.sdr;
	const ready = () => serverUp && !!invitation && sdr();
	const unit = (value, suffix = " ms") => Number.isFinite(value) ? value + suffix : "—";

	function request(action, code) {
		if (pending.has(action)) return;
		const request = ++sequence;
		const timeout = setTimeout(() => receive({ action, request, error: "服务器响应超时" }), 10000);
		pending.set(action, { request, timeout });
		host.send({ type: "network", action, region: code, request });
	}
	function cancel(action) {
		clearTimeout(pending.get(action)?.timeout);
		pending.delete(action);
	}
	function notice(text, error = false) {
		status.textContent = text;
		status.classList.toggle("net-error", error);
		message.hidden = !error;
		message.textContent = error ? text : "";
	}
	function updateOptions() {
		const busy = pending.has("region") || ["preparing", "loading", "stopping"].includes(serverState);
		menu.hidden = !ready();
		if (menu.hidden) menu.open = false;
		$("#relayCurrent").textContent = region ? regions[region] : "自动";
		refresh.disabled = !ready() || busy || measuring;
		$("span", refresh).textContent = measuring ? "测速中" : "刷新";
		for (const button of choices.children) {
			const code = button.dataset.region;
			button.setAttribute("aria-pressed", code === region);
			button.disabled = busy;
			if (code) $("small", button).textContent = unit(results[code]?.direct);
		}
		for (const button of group.children) {
			const code = button.dataset.region;
			button.setAttribute("aria-pressed", code === region);
			button.disabled = busy || !sdr();
			if (!code) continue;
			const data = results[code] || {};
			$(".direct", button).textContent = unit(data.direct);
			$(".best", button).textContent = unit(data.best);
			const via = Object.hasOwn(regions, data.via) && regions[data.via];
			$(".via", button).textContent = via ? "经" + via : "优选";
		}
		probe.disabled = !ready() || busy || measuring;
		$("span", probe).textContent = !serverUp ? "开服后测速" : measuring ? "测速中…" : lastTime ? "重新测速" : "测试延迟";
		note.textContent = !sdr() ? "直连 IP 模式未启用 Steam 中继" : !serverUp ? "测速使用本机服务器，无需玩家加入。"
			: region ? "仅指定服务器端入口，已有连接可能需要重连。" : "Steam 自动选路。延迟从服务器测得。";
	}
	for (const [code, name] of Object.entries(regions)) {
		const button = document.createElement("button");
		button.className = "btn";
		button.dataset.region = code;
		button.innerHTML = `<strong>${name}</strong>${icon("check")}` + (code
			? '<small>直达<b class="direct">—</b></small><small><span class="via">优选</span><b class="best">—</b></small>'
			: '<small>由 Steam 选择</small><small>推荐</small>');
		const row = document.createElement("button");
		row.className = "btn ghost";
		row.dataset.region = code;
		row.innerHTML = icon("check") + name + (code ? "<small>—</small>" : "");
		row.onclick = button.onclick = () => {
			if (region === code) { menu.open = false; return; }
			notice("正在设置…");
			request("region", code);
			updateOptions();
		};
		group.appendChild(button);
		choices.appendChild(row);
	}
	function measure() {
		if (!ready() || measuring || pending.has("region")) return;
		measuring = true;
		started = Date.now();
		results = {};
		measuredAt = 0;
		lastTime = "";
		notice("读取 Steam 测量结果…");
		updateOptions();
		request("probe");
	}
	probe.onclick = refresh.onclick = measure;
	menu.ontoggle = () => {
		if (menu.open && Date.now() - measuredAt > 30000) measure();
	};
	document.addEventListener("click", e => {
		if (!menu.contains(e.target)) menu.open = false;
	});
	document.addEventListener("keydown", e => {
		if (menu.open && e.key === "Escape") {
			menu.open = false;
			$("summary", menu).focus();
		}
	});

	function monitor() {
		const people = serverUp ? (live?.players || []).filter(p => !p.bot) : [];
		$("#netCpu").textContent = unit(sample?.cpu, "%");
		$("#netUp").textContent = unit(sample?.upload, " KB/s");
		$("#netDown").textContent = unit(sample?.download, " KB/s");
		const loss = n => `<td class="${n >= 5 ? "net-high" : n > 0 ? "net-loss" : ""}">${unit(n, "%")}</td>`;
		const rows = people.map(p => {
			const row = sample?.rows.find(r => r.slot === p.slot && r.name === p.name) || {};
			const route = row.kind === "direct" ? "直连" : row.kind === "relay" ? (row.pop && Object.hasOwn(regions, row.pop) ? regions[row.pop] : row.pop || "中继") : "—";
			return `<tr><td title="${esc(p.name)}">${esc(p.name)}</td><td>${esc(route)}</td><td>${unit(row.ping)}</td>
				<td>${unit(row.jitter)}</td>${loss(row.toServer)}${loss(row.toPlayer)}</tr>`;
		}).join("");
		$("#netPlayers").innerHTML = rows;
		info.textContent = !serverUp ? "尚未开服" : statsError || (!people.length ? "等待玩家加入"
			: !sample?.rows.length ? "等待连接统计" : "");
		info.classList.toggle("net-error", !!statsError);
	}
	function receive(m) {
		if (!pending.has(m.action) || pending.get(m.action).request !== m.request) return;
		cancel(m.action);
		if (m.action === "stats") {
			sample = m.data || null;
			statsError = m.error || "";
			monitor();
			return;
		}
		if (m.action === "region") {
			if (!m.error) {
				region = m.data;
				if (menu.open) {
					menu.open = false;
					$("summary", menu).focus();
				}
			}
			notice(m.error || (serverUp ? "服务器已确认" : "已保存"), !!m.error);
		} else if (m.action === "probe") {
			if (!m.error && !m.data && Date.now() - started < 24000) {
				retry = setTimeout(() => request("probe"), 2500);
				return;
			}
			measuring = false;
			if (m.data) {
				results = m.data;
				measuredAt = Date.now();
				lastTime = new Date(measuredAt).toLocaleTimeString("zh-CN", { hour12: false });
				if (message.hidden && !pending.has("region")) notice(lastTime + " 读取");
			} else notice(m.error || "测速超时，请重试", true);
		}
		updateOptions();
	}
	function sync() {
		clearInterval(interval);
		if (!active() || !serverUp) {
			cancel("stats");
			statsError = "";
			sample = null;
		} else {
			request("stats");
			interval = setInterval(() => request("stats"), 5000);
		}
		// The toolbar uses the same readings on every page. Only a new server
		// or a switch to direct IP invalidates these measurements.
		if (!ready()) {
			clearTimeout(retry);
			cancel("probe");
			measuring = false;
			started = measuredAt = 0;
			results = {};
			lastTime = "";
			notice("");
		} else if (!started) measure();
		updateOptions();
		monitor();
	}
	$$("#liveTabs button").forEach(button => button.onclick = () => {
		const net = button.dataset.view === "network";
		pressOne($("#liveTabs"), button);
		panel.classList.toggle("active", net);
		$("#liveOverview").classList.toggle("active", !net);
		if (!net) renderLive();
		sync();
	});
	document.addEventListener("visibilitychange", sync);
	return { sync, receive, setRegion(code) { region = Object.hasOwn(regions, code) ? code : ""; updateOptions(); }, updateOptions };
}
