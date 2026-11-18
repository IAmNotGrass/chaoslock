"use strict";
// Stands in for the app when the page is opened in a plain browser (design preview): answers the
// page's messages with made-up data and plays a server start. Not loaded inside the app.
window.MockHost = (() => {
	let listener = () => {};
	const emit = m => setTimeout(() => listener(structuredClone(m)), 0);
	const log = (t, k = "info", key = true) => emit({ type: "log", entries: [{ t, k, key }] });
	const later = (ms, fn) => setTimeout(fn, ms);
	let up = false, chatter, current = null;

	const settings = { name: "Chaoslock", password: "", map: "dl_midtown", maxPlayers: 12, sdr: true, port: 27015, deadlockDir: "", updateUrl: "http://74.82.198.36/chaos/", devMode: true };
	const modes = structuredClone(window.ChaosBuiltinModes);
	const custom = structuredClone(modes[0]);
	Object.assign(custom, { id: "custom-demo", title: "混沌 + 加强商店", desc: "随机事件照常，整局加强商店。", builtIn: false, rules: ["enhanced_shop"] });
	modes.push(custom);
	const adjusted = {};
	const sendModes = extra => emit({ type: "modes", custom: modes.filter(m => !m.builtIn), adjusted, ...extra });
	// Like the app: getting ready starts when the window opens, stage by stage.
	const readiness = stage => {
		const order = ["components", "sync", "done"], at = order.indexOf(stage);
		const st = step => at > order.indexOf(step) ? "ok" : stage === step ? "busy" : "todo";
		emit({ type: "readiness", items: [
			{ label: "找到 Deadlock", state: "ok", detail: "d:\\steam\\steamapps\\common\\Deadlock" },
			{ label: "服务器组件", state: st("components"), detail: st("components") === "ok" ? "Deadworks 和 .NET 运行时已就绪" : st("components") === "busy" ? "下载和检查 Deadworks、.NET 运行时（第一次约 40 MB）" : "等待中" },
			{ label: "同步游戏文件", state: st("sync"), detail: st("sync") === "ok" ? "完成" : st("sync") === "busy" ? "从你的 Deadlock 链接游戏文件，不下载也不占额外空间" : "等待中" },
		] });
	};

	const players = [
		{ slot: 0, name: "原神低手", team: "amber", hero: "Lash", heroId: "hero_lash" },
		{ slot: 1, name: "LoGaz", team: "amber", hero: "Haze", heroId: "hero_haze" },
		{ slot: 2, name: "小明", team: "sapphire", hero: "Seven", heroId: "hero_gigawatt" },
		{ slot: 3, name: "Bot Viscous", team: "sapphire", hero: "Viscous", heroId: "hero_viscous", bot: true },
	];
	let liveState = null;
	function pushLive() { emit({ type: "live", live: liveState }); }
	function beginMatch(modeId) {
		const m = modes.find(x => x.id === modeId);
		current = modeId;
		emit({ type: "current", mode: modeId });
		liveState = { mode: modeId, map: settings.map, uptime: 0, players: structuredClone(players), event: null, next: m.random.on ? 12 : null, bonus: [] };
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
		emit({ type: "state", state: "preparing" });
		const steps = [["查找 Deadlock", "step"], ["d:\\steam\\steamapps\\common\\Deadlock", "ok"], ["准备 Deadworks", "step"], ["v0.6.4", "ok"], ["同步游戏文件到服务器目录", "step"], ["完成", "ok"], ["安装 Chaoslock 插件", "step"], ["插件已安装", "ok"]];
		steps.forEach(([t, k], i) => later(180 * i, () => { log(t, k); emit({ type: "progress", text: t }); }));
		later(1600, () => {
			emit({ type: "state", state: "loading" });
			log("服务器已启动，正在加载地图…", "ok");
			log("[deadworks] [INF] [managed] [PluginLoader] Loaded plugin: Chaoslock", "server");
		});
		later(3400, () => {
			up = true;
			emit({ type: "state", state: "running", detail: settings.map });
			emit({ type: "connect", command: "connect [A:1:3913402375:45624]" });
			log("服务器已就绪！朋友加入命令：connect [A:1:3913402375:45624]", "ok");
			emit({ type: "progress", text: "" });
			beginMatch(modeId);
			chatter = setInterval(() => log(`Total troopers last minute: avg:61 peak:84`, "server", false), 5000);
		});
	}
	function stop() {
		emit({ type: "state", state: "stopping" });
		clearInterval(chatter);
		later(900, () => { up = false; current = null; liveState = null; emit({ type: "current", mode: null }); emit({ type: "state", state: "stopped" }); log("服务器已退出（退出码 0）。", "warn"); });
	}

	return {
		on: fn => { listener = fn; },
		send: m => {
			switch (m.type) {
				case "ready": {
					// ?demo=home | live | modes:<mode id> opens the page in that state (README screenshots, tools/screenshots.sh).
					const demo = new URLSearchParams(location.search).get("demo");
					emit({ type: "versions", app: "0.9.41", plugin: "0.9.41" });
					emit({ type: "settings", data: settings });
					sendModes({ selected: "chaos" });
					if (demo) readiness("done");
					else { readiness("components"); later(1800, () => readiness("sync")); later(3600, () => readiness("done")); }
					log("服务器文件放在独立目录（C:\\Users\\LoGaz\\AppData\\Local\\Chaoslock），不会修改 Deadlock 游戏目录。");
					if (!demo) later(9000, () => emit({ type: "appUpdate", version: "0.9.42" }));
					const go = (page, then) => later(50, () => { document.querySelector(`[data-page=${page}]`).click(); then && then(); });
					if (demo === "live") { start("chaos"); later(3600, () => go("live")); }
					else if (demo?.startsWith("modes:")) go("modes", () => document.querySelector(`.mitem[data-id="${demo.slice(6)}"]`)?.click());
					break;
				}
				case "start": start(m.mode.id); break;
				case "stop": stop(); break;
				case "switchMode":
					log(`dw_chaos_restart`, "server");
					beginMatch(m.mode.id);
					emit({ type: "status", text: `已切换到「${m.mode.title}」，比赛重新开始` });
					break;
				case "command":
					log("dw_" + m.text.replace(/^dw_/, ""), "server");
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
					if (i >= 0) modes[i] = m.mode; else modes.push(m.mode);
					sendModes(m.quiet ? {} : { edit: m.mode.id, status: m.edit ? "已复制，可以开始修改" : "已保存" });
					break;
				}
				case "resetMode":
					delete adjusted[m.id];
					sendModes({ edit: m.id, status: "已恢复默认" });
					break;
				case "deleteMode": {
					modes.splice(modes.findIndex(x => x.id === m.id), 1);
					sendModes({ edit: "chaos" });
					break;
				}
				case "saveRoom": Object.assign(settings, m.room); break;
				case "setDevMode": settings.devMode = m.on; break;
				case "saveSettings":
					Object.assign(settings, m.data);
					emit({ type: "serverStatus", text: up ? "设置已保存，重启服务器后生效" : "设置已保存" });
					break;
				case "checkUpdates": emit({ type: "serverStatus", text: "已检查更新：服务器上是 v0.9.37，本程序 v0.9.37" }); break;
				case "open": emit({ type: "status", text: `（预览）这里会打开：${m.what}` }); break;
				case "restartApp": emit({ type: "status", text: "（预览）这里会重启程序" }); break;
			}
		},
	};
})();
