const test = require("node:test");
const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const vm = require("node:vm");

test("map subscription follows the visible page through reconnects", async () => {
	const sockets = [], sent = [], timers = [];
	const context = {
		window: {}, location: { protocol: "http:", host: "localhost", pathname: "/" },
		fetch: async () => ({ status: 200 }),
		setTimeout: fn => timers.push(fn),
		WebSocket: class {
			constructor() { sockets.push(this); }
			send(text) { sent.push(JSON.parse(text)); }
		},
	};
	vm.runInNewContext(readFileSync(require.resolve("../ChaoslockServer/ui/remote.js"), "utf8"), context);
	const watch = enabled => context.window.RemoteHost.send({ type: "watchMap", enabled });
	watch(true);
	watch(false);
	sockets[0].onopen();
	assert.deepEqual(sent, []);
	watch(true);
	await sockets[0].onclose();
	timers.shift()();
	sockets[1].onopen();
	assert.deepEqual(sent, [{ type: "watchMap", enabled: true }, { type: "ready" }, { type: "watchMap", enabled: true }]);
	await sockets[1].onclose();
	watch(false);
	timers.shift()();
	sockets[2].onopen();
	assert.deepEqual(sent.slice(3), [{ type: "ready" }]);
});

test("no map samples before subscription or after leaving the overview", () => {
	const ticks = new Map(), messages = [];
	const context = {
		window: { ChaosNewMode: id => ({ id, random: { first: 30 }, bonus: {} }) },
		structuredClone, URLSearchParams, location: { search: "?demo=live" },
		setTimeout(fn, delay) { if (!delay || delay === 3400) fn(); },
		setInterval(fn, delay) { ticks.set(delay, fn); },
	};
	vm.runInNewContext(readFileSync(require.resolve("../ChaoslockServer/ui/mock.js"), "utf8"), context);
	const host = context.window.MockHost;
	host.on(m => { if (m.type === "live") messages.push(m.live); });
	host.send({ type: "ready" });
	ticks.get(250)();
	assert.equal(messages.length, 0);
	host.send({ type: "watchMap", enabled: true });
	const markers = messages[0].mapMarkers;
	for (const team of [2, 3]) {
		const counts = {};
		for (const m of markers.filter(m => m.team === team)) counts[m.kind] = (counts[m.kind] || 0) + 1;
		assert.deepEqual(counts, { small: 4, medium: 24, large: 12, vault: 11 });
	}
	ticks.get(250)();
	host.send({ type: "watchMap", enabled: false });
	ticks.get(250)();
	assert.equal(messages.length, 2);
});

test("reconnect restores subscriptions but never delayed match or disk actions", async () => {
	const sockets = [], sent = [], timers = [], received = [];
	const context = {
		window: {}, location: { protocol: "http:", host: "localhost", pathname: "/" },
		fetch: async () => ({ status: 200 }), setTimeout: fn => timers.push(fn),
		WebSocket: class {
			constructor() { sockets.push(this); }
			send(text) { sent.push(JSON.parse(text)); }
		},
	};
	vm.runInNewContext(readFileSync(require.resolve("../ChaoslockServer/ui/remote.js"), "utf8"), context);
	const host = context.window.RemoteHost;
	host.on(m => received.push(m));
	host.send({ type: "ready" });
	sockets[0].onopen();
	await sockets[0].onclose();
	for (const type of ["player", "command", "start", "stop", "deleteMode", "saveMode"])
		host.send({ type, slot: 2, request: type });
	host.send({ type: "watchReplays", enabled: true });
	timers.shift()();
	sockets[1].onopen();
	assert.deepEqual(sent.map(m => m.type), ["ready", "ready", "watchReplays"]);
	assert.deepEqual(received.filter(m => m.type === "modeError").map(m => m.request), ["deleteMode", "saveMode"]);
});

test("network lists people without a map, including unmeasured slots", () => {
	const node = () => ({
		dataset: {}, children: [], classList: { contains: () => true, toggle() {} },
		appendChild(child) { this.children.push(child); }, setAttribute() {},
	});
	const elements = {}, sent = [];
	const $ = id => elements[id] ??= node();
	const context = {
		$, $$: () => [], serverUp: true, live: null, room: { sdr: false }, serverState: "running", invitation: "",
		icon: String, esc: String, host: { send: m => sent.push(m) },
		document: { createElement: node, addEventListener() {} },
		clearTimeout() {}, setTimeout() {}, clearInterval() {}, setInterval() {},
	};
	vm.runInNewContext(readFileSync(require.resolve("../ChaoslockServer/ui/network.js"), "utf8"), context);
	const net = context.setupNetwork();
	net.sync();
	const players = [{ name: "same", slot: 1 }, { name: "same", slot: 2 }];
	net.receive({ ...sent[0], data: { players, rows: [{ ...players[1], ping: 37 }] } });
	const html = $("#netPlayers").innerHTML;
	assert.equal(html.match(/<tr>/g).length, 2);
	assert.equal(html.match(/37 ms/g).length, 1);
	assert.equal($("#netState").textContent, "");
	net.sync();
	net.receive({ ...sent[1], data: { players: [], rows: [] } });
	assert.equal($("#netPlayers").innerHTML, "");
});
