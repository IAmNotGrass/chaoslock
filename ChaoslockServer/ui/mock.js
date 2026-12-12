"use strict";
// Stands in for the app when the page is opened in a plain browser (design preview): answers the
// page's messages with made-up data and plays a server start. Not loaded inside the app.
window.MockHost = (() => {
	let listener = () => {};
	const emit = m => setTimeout(() => listener(structuredClone(m)), 0);
	const log = (t, k = "info", key = true) => emit({ type: "log", entries: [{ t, k, key }] });
	const later = (ms, fn) => setTimeout(fn, ms);
	let up = false, chatter, current = null, selected = "chaos";

	const settings = { name: "Chaoslock", password: "", map: "dl_midtown", maxPlayers: 12, sdr: true, port: 27015, deadlockDir: "", updateUrl: "http://74.82.198.36/chaos/", devMode: true };
	const modes = structuredClone(window.ChaosBuiltinModes);
	const custom = structuredClone(modes[0]);
	Object.assign(custom, { id: "custom-demo", title: "混沌 + 加强商店", desc: "随机事件照常，整局加强商店。", builtIn: false, rules: ["enhanced_shop"] });
	modes.push(custom);
	const adjusted = {};
	let deleted = [];
	const sendModes = extra => emit({ type: "modes", selected, custom: modes.filter(m => !m.builtIn), adjusted, deleted, ...extra });
	// Like the app: getting ready starts when the window opens, stage by stage.
	const readiness = stage => {
		const order = ["components", "sync", "done"], at = order.indexOf(stage);
		const st = step => at > order.indexOf(step) ? "ok" : stage === step ? "busy" : "todo";
		emit({ type: "readiness", items: [
			{ label: "游戏目录", state: "ok", detail: "d:\\steam\\steamapps\\common\\Deadlock" },
			{ label: "服务器组件", state: st("components"), detail: st("components") === "ok" ? "Deadworks 和 .NET 运行时已就绪" : st("components") === "busy" ? "下载和检查 Deadworks、.NET 运行时（第一次约 40 MB）" : "等待中" },
			{ label: "同步游戏文件", state: st("sync"), detail: st("sync") === "ok" ? "完成" : st("sync") === "busy" ? "从你的 Deadlock 链接游戏文件，不下载也不占额外空间" : "等待中" },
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
		{ slot: 10, name: "路人甲", team: "none" },
	];
	// A match on dl_midtown in world units, for the 对局 page's map. Buildings and camps are where
	// the map has them; guardians, heroes and troopers are made up.
	const WORLD = (() => {
		const r = (a, b) => a + Math.random() * (b - a);
		const lanes = [-5900, 0, 6000];
		const objectives = [["patron","sapphire",1280,8048],["patron","amber",-1280,-8034],["walker","sapphire",-5416,5024],["walker","sapphire",6444,4776],["walker","amber",5628,-5060],["walker","amber",-6272,-4736],["walker","amber",-1288,-3472],["walker","sapphire",1288,3472],["base","amber",-1072,-5454],["base","amber",-1488,-5459],["base","amber",480,-6756],["base","amber",480,-6396],["base","amber",-3040,-6396],["base","amber",-3040,-6756],["base","sapphire",1496,5454],["base","sapphire",1064,5454],["base","sapphire",-480,6396],["base","sapphire",-480,6788],["base","sapphire",3040,6396],["base","sapphire",3040,6788]]
			.map(([kind, team, x, y]) => ({ kind, team, x, y, hp: kind === "patron" ? 1 : +r(0.55, 1).toFixed(2) }));
		// One Patron is in its second phase, the other has lost part of its first.
		Object.assign(objectives[0], { phase: 1, hp: 0.62 });
		Object.assign(objectives[1], { phase: 2, hp: 0.45 });
		for (const x of lanes) for (const [team, y] of [["amber", -2300], ["sapphire", 2300]]) objectives.push({ kind: "guardian", team, x: x + (x ? Math.sign(x) * -300 : 0), y, hp: +r(0.3, 1).toFixed(2) });
		objectives.push({ kind: "midboss", team: "none", x: 0, y: 0, hp: 0.86 });
		const camps = [[3248,-1888],[-3264,-1600],[-4916,-1792],[4544,1856],[4160,2784],[-4480,2560],[2208,-960],[4480,-1920],[3872,-4000],[-3520,-4384],[-2220,1024],[1920,-3488],[-5696,1664],[3136,-3888],[5824,3984],[6304,2208],[-5824,-2400],[3776,1856],[2392,-2792],[-2432,2560],[-3808,4024],[3328,3712],[-2176,3040],[4736,3728],[-7168,-1280],[9184,0],[-9248,0]];
		const troopers = [];
		let entity = 300;
		for (const x of lanes) for (const [team, dir] of [[2, 1], [3, -1]]) for (let i = 0; i < 4; i++) troopers.push({ id: entity++, team, dir, x: x + r(-150, 150), y: -dir * (1800 + i * 160) });
		const pos = {};
		for (const p of players) if (p.team !== "none") pos[p.slot] = { x: lanes[p.slot % 3] + r(-700, 700), y: (p.team === "amber" ? -1 : 1) * r(600, 2600), hp: r(0.4, 1), dead: p.slot === 3 ? 12 : 0, level: Math.floor(r(8, 19)), souls: Math.floor(r(9000, 24000)), k: Math.floor(r(0, 8)), d: Math.floor(r(0, 6)), a: Math.floor(r(1, 10)) };
		for (const s of Object.values(pos)) { s.vx = 0; s.vy = 0; }
		return {
			// dt seconds of play. Heroes walk with a velocity that turns slowly, like players do.
			step(dt) {
				for (const t of troopers) {
					t.y += t.dir * 170 * dt;
					// A wave reached the end: new troopers (new entities) at the start of the lane.
					if (Math.abs(t.y) < 150 || Math.abs(t.y) > 4600) { t.y = -t.dir * 4400; t.id = entity++; }
				}
				for (const p of players) {
					const s = pos[p.slot];
					if (!s) continue;
					if (s.dead) { if ((s.dead -= dt) <= 0) { s.dead = 0; s.hp = 1; s.y = p.team === "amber" ? -7000 : 7000; } continue; }
					s.vx = Math.max(-420, Math.min(420, s.vx + r(-160, 160)));
					s.vy = Math.max(-420, Math.min(420, s.vy + r(-160, 160) + (p.team === "amber" ? 20 : -20)));
					s.x = Math.max(-9000, Math.min(9000, s.x + s.vx * dt));
					s.y = Math.max(-8000, Math.min(8000, s.y + s.vy * dt));
					s.hp = Math.max(0.05, Math.min(1, s.hp + r(-0.08, 0.06) * dt));
					if (Math.random() < 0.2 * dt) s.souls += Math.floor(r(40, 260));
				}
				const boss = objectives.find(o => o.kind === "midboss");
				boss.hp = +Math.max(0.1, boss.hp - r(0, 0.01) * dt).toFixed(2);
			},
			apply(state) {
				state.bounds = [-10752, -10752, 10752, 10752];
				state.objectives = objectives.map(o => ({ ...o }));
				state.camps = camps;
				state.troopers = troopers.map(t => [t.team, Math.round(t.x), Math.round(t.y), t.id]);
				for (const p of state.players) {
					const s = pos[p.slot];
					if (!s) continue;
					Object.assign(p, { alive: !s.dead, respawn: s.dead ? Math.ceil(s.dead) : null, hp: s.dead ? 0 : +s.hp.toFixed(2), x: s.dead ? null : Math.round(s.x), y: s.dead ? null : Math.round(s.y), yaw: s.dead ? null : Math.round(Math.atan2(s.vy, s.vx) * 180 / Math.PI), level: s.level, souls: s.souls, kills: s.k, deaths: s.d, assists: s.a });
				}
			},
		};
	})();
	let liveState = null;
	function pushLive() { emit({ type: "live", live: liveState }); }
	// Like the plugin's state lines: a fresh picture of the match four times a second.
	setInterval(() => {
		if (!liveState) return;
		WORLD.step(0.25);
		WORLD.apply(liveState);
		pushLive();
	}, 250);
	setInterval(() => {
		if (!liveState) return;
		liveState.uptime++;
		if (liveState.event) liveState.event.left = Math.max(0, liveState.event.left - 1);
		if (liveState.next) liveState.next--;
		liveState.bonus = liveState.bonus.filter(b => --b.left > 0);
	}, 1000);
	function beginMatch(modeId) {
		const m = modes.find(x => x.id === modeId);
		current = selected = modeId;
		emit({ type: "current", mode: modeId });
		liveState = { mode: modeId, map: settings.map, uptime: 0, players: structuredClone(players), event: null, next: m.random.on ? 12 : null, bonus: [] };
		WORLD.apply(liveState);
		pushLive();
		if (m.random.on) later(12000, () => {
			if (!liveState || current !== modeId) return;
			liveState.event = { id: "lash_kit", left: m.random.interval, total: m.random.interval };
			liveState.next = null;
			liveState.bonus = [{ id: "giants_tiny", left: 130, total: 180 }];
			pushLive();
			log(`[deadworks] [INF] [managed] [Chaos] Started lash_kit (main) for 3 players`, "server");
		});
	}

	function start(modeId) {
		const room = structuredClone(settings);
		emit({ type: "state", state: "preparing" });
		const steps = [["查找 Deadlock", "step"], ["d:\\steam\\steamapps\\common\\Deadlock", "ok"], ["准备 Deadworks", "step"], ["v0.6.8", "ok"], ["同步游戏文件到服务器目录", "step"], ["完成", "ok"], ["安装 Chaoslock 插件", "step"], ["插件已安装", "ok"]];
		steps.forEach(([t, k], i) => later(180 * i, () => { log(t, k); emit({ type: "progress", text: t }); }));
		later(1600, () => {
			emit({ type: "state", state: "loading" });
			log("服务器已启动，正在加载地图…", "ok");
			log("[deadworks] [INF] [managed] [PluginLoader] Loaded plugin: Chaoslock", "server");
		});
		later(3400, () => {
			up = true;
			emit({ type: "state", state: "running", detail: room.map });
			const address = room.sdr ? "connect [A:1:3913402375:45624]" : `connect 192.168.1.2:${room.port}`;
			emit({ type: "connect", command: room.password ? `password ${room.password}; ${address}` : address });
			log(`服务器已就绪！朋友加入命令：${address}`, "ok");
			emit({ type: "progress", text: "" });
			beginMatch(modeId);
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
			up = false; current = null; liveState = null; emit({ type: "current", mode: null }); emit({ type: "state", state: "stopped" }); log("服务器已退出（退出码 0）。", "warn"); });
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
					// ?demo=home | live | replays | modes:<mode id> opens the page in that state (README screenshots, tools/screenshots.sh).
					const demo = new URLSearchParams(location.search).get("demo");
					emit({ type: "versions", app: "1.0.6", plugin: "1.0.6" });
					emit({ type: "settings", data: settings });
					sendModes({});
					sendReplays();
					if (demo) readiness("done");
					else { readiness("components"); later(1800, () => readiness("sync")); later(3600, () => readiness("done")); }
					log("服务器文件放在独立目录（C:\\Users\\LoGaz\\AppData\\Local\\Chaoslock），不会修改 Deadlock 游戏目录。");
					const go = (page, then) => later(50, () => { document.querySelector(`[data-page=${page}]`).click(); then && then(); });
					if (demo === "live") { start("chaos"); later(3600, () => go("live")); }
					else if (demo === "replays") { start("chaos"); later(3600, () => go("replays")); }
					else if (demo?.startsWith("modes:")) go("modes", () => document.querySelector(`.mitem[data-id="${demo.slice(6)}"]`)?.click());
					break;
				}
				case "copy": return navigator.clipboard.writeText(m.text);
				case "start": Object.assign(settings, m.room); start(m.mode.id); break;
				case "stop": stop(); break;
				case "switchMode":
					log(`dw_chaos_restart`, "server");
					beginMatch(m.mode.id);
					emit({ type: "status", text: `已切换到「${m.mode.title}」，比赛重新开始` });
					break;
				case "command":
					log(m.text.startsWith("chaos_") ? "dw_" + m.text : m.text, "server");
					if (m.text.startsWith("chaos_next")) {
						const id = m.text.split(" ")[1] || "shrink";
						if (liveState) { liveState.event = { id, left: 90, total: 90 }; pushLive(); }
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
					if (m.mode.builtIn) {
						adjusted[m.mode.id] = { random: m.mode.random, bonus: m.mode.bonus, match: m.mode.match, params: m.mode.params };
						sendModes(m.quiet ? {} : { edit: m.mode.id, status: "已保存" });
						break;
					}
					const i = modes.findIndex(x => x.id === m.mode.id);
					if (i >= 0) modes[i] = structuredClone(m.mode); else modes.push(structuredClone(m.mode));
					sendModes(m.quiet ? {} : { edit: m.mode.id, status: m.status || (m.edit ? "已复制，可以开始修改" : "已保存") });
					break;
				}
				case "resetMode":
					delete adjusted[m.id];
					sendModes({ edit: m.id, status: "已恢复默认" });
					break;
				case "deleteMode": {
					const i = modes.findIndex(x => x.id === m.id && !x.builtIn);
					if (i >= 0) modes.splice(i, 1); else { deleted.push(m.id); delete adjusted[m.id]; }
					sendModes({});
					break;
				}
				case "restoreModes": deleted = []; sendModes({ status: "已恢复内置玩法" }); break;
				case "saveRoom": Object.assign(settings, m.room); break;
				case "setDevMode": settings.devMode = m.on; break;
				case "setRecord": replays.record = m.on; sendReplays(); break;
				case "setReplayDays": replays.keepDays = m.days; sendReplays(); break;
				case "deleteReplay": replays.list = replays.list.filter(r => r.name !== m.name); sendReplays(); break;
				case "saveSettings":
					Object.assign(settings, m.data);
					emit({ type: "serverStatus", text: up ? "设置已保存，重启服务器后生效" : "设置已保存" });
					break;
				case "checkUpdates": emit({ type: "serverStatus", text: "已检查更新：服务器上是 v0.9.37，本程序 v0.9.37" }); break;
				case "open": emit({ type: "status", text: `（预览）这里会打开：${m.what}` }); break;
			}
		},
	};
})();
