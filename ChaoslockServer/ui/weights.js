"use strict";

// The live editor and the local component gallery share the same draft operations.
// Storage, undo grouping and warnings belong to the host page.
window.ChaosWeights = (() => {
	const tx = globalThis.window?.ChaosLang?.text ?? ((s, ...args) => typeof s === "string" ? s : String.raw({ raw: s }, ...args));
	const { esc, segmented, pressOne } = window.ChaosUI;
	const Brawl = window.ChaosBrawl;
	const $ = (selector, root) => root.querySelector(selector);
	const $$ = (selector, root) => [...root.querySelectorAll(selector)];
	const ITEM_CATS = [["weapon", tx("武器")], ["vitality", tx("活力")], ["spirit", tx("元灵")], ["legend", tx("传说")]];
	const itemCategory = it => it.tier === 5 ? "legend" : it.cat;
	const tierName = t => t === 5 ? tx("传说") : `T${t}`;

	function filterItems(items, filter, search, selected) {
		const query = search.trim().toLowerCase();
		return items.filter(([id, it]) =>
			(filter === "all" || filter === itemCategory(it) || (filter === "edited" && selected(id)))
			&& (!query || it.name.toLowerCase().includes(query) || id.includes(query)));
	}

	function allocationMarkup(kind, title, names) {
		return `<section class="tier-allocation ${kind}" aria-label="${title}">
			<div class="brawl-line tier-mode"><b>${title}</b>
				<small class="allocation-status"></small>
				<button class="btn xs link" type="button" data-restore aria-label="${tx`还原${title}`}">${tx("还原")}</button>
			</div>
			<div class="tier-values">${names.map(name => `<span>${name}<b></b></span>`).join("")}</div>
			<div class="tier-track">
				<div class="tier-strip" aria-hidden="true">${names.map(() => "<i></i>").join("")}</div>
				${names.slice(1).map((name, i) => `<button type="button" role="slider" aria-label="${tx`${names[i]}与${name}的分界线`}"></button>`).join("")}
			</div>
		</section>`;
	}

	function wheelEditor(b, changed, { round = -1, onRound = () => {}, endEdit = () => {}, embedded = false } = {}) {
		const weights = document.createElement("section");
		weights.className = "brawl-weights";
		weights.innerHTML = `<div class="brawl-line"><b>${tx("轮盘权重")}</b><button class="btn xs link" data-reset>${tx("还原所有回合")}</button></div>
			<div class="segmented small" role="group" aria-label="${tx("轮盘权重回合")}">${[-1, ...Brawl.rounds].map(i =>
				`<button data-round="${i}" aria-pressed="${i === round}" aria-label="${i < 0 ? tx("所有回合") : tx`第 ${i+1} 回合`}">${i < 0 ? tx("所有回合") : tx`第 ${i+1} 回合`}</button>`).join("")}</div>
			<div class="round-economy">
				<button type="button" class="btn small link" data-economy-open>${tx("按回合调整基础魂魄")} ›</button>
				<div class="round-grant">
					<b>${tx("基础魂魄")}</b>
					<button type="button" class="btn xs link" data-souls-reset>${tx("还原")}</button>
					<select class="small" aria-label="${tx("基础魂魄")}"></select>
				</div>
			</div>
			${allocationMarkup("quality", tx("品质分配"), [tx("普通"), tx("稀有"), tx("传说")])}
			${allocationMarkup("enhanced", tx("加强概率"), [tx("加强"), tx("未加强")])}
			${allocationMarkup("bonus", tx("附赠物品"), [tx("不附赠"), tx("附赠 1 件"), tx("附赠 2 件")])}`;
		const guideLabel = document.createElement("small");
		guideLabel.className = "tier-guide";
		guideLabel.textContent = tx("拖动分界线调整概率");
		if (embedded) $("b", weights).replaceWith(guideLabel);
		else $("b", weights).after(guideLabel);
		const rounds = $$("[data-round]", weights);
		const openEconomy = $("[data-economy-open]", weights);
		const fields = $(".round-grant", weights), grant = $("select", fields);
		const resetSouls = $("[data-souls-reset]", fields);
		fields.title = tx("本回合普通装备总价目标，稀有、传说和附赠可超出。英雄魂魄不变。");
		openEconomy.onclick = () => { rounds[1].click(); grant.focus(); };
		function applyBudget(value) {
			Brawl.setBudget(b, round, value);
			sync();
			changed();
		}
		grant.onchange = () => applyBudget(grant.value === "" ? null : +grant.value);
		resetSouls.onclick = () => applyBudget(null);
		function syncEconomy() {
			openEconomy.hidden = round >= 0;
			fields.hidden = round < 0;
			if (round < 0) return;
			const custom = Brawl.weighted(b, round), base = Brawl.baseBudget(b, round);
			const options = Brawl.budgetOptions(b);
			grant.replaceChildren();
			if (custom) grant.add(new Option(tx("不限"), ""));
			for (const value of options) {
				const text = value.toLocaleString("en-US");
				grant.add(new Option(!custom && value === base ? tx`原版 ${text}` : text, value));
			}
			grant.value = Brawl.itemBudget(b, round, options) ?? "";
			resetSouls.hidden = !Brawl.roundChanged(b, round);
		}
		function bind(kind, keys, read, write) {
			const panel = $("." + kind, weights);
			const reset = $("[data-restore]", panel);
			const status = $(".allocation-status", panel);
			const draw = tierAllocation(panel, parts => {
				write(parts);
				sync();
				changed("brawl-" + round + "-" + kind);
			});
			reset.onclick = () => { write(null); sync(); changed(); };
			return () => {
				const mixed = round === -1 && Brawl.mixed(b, keys);
				const index = round < 0 ? 0 : round;
				const parts = mixed ? null : read(index);
				const legacy = !parts && (Brawl.legacy(b, index, keys).length > 0 ||
					keys.some(key => b.Chances?.[key + "." + index] != null));
				reset.hidden = !parts && !mixed && !legacy;
				const paired = parts && kind !== "bonus";
				status.textContent = mixed ? tx("各回合不同 · 拖动统一调整") : legacy ? tx("旧版设置 · 拖动调整") :
					parts ? (paired ? tx("两队配对") : "") : tx("原版参考");
				const ref = !parts && !mixed && !legacy ? Brawl.reference(kind, round) : null;
				panel.toggleAttribute("data-reference", !!ref);
				status.title = ref ? tx`游戏版本 6947 · ${ref.matches} 局 · ${ref.total.toLocaleString("zh-CN")} 张候选牌\n每回合 3 轮，机器人随机选物，不含重掷和圣诞轮盘。未见表示样本中未出现。` :
					paired ? tx("同轮两队按相同数量分配，具体物品各自抽取。重掷单独配对，人数不同或物品池不足时可能有差异。") : "";
				panel.toggleAttribute("data-preview", !parts);
				// Handles are guides until edited. Never write the guide positions on render or focus.
				const guide = mixed ? Brawl.rounds.map(read).find(Boolean) : null;
				draw(parts ?? ref?.guide ?? guide ?? (kind === "enhanced" ? [50, 50] : [34, 32, 34]), parts ? "" : status.textContent, ref);
			};
		}
		const render = [
			bind("quality", ["Rare", "HandRare", "Legendary"], i => Brawl.distribution(b, i), parts => Brawl.setDistribution(b, round, parts)),
			bind("enhanced", ["Enhanced"], i => {
				const value = b.Chances?.["Enhanced." + i];
				return value == null ? null : [value, 100 - value];
			}, parts => Brawl.setEnhanced(b, round, parts?.[0] ?? null)),
			bind("bonus", ["BonusOne", "BonusTwo"], i => Brawl.bonusDistribution(b, i), parts => Brawl.setBonus(b, round, parts))
		];
		function sync() {
			$("[data-reset]", weights).disabled = !Brawl.qualityChanged(b) && !Object.keys(b.ItemBudgets || {}).length;
			for (const btn of rounds) {
				const i = +btn.dataset.round;
				btn.toggleAttribute("data-edited", Brawl.roundChanged(b, i) || Object.keys(b.Chances || {}).some(k => k.endsWith("." + i))
					|| Object.keys(b.Weights || {}).some(k => k.split(".")[1] === String(i)));
			}
			syncEconomy();
			for (const draw of render) draw();
			guideLabel.hidden = !embedded && !$(".tier-allocation[data-preview]", weights);
		}
		for (const btn of rounds) btn.onclick = () => {
			round = +btn.dataset.round;
			onRound(round);
			pressOne(btn.parentElement, btn);
			sync();
		};
		$("[data-reset]", weights).onclick = () => { b.Weights = {}; delete b.Chances; delete b.ItemBudgets; sync(); changed(); };
		sync();
		return { control: weights, sync };

		function tierAllocation(panel, change) {
			const track = $(".tier-track", panel), handles = $$("button", track);
			const labels = $$(".tier-values b", panel), segments = $$(".tier-strip i", panel);
			let values, drag;
			const binary = handles.length === 1;
			const names = labels.map(label => label.parentElement.firstChild.textContent);
			const cut = i => i === 0 ? values[0] : 100 - values[2];
			const percent = e => {
				const rect = track.getBoundingClientRect();
				return (e.clientX - rect.left) * 100 / rect.width;
			};
			function move(i, x) {
				const pct = Math.min(100, Math.max(0, Math.round(x)));
				const next = binary ? [pct, 100 - pct] : Brawl.moveDivider(values, i, x);
				if (next[1] !== values[1]) change(next);
			}
			track.onpointerdown = e => {
				if (drag || e.button !== 0) return;
				const x = percent(e), hit = handles.indexOf(e.target);
				const i = hit >= 0 ? hit : Number(!binary && x > (cut(0) + cut(1)) / 2);
				drag = { pointer: e.pointerId, i, offset: hit >= 0 ? x - cut(i) : 0, round };
				track.setPointerCapture(e.pointerId);
				handles[i].focus({ preventScroll: true });
				move(i, x - drag.offset);
			};
			track.onpointermove = e => {
				if (drag?.pointer === e.pointerId && drag.round === round && panel.getClientRects().length)
					move(drag.i, percent(e) - drag.offset);
			};
			track.onlostpointercapture = () => { drag = null; endEdit(); };
			handles.forEach((handle, i) => {
				handle.onkeydown = e => {
					const step = e.shiftKey ? 5 : 1;
					const delta = { ArrowLeft: -step, ArrowDown: -step, ArrowRight: step, ArrowUp: step, Home: -100, End: 100 }[e.key];
					if (delta === undefined) return;
					e.preventDefault();
					move(i, cut(i) + delta);
				};
				handle.onkeyup = handle.onblur = endEdit;
			});
			return (parts, status, ref) => {
				values = parts;
				parts.forEach((p, i) => {
					labels[i].textContent = ref?.labels[i] ?? (status ? "" : p + "%");
					labels[i].parentElement.title = ref ? ref.counts[i] + " / " + ref.total + tx(" 张候选牌") : "";
					segments[i].style.width = (ref?.pct[i] ?? p) + "%";
				});
				if (!binary) track.style.setProperty("--rare-width", parts[1] + "cqw");
				handles.forEach((handle, i) => {
					handle.style.left = cut(i) + "%";
					handle.setAttribute("aria-valuemin", i === 0 ? 0 : cut(0));
					handle.setAttribute("aria-valuemax", i + 1 < handles.length ? cut(i + 1) : 100);
					handle.setAttribute("aria-valuenow", cut(i));
					const pair = names.slice(i, i + 2).map((name, j) => name + " " + labels[i + j].textContent).join(tx("，"));
					handle.setAttribute("aria-valuetext", ref ? status + tx("，") + pair : status || pair);
				});
			};
		}
	}

	function itemEditor(fold, b, changed, {
		broker = false, brawl = false, imageRoot = "game-image/", endEdit = () => {}, warn
	}) {
		const field = broker ? "BrokerWeights" : "ItemWeights";
		const catalogue = broker ? window.ChaosBrokerItems : window.ChaosItems;
		fold.classList.add("draft-items");
		fold.dataset.pool = field;
		const counter = $(".setting-summary", fold) || $("summary small", fold);
		const previews = document.createElement("span");
		previews.className = "weight-previews";
		counter.before(previews);
		const filters = [["all", tx("全部")], ...ITEM_CATS.filter(([id]) => !broker || id !== "legend"), ["edited", tx("已修改")]];
		const body = $(".setting-content", fold) || fold;
		body.insertAdjacentHTML("beforeend", `
			<div class="draft-head">
				<div class="draft-tools"><label class="search"><svg class="ic" aria-hidden="true"><use href="#i-search"/></svg><input placeholder="${tx("搜索物品")}" aria-label="${tx`搜索${broker ? tx("圣诞") : tx("乱斗")}物品`}"></label>
					<button class="btn xs link" data-clear-items>${tx("全部还原")}</button></div>
				${segmented("filter", filters, "all", "small")}
				<p class="hint">${tx`100% 原版 · 0% ${broker ? tx("零权重") : tx("禁用")} · 滚轮 ±5% · Shift 微调`}</p>
			</div>
			<div class="draft-grid"></div>`);
		const search = $("input", fold), grid = $(".draft-grid", fold), clear = $("[data-clear-items]", fold);
		const items = Object.entries(catalogue).filter(([, it]) => !brawl || !it.noBrawl);
		const weight = id => b[field]?.[id] ?? 100;
		let filter = "all";
		function summary() {
			const ids = Object.keys(b[field] || {}).filter(id => catalogue[id] && weight(id) !== 100);
			const count = ids.length;
			const shown = count > 4 ? ids.slice(0, 3) : ids;
			const key = shown.join(",") + ":" + count;
			if (previews.dataset.key !== key) {
				previews.dataset.key = key;
				previews.replaceChildren();
				for (const id of shown) {
					const it = catalogue[id];
					const cell = document.createElement("span");
					cell.dataset.initial = it.name[0];
					const img = new Image();
					img.alt = it.name;
					img.onerror = () => img.remove();
					img.src = imageRoot + it.icon;
					cell.append(img);
					previews.append(cell);
				}
				if (count > 4) {
					const more = document.createElement("span");
					more.textContent = "…";
					more.title = tx("另有 ") + (count - 3) + tx(" 件");
					previews.append(more);
				}
			}
			shown.forEach((id, i) => {
				const tile = previews.children[i];
				tile.title = catalogue[id].name + " · " + (weight(id) === 0 ? tx("禁用") : weight(id) + "%");
				tile.toggleAttribute("data-banned", weight(id) === 0);
			});
			counter.textContent = count ? tx`已改 ${count} 件` : tx("原版");
			clear.disabled = !Object.keys(b[field] || {}).length;
		}
		function tile([id, it]) {
			const name = esc(it.name);
			return `<label class="ip-item draft-tile cat-${it.cat}" data-id="${esc(id)}" data-weight="${weight(id)}"
					title="${tx`${name} · 同阶相对权重 0–${Brawl.maxItemWeight}%`}">
				<span class="art" data-initial="${esc(it.name[0])}"><img class="gimg" src="${esc(imageRoot + it.icon)}" alt="" onerror="this.remove()"></span><span class="name">${name}</span>
				<span class="weight-field"><input inputmode="numeric" type="text" aria-label="${tx`${name}权重百分比`}" value="${weight(id)}"><span>%</span></span>
			</label>`;
		}
		function draw() {
			const entries = filterItems(items, filter, search.value, id => weight(id) !== 100);
			grid.innerHTML = [1, 2, 3, 4, 5].map(t => {
				const group = entries.filter(([, it]) => it.tier === t);
				return group.length ? `<div class="ip-row"><b>${tierName(t)}</b><div>${group.map(tile).join("")}</div></div>` : "";
			}).join("") || `<p class="hint center">${tx("没有符合条件的物品")}</p>`;
		}
		function apply(input, value) {
			const cell = input.closest(".draft-tile"), id = cell.dataset.id;
			value = Math.min(Brawl.maxItemWeight, Math.max(0, value));
			if (!value && weight(id) !== 0 && !catalogue[id].restricted) {
				const peers = items.filter(([k, it]) => it.tier === catalogue[id].tier && !it.restricted && weight(k) !== 0);
				if (peers.length <= 3) {
					input.value = weight(id);
					return warn(broker ? tx("同阶至少保留 3 件无队伍限制的物品") : tx("同阶至少保留 3 件物品，供轮盘选取"));
				}
			}
			input.value = value;
			if (weight(id) === value) return;
			Brawl.setItem(b, id, value, broker);
			cell.dataset.weight = value;
			summary();
			changed("brawl-item-" + id);
		}
		// Keep the first matches visible even after filtering from the bottom of a long grid.
		function refilter() {
			const detail = fold.closest(".detail");
			if (detail) {
				const offset = fold.getBoundingClientRect().top - detail.getBoundingClientRect().top;
				if (offset < 0) detail.scrollTop += offset;
			}
			grid.scrollTop = 0;
			draw();
		}
		fold.ontoggle = () => { if (fold.open) draw(); };
		search.oninput = refilter;
		fold.onclick = e => {
			const button = e.target.closest("button");
			if (!button) return;
			if (button.dataset.filter) {
				filter = button.dataset.filter;
				pressOne(button.parentElement, button);
			} else if (button === clear) {
				delete b[field];
				summary(); changed();
			} else return;
			refilter();
		};
		grid.onfocusin = e => e.target.select();
		grid.oninput = e => {
			const input = e.target;
			if (/^\d+$/.test(input.value)) apply(input, +input.value);
			else if (input.value) input.value = input.closest(".draft-tile").dataset.weight;
		};
		// Keep a restored tile in place while typing 1000 or scrolling past 100.
		function prune(cell) {
			if (filter !== "edited" || cell.dataset.weight !== "100" || cell.matches(":hover, :focus-within")) return;
			const row = cell.closest(".ip-row");
			cell.remove();
			if (!$(".draft-tile", row)) row.remove();
			if (!grid.childElementCount) draw();
		}
		grid.onfocusout = e => {
			const cell = e.target.closest(".draft-tile");
			e.target.value = cell.dataset.weight;
			endEdit();
			prune(cell);
		};
		grid.onpointerout = e => {
			const cell = e.target.closest(".draft-tile");
			if (cell && !cell.contains(e.relatedTarget)) prune(cell);
		};
		grid.onkeydown = e => {
			if (e.key === "Enter") e.target.blur();
			if (e.key !== "ArrowUp" && e.key !== "ArrowDown") return;
			e.preventDefault();
			apply(e.target, +e.target.closest(".draft-tile").dataset.weight + (e.key === "ArrowUp" ? 1 : -1));
		};
		// Don't let a scroll that started in the gutter change every item it passes.
		let lastCell, distance = 0, last = -Infinity;
		fold.addEventListener("wheel", e => {
			const cell = e.target.closest(".draft-tile");
			const delta = e.deltaY || (e.shiftKey ? e.deltaX : 0);
			if (!delta || e.ctrlKey || e.metaKey || e.altKey) return;
			if (!cell || (!lastCell && e.timeStamp - last < 180)) {
				lastCell = null; last = e.timeStamp;
				return;
			}
			e.preventDefault();
			if (cell !== lastCell || e.timeStamp - last > 250 || delta * distance < 0) distance = 0;
			lastCell = cell; last = e.timeStamp;
			distance += e.deltaMode ? Math.sign(delta) * 50 : delta;
			if (Math.abs(distance) < 50) return;
			apply($("input", cell), weight(cell.dataset.id) - Math.sign(distance) * (e.shiftKey ? 1 : 5));
			distance = 0;
		}, { passive: false });
		summary();
		return { sync() { summary(); if (fold.open) draw(); } };
	}

	return { wheelEditor, itemEditor, filterItems, ITEM_CATS, itemCategory, tierName };
})();
