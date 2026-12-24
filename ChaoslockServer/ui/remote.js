"use strict";
// The page's link to the Rust program (core/): the same messages as with the C# app's WebView2
// window, over a WebSocket. Only loaded there (the program puts it into index.html). Copying
// happens here; in a browser, so do saving the log and links (in the Windows app's own window,
// window.ChaosDesktop, the program does those).
window.RemoteHost = (() => {
	const tx = globalThis.window?.ChaosLang?.text ?? ((s, ...args) => typeof s === "string" ? s : String.raw({ raw: s }, ...args));
	const listeners = [];
	let socket = null, ready = false, watchReplays = false, dirty = false, opened = false, retry = 0, everConnected = false, watchMap = false;
	const deliver = m => listeners.forEach(fn => fn(m));
	const banner = (text, tone, seconds = 0) => deliver({ type: "banner", text, tone, seconds });

	function connect() {
		socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}${location.pathname.replace(/[^/]*$/, "")}ws`);
		socket.onopen = () => {
			opened = true;
			retry = 0;
			if (ready || everConnected) socket.send(JSON.stringify({ type: "ready" }));
			if (everConnected) banner(tx("已重新连接到服务器"), "", 4);
			everConnected = true;
			if (dirty) socket.send(JSON.stringify({ type: "draftChanged", dirty }));
			if (watchReplays) socket.send(JSON.stringify({ type: "watchReplays", enabled: true }));
			if (watchMap) socket.send(JSON.stringify({ type: "watchMap", enabled: true }));
		};
		socket.onmessage = e => {
			let message;
			try { message = JSON.parse(e.data); } catch { return; }
			deliver(message);
		};
		socket.onclose = async () => {
			opened = false;
			deliver({ type: "disconnected" });
			if (everConnected && retry === 0) banner(tx("与服务器的连接断开了，正在重新连接…"), "danger");
			// Signed out, or the server restarted (sessions don't survive that): back to the sign-in page.
			try {
				if ((await fetch("api/session", { cache: "no-store" })).status === 401) { location.href = "login"; return; }
			} catch { /* server still down */ }
			setTimeout(connect, Math.min(1000 * 2 ** retry++, 10000));
		};
	}

	async function copy(text) {
		if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(text);
		// Plain HTTP has no clipboard API: the old way.
		const t = document.createElement("textarea");
		t.value = text;
		t.style.position = "fixed";
		t.style.opacity = "0";
		document.body.appendChild(t);
		t.select();
		try {
			if (!document.execCommand("copy")) throw new Error("Copy unavailable");
		} finally {
			t.remove();
		}
	}

	function send(m) {
		if (m.type === "ready") ready = true;
		if (m.type === "watchMap") watchMap = m.enabled;
		if (m.type === "watchReplays") watchReplays = m.enabled;
		if (m.type === "draftChanged") dirty = m.dirty;
		if (m.type === "copy") return copy(m.text || "");
		if (!window.ChaosDesktop && m.type === "open" && m.what === "saveLog") { location.href = "api/log"; return; }
		if (opened && (socket.readyState == null || socket.readyState === 1)) {
			socket.send(JSON.stringify(m));
			return;
		}
		// Never replay writes against a different match or a reused player slot.
		if (["ready", "watchMap", "watchReplays", "draftChanged"].includes(m.type)) return;
		const error = tx("面板已断开，操作未发送，请重连后重试。");
		if (m.type === "network") deliver({ type: "network", action: m.action, request: m.request, error });
		else if (m.type === "saveMode" || m.type === "deleteMode") deliver({ type: "modeError", request: m.request, text: error });
		else banner(error, "danger", 6);
	}

	connect();
	return { send, on: fn => listeners.push(fn) };
})();
