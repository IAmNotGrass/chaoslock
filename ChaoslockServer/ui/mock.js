"use strict";
// Stands in for the app when the page is opened in a plain browser (design preview): answers the
// page's messages with made-up data and plays a server start. Not loaded inside the app.
window.MockHost = (() => {
	let listener = () => {};
	const emit = m => setTimeout(() => listener(structuredClone(m)), 0);
	const log = (t, k = "info", key = true) => emit({ type: "log", entries: [{ t, k, key }] });
	const later = (ms, fn) => setTimeout(fn, ms);
	let up = false, chatter;

	const settings = { name: "Chaoslock", password: "", map: "dl_midtown", maxPlayers: 12, sdr: true, port: 27015, deadlockDir: "", updateUrl: "http://74.82.198.36/chaos/" };
	const config = { timing: { IntervalSeconds: 90, FirstEventDelaySeconds: 120, BonusDurationSeconds: 180, WarmupSeconds: 45, UnseenEventBoost: 3 }, events: {} };
	for (const e of window.ChaosEvents) config.events[e.id] = { enabled: true, weight: 10 };
	config.events.duplicate_items.weight = 5;
	config.events.stealth.enabled = false;

	function start() {
		emit({ type: "state", state: "preparing" });
		const steps = [["▶", "查找 Deadlock", "step"], ["", "d:\\steam\\steamapps\\common\\Deadlock", "ok"], ["", "准备 .NET 运行时", "step"], ["", "10.0.15", "ok"],
			["", "准备 Deadworks", "step"], ["", "v0.6.4", "ok"], ["", "同步游戏文件到服务器目录", "step"], ["", "完成", "ok"], ["", "安装 Chaoslock 插件", "step"], ["", "插件已安装", "ok"]];
		steps.forEach(([, t, k], i) => later(150 * i, () => { log(t, k); emit({ type: "progress", text: t }); }));
		later(1700, () => {
			emit({ type: "state", state: "loading" });
			log("服务器已启动，正在加载地图…", "ok");
			for (const t of ["Steam AppId(1422450)", "Using breakpad crash handler", "CNavMesh::Load: 12 areas"]) log(t, "server", false);
			log("[2026-11-17 16:01:19] [deadworks] [INF] [managed] [PluginLoader] Loaded plugin: Chaoslock", "server");
			log("[2026-11-17 16:01:19] [deadworks] [INF] [managed] [Chaos] Loaded with 22 events", "server");
		});
		later(3600, () => {
			up = true;
			emit({ type: "state", state: "running", detail: "dl_midtown" });
			emit({ type: "connect", command: "connect [A:1:3913402375:45624]", hints: ["你自己在这台电脑上玩：connect 127.0.0.1:27015", "Steam 中继地址每次开服都会变，重启后要把新命令发给朋友"] });
			log("服务器已就绪！朋友加入命令：connect [A:1:3913402375:45624]", "ok");
			emit({ type: "progress", text: "" });
			let n = 0;
			chatter = setInterval(() => {
				const ev = window.ChaosEvents[n++ % window.ChaosEvents.length];
				log(`Total troopers last minute: avg:${50 + n} peak:84`, "server", false);
				log(`[deadworks] [INF] [managed] [Chaos] Started ${ev.id} (main) for 3 players`, "server");
			}, 4000);
		});
	}
	function stop() {
		emit({ type: "state", state: "stopping" });
		clearInterval(chatter);
		later(900, () => { up = false; emit({ type: "state", state: "stopped" }); log("服务器已退出（退出码 0）。", "warn"); });
	}

	return {
		on: fn => { listener = fn; },
		send: m => {
			switch (m.type) {
				case "ready":
					emit({ type: "versions", app: "0.9.37", plugin: "0.9.37" });
					emit({ type: "settings", data: settings });
					log("服务器文件放在独立目录（C:\\Users\\LoGaz\\AppData\\Local\\Chaoslock），不会修改 Deadlock 游戏目录。点击「启动服务器」开始。");
					emit({ type: "banner", text: "插件已更新到 v0.9.37，服务器已自动热加载", tone: "success", seconds: 8 });
					later(9000, () => emit({ type: "appUpdate", version: "0.9.38" }));
					break;
				case "start": start(); break;
				case "stop": stop(); break;
				case "command":
					log("dw_" + m.text.replace(/^dw_/, ""), "server");
					if (m.text.startsWith("chaos_next ")) log(`[deadworks] [INF] [managed] [Chaos] Started ${m.text.slice(11)} (main) for 3 players`, "server");
					break;
				case "loadEventConfig": emit({ type: "eventConfig", file: "d:\\Chaoslock\\server\\game\\bin\\win64\\configs\\Chaoslock\\Chaoslock.jsonc", ...config }); break;
				case "saveEventConfig":
					Object.assign(config, { timing: m.timing, events: m.events });
					emit({ type: "poolStatus", text: up ? "已保存，插件已重新加载（正在进行的事件不受影响）" : "已保存，下次启动服务器生效" });
					break;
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
