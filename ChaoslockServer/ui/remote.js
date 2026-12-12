"use strict";
// The page's link to the Rust program (core/): the same messages as with the C# app's WebView2
// window, over a WebSocket. Only loaded there (the program puts it into index.html). Copying
// happens here; in a browser, so do saving the log and links (in the Windows app's own window,
// window.ChaosDesktop, the program does those).
window.RemoteHost = (() => {
	const listeners = [];
	let socket = null, queue = [], opened = false, retry = 0, everConnected = false;
	const deliver = m => listeners.forEach(fn => fn(m));
	const banner = (text, tone) => deliver({ type: "banner", text, tone, seconds: tone === "success" ? 4 : 0 });

	function connect() {
		socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}${location.pathname.replace(/[^/]*$/, "")}ws`);
		socket.onopen = () => {
			opened = true;
			retry = 0;
			// After a dropped connection the server sends everything again.
			if (everConnected) { socket.send(JSON.stringify({ type: "ready" })); banner("已重新连接到服务器", "success"); }
			everConnected = true;
			queue.forEach(m => socket.send(m));
			queue = [];
		};
		socket.onmessage = e => { try { deliver(JSON.parse(e.data)); } catch { /* not ours */ } };
		socket.onclose = async () => {
			opened = false;
			if (everConnected && retry === 0) banner("与服务器的连接断开了，正在重新连接…", "warn");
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
		if (m.type === "copy") return copy(m.text || "");
		if (!window.ChaosDesktop && m.type === "open" && m.what === "saveLog") { location.href = "api/log"; return; }
		if (!window.ChaosDesktop && m.type === "open" && m.what === "testing") { window.open("https://github.com/IAmNotGrass/chaoslock/blob/main/TESTING.md", "_blank", "noopener"); return; }
		const s = JSON.stringify(m);
		if (opened) socket.send(s); else queue.push(s);
	}

	connect();
	return { send, on: fn => listeners.push(fn) };
})();
