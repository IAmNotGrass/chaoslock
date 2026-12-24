"use strict";

// Shared between the application and the offline component gallery. No host or mode state.
window.ChaosUI = (() => {
	const tx = globalThis.window?.ChaosLang?.text ?? ((s, ...args) => typeof s === "string" ? s : String.raw({ raw: s }, ...args));
	const esc = s => String(s).replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);
	const $ = (s, el) => el.querySelector(s);
	const $$ = (s, el) => [...el.querySelectorAll(s)];

	// The one chosen button of a segmented control or tabs (aria-pressed; components.css draws it).
	const pressOne = (group, chosen) => $$("button", group).forEach(b => b.setAttribute("aria-pressed", b === chosen));
	// A segmented control: [value, label, extra classes] each; the value goes in data-<key>.
	const segmented = (key, items, current, cls = "", attrs = "") => `<div class="segmented${cls ? " " + cls : ""}"${attrs}>${items.map(([v, label, extra]) =>
		`<button type="button" data-${key}="${v}" aria-pressed="${v === current}"${extra ? ` class="${extra}"` : ""}>${label}</button>`).join("")}</div>`;

	// ── Steppers ──────────────────────────────────────────────────
	let stepperId = 0;
	function stepper(el, onChange) {
		const input = $("input", el), [down, up] = $$("button", el);
		// Without an explicit target the label activates the minus button.
		const label = el.closest("label");
		if (label) {
			input.id ||= "stepper-" + ++stepperId;
			label.htmlFor = input.id;
		}
		const name = input.getAttribute("aria-label") || label?.querySelector("span")?.textContent || "";
		if (name) input.setAttribute("aria-label", name);
		down.setAttribute("aria-label", tx("减少") + name);
		up.setAttribute("aria-label", tx("增加") + name);
		const min = +el.dataset.min, max = +el.dataset.max, step = +(el.dataset.step || 1), dec = +(el.dataset.decimals || 0);
		const set = v => { input.value = Math.min(max, Math.max(min, Math.round(v / step) * step)).toFixed(dec); onChange && onChange(+input.value); };
		down.addEventListener("click", () => set(+input.value - step));
		up.addEventListener("click", () => set(+input.value + step));
		input.addEventListener("change", () => set(+input.value || min));
		if (el.classList.contains("time")) {
			input.title = tx("滚轮或 ↑ ↓ 调整时间，按住 Shift 加快");
			const adjust = (direction, fast) => {
				const value = Number.isFinite(+input.value) && input.value !== "" ? +input.value : min;
				set(value + direction * step * (fast ? 5 : 1));
			};
			// Limit capture to the number itself. Accumulate small touchpad movements.
			let distance = 0, last = 0;
			input.addEventListener("wheel", e => {
				if (input.disabled || e.ctrlKey || e.metaKey || e.altKey) return;
				const delta = e.deltaY || (e.shiftKey ? e.deltaX : 0);
				if (!delta) return;
				e.preventDefault();
				if (e.timeStamp - last > 250 || delta * distance < 0) distance = 0;
				last = e.timeStamp;
				distance += e.deltaMode ? Math.sign(delta) * 50 : delta;
				if (Math.abs(distance) < 50) return;
				adjust(-Math.sign(distance), e.shiftKey);
				distance = 0;
			}, { passive: false });
			input.addEventListener("keydown", e => {
				if (e.key !== "ArrowUp" && e.key !== "ArrowDown") return;
				e.preventDefault();
				adjust(e.key === "ArrowUp" ? 1 : -1, e.shiftKey);
			});
		}
		return { get: () => +input.value, set: v => { input.value = (+v).toFixed(dec); }, disable: d => { input.disabled = down.disabled = up.disabled = d; } };
	}
	const stepperHtml = (min, max, step = 1, decimals = 0, cls = "") =>
		`<span class="stepper ${cls}" data-min="${min}" data-max="${max}" data-step="${step}" data-decimals="${decimals}"><button type="button">−</button><input inputmode="decimal"><button type="button">+</button></span>`;

	const timeInput = (min, max, step, decimals = 0, cls = "") =>
		stepperHtml(min, max, step, decimals, "time " + cls);

	let serial = 0;
	function element(tag, cls, text) {
		const node = document.createElement(tag);
		if (cls) node.className = cls;
		if (text != null) node.textContent = text;
		return node;
	}

	// Rows accept any DOM control. The caller owns the values and decides when to save.
	function settingsGroup(title, rows, action) {
		const section = element("section", "settings-group");
		const head = element("header", "settings-heading");
		const heading = element("h2", "", title);
		heading.id = "settings-heading-" + ++serial;
		section.setAttribute("aria-labelledby", heading.id);
		head.append(heading);
		if (action) head.append(action);
		const list = element("div", "settings-list");
		list.append(...rows);
		section.append(head, list);
		return section;
	}

	function caption({ title, hint, badge }, target) {
		const copy = element("span", "setting-copy");
		const label = element(target ? "label" : "span", "setting-title", title);
		label.id = "setting-title-" + ++serial;
		if (target) {
			target.id ||= "setting-control-" + serial;
			label.htmlFor = target.id;
		}
		copy.append(label);
		if (badge) copy.append(element("span", "badge", badge));
		if (hint) {
			const note = element("small", "setting-hint", hint);
			note.id = "setting-hint-" + serial;
			copy.append(note);
			if (target) target.setAttribute("aria-describedby", note.id);
		}
		return copy;
	}

	function settingRow(options, control) {
		const row = element("div", "setting-row");
		const input = control.matches("input, select, textarea") ? control : control.querySelector("input, select, textarea");
		const copy = caption(options, input);
		if (!input) {
			control.setAttribute("role", "group");
			control.setAttribute("aria-labelledby", copy.firstElementChild.id);
			if (options.hint) control.setAttribute("aria-describedby", copy.lastElementChild.id);
		}
		const slot = element("div", "setting-control");
		slot.append(control);
		row.append(copy, slot);
		return row;
	}

	function expandableRow({ title, hint, summary, icon, name }, rows) {
		const fold = element("details", "setting-fold");
		// A shared name is optional. Scope it to the current editor when grouping folds.
		if (name) fold.name = name;
		const header = element("summary", "setting-row");
		if (icon) {
			icon.setAttribute("aria-hidden", "true");
			header.append(icon);
		}
		header.append(caption({ title, hint }), element("span", "setting-summary", summary));
		const content = element("div", "setting-content");
		content.append(...rows);
		fold.append(header, content);
		return fold;
	}

	function setSummary(fold, text) {
		$(".setting-summary", fold).textContent = text;
	}

	function switchControl(checked, onChange) {
		const label = element("label", "switch");
		const input = element("input");
		input.type = "checkbox";
		input.checked = checked;
		input.addEventListener("change", () => onChange(input.checked));
		label.append(input, element("span"));
		return label;
	}

	function choices(items, selected, onChange) {
		const group = element("div", "segmented small");
		for (const [value, text] of items) {
			const button = element("button", "", text);
			button.type = "button";
			button.setAttribute("aria-pressed", String(value === selected));
			button.addEventListener("click", () => {
				if (button.getAttribute("aria-pressed") === "true") return;
				pressOne(group, button);
				onChange(value);
			});
			group.append(button);
		}
		return group;
	}

	function numberControl({ title, min, max, step = 1, decimals = 0, value, time = false }, onChange) {
		const template = document.createElement("template");
		template.innerHTML = stepperHtml(+min, +max, +step, decimals, time ? "small time" : "small");
		const control = template.content.firstElementChild;
		$("input", control).setAttribute("aria-label", title);
		const api = stepper(control, onChange);
		api.set(value);
		return { control, ...api };
	}

	return {
		esc, pressOne, segmented, stepper, stepperHtml, timeInput,
		settingsGroup, settingRow, expandableRow, setSummary, switchControl, choices, numberControl,
	};
})();
