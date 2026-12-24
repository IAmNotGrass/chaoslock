"use strict";
// Stands in for the app when the page is opened in a plain browser (design preview): answers the
// page's messages with made-up data and plays a server start. Not loaded inside the app.
window.MockHost = (() => {
	const tx = globalThis.window?.ChaosLang?.text ?? ((s, ...args) => typeof s === "string" ? s : String.raw({ raw: s }, ...args));
	let listener = () => {};
	const emit = m => setTimeout(() => listener(structuredClone(m)), 0);
	const log = (t, k = "info", key = true) => emit({ type: "log", entries: [{ t, k, key }] });
	const later = (ms, fn) => setTimeout(fn, ms);
	let up = false, chatter, current = null, selected = null;

	const settings = { name: "Chaoslock", password: "", map: "dl_midtown", maxPlayers: 12, sdr: true, port: 27015, deadlockDir: "", devMode: true };
	const modes = [];
	const sendModes = extra => emit({ type: "modes", selected, custom: modes, ...extra });
	// Like the app: getting ready starts when the window opens, stage by stage.
	const readiness = stage => {
		const order = ["components", "sync", "done"], at = order.indexOf(stage);
		const st = step => at > order.indexOf(step) ? "ok" : stage === step ? "busy" : "todo";
		emit({ type: "readiness", items: [
			{ label: tx("游戏目录"), state: "ok", detail: "d:\\steam\\steamapps\\common\\Deadlock" },
			{ label: tx("服务器组件"), state: st("components"), detail: st("components") === "ok" ? tx("Deadworks 和 .NET 运行时已就绪") : st("components") === "busy" ? tx("下载和检查 Deadworks、.NET 运行时（第一次约 40 MB）") : tx("等待中") },
			{ label: tx("同步游戏文件"), state: st("sync"), detail: st("sync") === "ok" ? tx("完成") : st("sync") === "busy" ? tx("从你的 Deadlock 链接游戏文件，不下载也不占额外空间") : tx("等待中") },
		] });
	};

	const players = [
		{ slot: 0, name: "原神低手", team: "amber", hero: "劳什", heroId: "hero_lash" },
		{ slot: 1, name: "LoGaz", team: "amber", hero: "海泽", heroId: "hero_haze" },
		{ slot: 2, name: "小明", team: "amber", hero: "亚伯兰", heroId: "hero_atlas" },
		{ slot: 3, name: "momo", team: "amber", hero: "哈雷黛", heroId: "hero_astro" },
		{ slot: 4, name: "Bot Bebop", team: "amber", hero: "比波普", heroId: "hero_bebop", bot: true },
		{ slot: 5, name: "Kaze", team: "sapphire", hero: "七号", heroId: "hero_gigawatt" },
		{ slot: 6, name: "海盐", team: "sapphire", hero: "黏液", heroId: "hero_viscous" },
		{ slot: 7, name: "阿杰", team: "sapphire", hero: "黄蜂", heroId: "hero_hornet" },
		{ slot: 8, name: "Bot Lady Geist", team: "sapphire", hero: "盖斯特夫人", heroId: "hero_ghost", bot: true },
		{ slot: 9, name: "Bot Violet", team: "sapphire", hero: "阿紫", heroId: "hero_artist", bot: true },
		{ slot: 10, name: "老王", team: "amber", hero: "大和", heroId: "hero_yamato" },
		{ slot: 11, name: "Bot Paradox", team: "sapphire", hero: "悖论", heroId: "hero_chrono", bot: true },
		{ slot: 12, name: "路人甲", team: "none" },
	];
	// A match on dl_midtown in world units, for the 对局 page's map. Buildings and camps are where
	// the map has them; guardians, heroes and troopers are made up.
	const WORLD = (() => {
		const r = (a, b) => a + Math.random() * (b - a);
		// The lanes from Amber's end (south) to Sapphire's (north), by lane number: the app's lane lines, simplified.
		const LANES = {
			1: [[-2275,-7401],[-4434,-6160],[-6761,-4078],[-8115,-2452],[-7647,226],[-6970,3251],[-5212,5396],[-3672,6091],[252,6691]],
			4: [[-1280,-7440],[-1301,-4098],[-112,-2580],[130,2529],[1307,4172],[1288,7520]],
			6: [[-298,-7390],[2301,-6409],[3979,-5236],[5718,-3936],[7058,-2041],[7869,1144],[7319,2698],[6402,4724],[3978,6386],[2223,7377]],
		};
		// A point t (0 = Amber's end, 1 = Sapphire's) of the way along a lane.
		const along = (lane, t) => {
			const pts = LANES[lane], len = [];
			for (let i = 1; i < pts.length; i++) len.push(Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]));
			let left = Math.max(0, Math.min(1, t)) * len.reduce((a, b) => a + b);
			for (let i = 0; i < len.length; i++) {
				if (left <= len[i] || i === len.length - 1) {
					const k = Math.min(1, left / len[i]);
					return [pts[i][0] + (pts[i + 1][0] - pts[i][0]) * k, pts[i][1] + (pts[i + 1][1] - pts[i][1]) * k];
				}
				left -= len[i];
			}
		};
		// Where each lane's troopers meet; it drifts as the waves push.
		const front = { 1: 0.47, 4: 0.52, 6: 0.5 };
		// Each hero's lane, two per lane per team (the mock's own; the page doesn't show lanes). They stand
		// a little behind the front on their own side.
		const LANE_OF = { 0: 1, 1: 1, 2: 4, 3: 4, 4: 6, 5: 1, 6: 1, 7: 4, 8: 4, 9: 6, 10: 6, 11: 6 };
		const post = p => along(LANE_OF[p.slot], front[LANE_OF[p.slot]] + (p.team === "amber" ? -0.04 : 0.04));
		const objectives = [["patron","sapphire",1280,8048],["patron","amber",-1280,-8034],["walker","sapphire",-5416,5024],["walker","sapphire",6444,4776],["walker","amber",5628,-5060],["walker","amber",-6272,-4736],["walker","amber",-1288,-3472],["walker","sapphire",1288,3472],["base","amber",-1072,-5454],["base","amber",-1488,-5459],["base","amber",480,-6756],["base","amber",480,-6396],["base","amber",-3040,-6396],["base","amber",-3040,-6756],["base","sapphire",1496,5454],["base","sapphire",1064,5454],["base","sapphire",-480,6396],["base","sapphire",-480,6788],["base","sapphire",3040,6396],["base","sapphire",3040,6788]]
			.map(([kind, team, x, y]) => ({ kind, team, x, y, hp: kind === "patron" ? 1 : +r(0.55, 1).toFixed(2) }));
		// One Patron is in its second phase, the other has lost part of its first.
		Object.assign(objectives[0], { phase: 1, hp: 0.62 });
		Object.assign(objectives[1], { phase: 2, hp: 0.45 });
		for (const lane of [1, 4, 6]) for (const [team, t] of [["amber", 0.36], ["sapphire", 0.64]]) {
			const [x, y] = along(lane, t);
			objectives.push({ kind: "guardian", team, x: Math.round(x), y: Math.round(y), hp: +r(0.3, 1).toFixed(2) });
		}
		objectives.push({ kind: "midboss", team: "none", x: 0, y: 0, hp: 0.86 });
		// dl_midtown info_neutral_trooper_camp origins by subclass. Live data comes from each team's minimap.
		const camps = {
			small: [[-1297,928],[1344,-992],[6304,964],[-7168,-1280]],
			medium: [[-5024,-680],[4288,1024],[-4480,2560],[4480,-1920],[1920,-3488],[-4480,-3840],[5696,-1728],[-5696,1664],[-5504,-3680],[5824,3984],[6304,2208],[-5824,-2400],[3776,1856],[-4000,-1696],[-1920,-864],[1952,832],[-8624,4264],[8000,-4736],[-2432,2560],[3328,3712],[-7959,2040],[4736,3728],[7936,-2288],[-3318,-1260]],
			large: [[-4916,-1792],[4544,1856],[3872,-4000],[-3520,-4384],[3136,-3888],[2392,-2792],[-3808,4024],[-832,3904],[-2976,2560],[3808,3704],[9184,0],[-9248,0]],
			vault: [[3248,-1888],[-3264,-1600],[4160,2784],[2208,-960],[-2220,1024],[5792,-1248],[-5728,1216],[-5920,-1184],[5912,1348],[-2176,3040],[-2176,2080]],
		};
		const mapMarkers = [2, 3].flatMap(team => Object.entries(camps).flatMap(([kind, points]) =>
			points.map(([x, y]) => ({ team, kind, x, y }))));
		const troopers = [];
		let entity = 300;
		for (const lane of [1, 4, 6]) for (const [team, dir] of [[2, 1], [3, -1]]) for (let i = 0; i < 4; i++) troopers.push({ id: entity++, team, dir, lane, t: front[lane] - dir * (0.1 + i * 0.012) });
		const pos = {};
		function place(p) {
			if (p.team === "none") return;
			LANE_OF[p.slot] ??= [1, 4, 6][p.slot % 3];
			const [x, y] = post(p);
			pos[p.slot] = { x: x + r(-500, 500), y: y + r(-500, 500), vx: 0, vy: 0, hp: r(0.4, 1), dead: p.slot === 3 ? 12 : 0, level: Math.floor(r(8, 19)), souls: Math.floor(r(9000, 24000)), k: Math.floor(r(0, 8)), d: Math.floor(r(0, 6)), a: Math.floor(r(1, 10)) };
		}
		players.forEach(place);
		return {
			place,
			// dt seconds of play. Heroes walk with a velocity that turns slowly, like players do.
			step(dt) {
				for (const lane in front) front[lane] = Math.max(0.3, Math.min(0.7, front[lane] + r(-0.006, 0.006) * dt));
				for (const t of troopers) {
					t.t += t.dir * 0.009 * dt;
					// A trooper reached the front: a new one (a new entity) further back on its side.
					if (t.dir * (t.t - front[t.lane]) > 0) { t.t = front[t.lane] - t.dir * r(0.12, 0.16); t.id = entity++; }
					[t.x, t.y] = along(t.lane, t.t);
				}
				for (const p of players) {
					const s = pos[p.slot];
					if (!s) continue;
					if (s.dead) { if ((s.dead -= dt) <= 0) { s.dead = 0; s.hp = 1; s.y = p.team === "amber" ? -7000 : 7000; } continue; }
					// Wander about the hero's post on its lane, pulled back towards it.
					const [px, py] = post(p);
					s.vx = Math.max(-420, Math.min(420, 0.8 * s.vx + 0.12 * (px - s.x) + r(-170, 170)));
					s.vy = Math.max(-420, Math.min(420, 0.8 * s.vy + 0.12 * (py - s.y) + r(-170, 170)));
					s.x += s.vx * dt;
					s.y += s.vy * dt;
					s.hp = Math.max(0.05, Math.min(1, s.hp + r(-0.08, 0.06) * dt));
					if (Math.random() < 0.2 * dt) s.souls += Math.floor(r(40, 260));
				}
				const boss = objectives.find(o => o.kind === "midboss");
				boss.hp = +Math.max(0.1, boss.hp - r(0, 0.01) * dt).toFixed(2);
			},
			apply(state) {
				state.bounds = [-10752, -10752, 10752, 10752];
				state.objectives = objectives.map(o => ({ ...o }));
				state.mapMarkers = mapMarkers;
				state.troopers = troopers.map(t => [t.team, Math.round(t.x), Math.round(t.y), t.id]);
				for (const p of state.players) {
					const s = pos[p.slot];
					if (!s) continue;
					Object.assign(p, { alive: !s.dead, respawn: s.dead ? Math.ceil(s.dead) : null, hp: s.dead ? 0 : +s.hp.toFixed(2), x: s.dead ? null : Math.round(s.x), y: s.dead ? null : Math.round(s.y), yaw: s.dead ? null : Math.round(Math.atan2(s.vy, s.vx) * 180 / Math.PI), level: s.level, souls: s.souls, kills: s.k, deaths: s.d, assists: s.a });
				}
			},
		};
	})();
	let liveState = null, watching = false;
	function pushLive() { if (watching) emit({ type: "live", live: liveState }); }
	// Like the plugin's state lines: a fresh picture of the match four times a second.
	setInterval(() => {
		if (!liveState || !watching) return;
		if (liveState.map !== "dl_hideout") {
			if (!liveState.paused) WORLD.step(0.25);
			WORLD.apply(liveState);
		}
		pushLive();
	}, 250);
	setInterval(() => {
		if (!liveState) return;
		liveState.uptime++;
		if (liveState.paused) return;
		if (liveState.event) liveState.event.left = Math.max(0, liveState.event.left - 1);
		if (liveState.next) liveState.next--;
		liveState.bonus = liveState.bonus.filter(b => --b.left > 0);
	}, 1000);
	function beginMatch(modeId, waiting = false) {
		const m = modes.find(x => x.id === modeId);
		current = selected = modeId;
		emit({ type: "current", mode: modeId, snapshot: m });
		liveState = { mode: modeId, map: waiting ? "dl_hideout" : "dl_midtown", uptime: 0, players: structuredClone(players), event: null, next: m.random.on ? m.random.first : null, bonus: [] };
		emit({ type: "stageMap", map: liveState.map });
		if (waiting) {
			liveState.players = liveState.players.filter(p => !p.bot);
			liveState.room = { phase: "practice", starting: false, joining: 0 };
			liveState.next = null;
			for (const p of liveState.players) { p.participant = !p.bot; p.ready = false; }
		}
		if (watching && !waiting) WORLD.apply(liveState);
		pushLive();
		if (m.random.on && !waiting) later(m.random.first * 1000, () => {
			if (!liveState || liveState.room || current !== modeId) return;
			liveState.event = { id: "lash_kit", left: m.random.interval, total: m.random.interval };
			liveState.next = null;
			liveState.bonus = [{ id: "giants_tiny", left: 130, total: 180 }];
			pushLive();
			log(`[deadworks] [INF] [managed] [Chaos] Started lash_kit (main) for 3 players`, "server");
		});
	}

	function start(modeId, inProgress = false) {
		const room = structuredClone(settings);
		emit({ type: "state", state: "preparing" });
		const steps = [[tx("查找 Deadlock"), "step"], ["d:\\steam\\steamapps\\common\\Deadlock", "ok"], [tx("准备 Deadworks"), "step"], ["v0.6.9", "ok"], [tx("同步游戏文件到服务器目录"), "step"], [tx("完成"), "ok"], [tx("安装 Chaoslock 插件"), "step"], [tx("插件已安装"), "ok"]];
		steps.forEach(([t, k], i) => later(180 * i, () => { log(t, k); emit({ type: "progress", text: t }); }));
		later(1600, () => {
			emit({ type: "state", state: "loading" });
			log(tx("服务器已启动，正在加载地图…"), "ok");
			log("[deadworks] [INF] [managed] [PluginLoader] Loaded plugin: Chaoslock", "server");
		});
		later(3400, () => {
			up = true;
			emit({ type: "state", state: "running", detail: inProgress ? "dl_midtown" : "dl_hideout" });
			const address = room.sdr ? "connect [A:1:3913402375:45624]" : `connect 192.168.1.2:${room.port}`;
			emit({ type: "connect", command: room.password ? `password ${room.password}; ${address}` : address });
			log(tx`服务器已就绪！朋友加入命令：${address}`, "ok");
			emit({ type: "progress", text: "" });
			beginMatch(modeId, !inProgress);
			// The match is recorded while the server runs.
			replays.runningRecords = replays.record;
			if (replays.record) {
				replays.recording = "auto-20261122-2105-dl_midtown-Chaoslock.dem";
				replays.list.unshift({ name: replays.recording, size: 31_200_000, modified: Math.floor(Date.now() / 1000), seconds: null });
			}
			sendReplays();
			chatter = setInterval(() => log(`Total troopers last minute: avg:61 peak:84`, "server", false), 5000);
		});
	}
	function stop() {
		emit({ type: "state", state: "stopping" });
		clearInterval(chatter);
		later(900, () => {
			const rec = replays.list.find(r => r.name === replays.recording);
			if (rec) rec.seconds = 1265;
			Object.assign(replays, { recording: null, runningRecords: null });
			sendReplays();
			up = false; current = null; liveState = null; emit({ type: "current", mode: null }); emit({ type: "state", state: "stopped" }); log(tx("服务器已退出（退出码 0）。"), "warn"); });
	}

	const now = Math.floor(Date.now() / 1000);
	const replays = {
		record: true, keepDays: 3, runningRecords: null, recording: null,
		list: [
			{ name: "auto-20261120-2031-dl_midtown-Chaoslock.dem", size: 98_400_000, modified: now - 3600, seconds: 2312.4 },
			{ name: "auto-20261119-2214-dl_midtown-Chaoslock.dem", size: 121_700_000, modified: now - 86400, seconds: 2856 },
			{ name: "auto-20261118-2302-dl_streetbrawl-Chaoslock.dem", size: 4_100_000, modified: now - 2 * 86400, seconds: null },
		],
	};
	const sendReplays = () => emit({ type: "replays", ...structuredClone(replays) });

	return {
		on: fn => { listener = fn; },
		send: m => {
			switch (m.type) {
				case "ready": {
					// ?demo=home | live | replays | modes opens the page in that state (README screenshots, tools/screenshots.sh).
					const demo = new URLSearchParams(location.search).get("demo");
					emit({ type: "versions", app: "0.10.0" });
					emit({ type: "settings", data: settings });
					if (demo === "live" || demo === "replays") {
						const example = window.ChaosNewMode("custom-demo", tx("演示对局"));
						example.random.on = example.bonus.on = true;
						modes.push(example);
						selected = example.id;
					}
					sendModes({});
					sendReplays();
					if (demo) readiness("done");
					else { readiness("components"); later(1800, () => readiness("sync")); later(3600, () => readiness("done")); }
					log("服务器文件放在独立目录（C:\\Users\\LoGaz\\AppData\\Local\\Chaoslock），不会修改 Deadlock 游戏目录。");
					const go = (page, then) => later(50, () => { document.querySelector(`[data-page=${page}]`).click(); then && then(); });
					if (demo === "live") { start(selected, true); later(3600, () => go("live")); }
					else if (demo === "replays") { start(selected); later(3600, () => go("replays")); }
					else if (demo === "modes") go("modes");
					break;
				}
				case "copy": return navigator.clipboard.writeText(m.text);
				case "start": Object.assign(settings, m.room); start(m.mode.id); break;
				case "stop": stop(); break;
				case "switchMode":
					log(`dw_chaos_restart`, "server");
					beginMatch(m.mode.id, true);
					emit({ type: "status", text: tx`已切换到「${m.mode.title}」，返回等待阶段` });
					break;
				case "network": {
					let data;
					if (m.action === "region") data = settings.relay = m.region;
					if (m.action === "probe") data = {
						hkg: { direct: 37, best: 37 }, sgp: { direct: 153, best: 70, via: "hkg" },
						tyo: { direct: 90, best: 86, via: "hkg" }, seo: { direct: 120, best: 74, via: "hkg" },
					};
					if (m.action === "stats") data = {
						cpu: 12.4, upload: 320, download: 86,
						rows: (liveState?.players || []).filter(p => !p.bot).map((p, i) => ({
							slot: p.slot, name: p.name, kind: i ? "relay" : "direct", pop: i === 2 ? "tyo" : "hkg",
							ping: i ? 38 + i * 4 : 0, jitter: i === 2 ? 13 : 2, toPlayer: i === 2 ? 6.4 : 0, toServer: 0,
						})),
					};
					emit({ type: "network", action: m.action, request: m.request, data });
					break;
				}
				case "watchMap":
					watching = m.enabled;
					if (watching && liveState) { if (liveState.map !== "dl_hideout") WORLD.apply(liveState); pushLive(); }
					break;
				case "command":
					log(m.text.startsWith("chaos_") ? "dw_" + m.text : m.text, "server");
					if (liveState && ["chaos_pause", "chaos_unpause"].includes(m.text)) liveState.paused = m.text === "chaos_pause";
					if (liveState && m.text === "chaos_restart") beginMatch(current, true);
					if (m.text.startsWith("chaos_next")) {
						const id = m.text.split(" ")[1] || "shrink";
						if (liveState) {
							const total = modes.find(x => x.id === current).random.interval;
							liveState.event = { id, left: total, total };
							liveState.next = null;
							pushLive();
						}
						log(`[deadworks] [INF] [managed] [Chaos] Started ${id} (main) for 3 players`, "server");
					}
					break;
				case "player":
					if (!liveState) break;
					if (m.act === "kick") liveState.players = liveState.players.filter(p => p.slot !== m.slot);
					else { const p = liveState.players.find(x => x.slot === m.slot); p.team = p.team === "amber" ? "sapphire" : "amber"; }
					pushLive();
					break;
				case "saveMode": {
					const i = modes.findIndex(x => x.id === m.mode.id);
					if (i >= 0) modes[i] = structuredClone(m.mode); else modes.push(structuredClone(m.mode));
					sendModes(m.quiet ? { request: m.request } : { request: m.request, edit: m.mode.id, status: tx("已保存") });
					break;
				}
				case "deleteMode": {
					if (m.id === current) {
						emit({ type: "modeError", request: m.request, text: tx("玩法正在对局中使用，结束对局后才能删除。") });
						break;
					}
					const i = modes.findIndex(x => x.id === m.id);
					if (i >= 0) modes.splice(i, 1);
					if (selected === m.id) selected = null;
					sendModes({ request: m.request });
					break;
				}
				case "saveRoom": Object.assign(settings, m.room); break;
				case "setDevMode": settings.devMode = m.on; break;
				case "setRecord": replays.record = m.on; sendReplays(); break;
				case "setReplayDays": replays.keepDays = m.days; sendReplays(); break;
				case "deleteReplay": replays.list = replays.list.filter(r => r.name !== m.name); sendReplays(); break;
				case "saveSettings":
					Object.assign(settings, m.data);
					emit({ type: "serverStatus", text: up ? tx("设置已保存，重启服务器后生效") : tx("设置已保存") });
					break;
				case "open": emit({ type: "status", text: tx`（预览）这里会打开：${m.what}` }); break;
			}
		},
	};
})();
