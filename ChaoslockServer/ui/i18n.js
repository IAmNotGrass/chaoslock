"use strict";

// This preference belongs to the viewer. The desktop WebView uses a different
// loopback port on each run, so use a host-only cookie there, not localStorage.
window.ChaosLang = (() => {
	const key = "chaoslock_lang";
	function preference() {
		try {
			const cookie = document.cookie.split(/;\s*/).find(v => v.startsWith(key + "="));
			return cookie?.slice(key.length + 1) || localStorage.getItem(key);
		} catch { return null; }
	}
	const english = preference() === "en";
	const dictionary = window.ChaosEnglish;
	function text(parts, ...values) {
		if (parts == null) return parts;
		const key = typeof parts === "string" ? parts : parts.reduce((s, p, i) => s + "{" + (i - 1) + "}" + p);
		let message = english && Object.hasOwn(dictionary, key) ? dictionary[key] : key;
		if (Array.isArray(message)) message = message[values[0] === 1 ? 0 : 1];
		return values.length ? message.replace(/\{(\d+)\}/g, (_, i) => String(values[i])) : message;
	}
	function switchLanguage() {
		const next = english ? "zh" : "en";
		try { document.cookie = key + "=" + next + "; Path=/; Max-Age=31536000; SameSite=Strict"; } catch {}
		if (preference() !== next) {
			try { localStorage.setItem(key, next); } catch {}
		}
		if (preference() !== next) return false;
		location.reload();
		return true;
	}

	// Only fixed UI strings go through the dictionary. Keep interpolated names,
	// paths, commands, titles, chat and server logs out of the translation pass.
	function status(s) {
		if (!english || !s) return s;
		if (Object.hasOwn(dictionary, s)) return text(s);
		return s.replace(/^已切换到「(.*)」，返回等待阶段$/, "Switched to “$1”. Back to the Hideout.")
			.replace(/^检查游戏文件 (\d+) 个（新链接 (\d+)，复制 (\d+)）$/, "Checked $1 files · $2 linked · $3 copied")
			.replace(/^链接游戏文件 (\d+) 个$/, "Linked $1 files")
			.replace(/^下载 (.+)：完成$/, "Downloaded $1")
			.replace(/^下载 (.+)：(.*)$/, "Downloading $1 · $2")
			.replace(/^失败：(.*)（开服时会重试）$/, "Failed · $1 (will retry at launch)")
			.replace(/^在服务器上：/, "On server · ")
			.replace(/^删除失败：/, "Delete failed · ")
			.replace(/^切换玩法失败：/, "Failed to switch modes · ");
	}

	function localizeGame() {
		if (!english) return;
		const { names, stats } = window.ChaosGameEnglish;
		for (const hero of window.ChaosHeroes) hero[1] = hero[2];
		for (const item of window.ChaosMeleeItems) item[1] = names[item[0]] ?? item[1];
		for (const [id, ability] of Object.entries(window.ChaosAbilities)) ability[0] = names[id] ?? ability[0];
		// These are display-only catalogues. The serialized mode stores IDs and numbers.
		const stat = s => typeof s === "string" && Object.hasOwn(stats, s) ? stats[s] : s;
		for (const table of [window.ChaosItems, window.ChaosEffectItems, window.ChaosItemEffects, window.ChaosBrokerItems]) {
			for (const [id, item] of Object.entries(table)) {
				item.name = names[id] ?? item.name;
				for (const field of ["stats", "values", "extras", "active", "fixed"]) {
					if (Array.isArray(item[field])) item[field] = item[field].map(row => Array.isArray(row) ? row.map((v, i) => i === 2 ? v : stat(v)) : stat(row));
				}
				if (item.special) item.special = stat(item.special);
			}
		}
	}

	// Translate the static shell once, before any host or player data arrives.
	if (english) {
		document.documentElement.lang = "en";
		const nodes = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
		while (nodes.nextNode()) {
			const node = nodes.currentNode, s = node.data.trim();
			if (Object.hasOwn(dictionary, s)) node.data = node.data.replace(s, () => node.parentElement.dataset.en || text(s));
		}
		for (const attr of ["title", "aria-label", "placeholder", "alt"]) {
			for (const el of document.querySelectorAll("[" + attr + "]")) el.setAttribute(attr, text(el.getAttribute(attr)));
		}
	}
	return { text, english, status, switchLanguage, localizeGame };
})();
