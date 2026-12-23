"use strict";
// The UI standard (docs/UI.md) as checks: colours, type sizes and radii come from the tokens in
// components.css, choices are marked with aria-pressed, and icon-only buttons are named.
// Run: node --test tests/
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");

const ui = path.join(__dirname, "../ChaoslockServer/ui");
const read = f => fs.readFileSync(path.join(ui, f), "utf8");
// The stylesheets without comments, without the token block (where the literal values live) and
// without data: URLs.
const sheets = Object.fromEntries(["components.css", "app.css"].map(f => [f, read(f)
	.replace(/\/\*[\s\S]*?\*\//g, "")
	.replace(/:root\s*\{[^}]*\}/g, "")
	.replace(/url\("data:[^"]*"\)/g, "")]));
const lines = (css, re) => css.split("\n").map((l, i) => [i + 1, l.trim()]).filter(([, l]) => re.test(l));

test("colours come from the tokens", () => {
	for (const [file, css] of Object.entries(sheets))
		assert.deepEqual(lines(css, /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i), [], `${file}: literal colours (add a token in components.css)`);
});

test("type sizes are the nine --fs steps", () => {
	for (const [file, css] of Object.entries(sheets)) {
		assert.deepEqual(lines(css, /font-size:\s*(?!\s|var\(--fs-|inherit)/), [], `${file}: font-size not from --fs-*`);
		assert.deepEqual(lines(css, /font:(?![^;]*var\(--fs-)(?!\s*inherit)/), [], `${file}: font shorthand without an --fs-* size`);
	}
});

test("corners are --r, --r-panel, --r-pill or round", () => {
	for (const [file, css] of Object.entries(sheets))
		assert.deepEqual(lines(css, /border-radius:\s*(?!\s|var\(--r|50%|0[;\s])/), [], `${file}: radius not from the tokens`);
});

test("chosen buttons use aria-pressed, not a class", () => {
	for (const [file, css] of Object.entries(sheets))
		assert.deepEqual(lines(css, /(button|\.segmented [^{]*|\.tabs [^{]*)\.(on|active)\b/), [], `${file}: selected state drawn from a class`);
	for (const file of ["app.js", "components.js", "weights.js"])
		assert.doesNotMatch(read(file), /classList\.toggle\("(on|active)",\s*\w+ === b\)/, file + ": use pressOne()");
});

test("icon-only buttons in the page have a name", () => {
	const html = read("index.html");
	const unnamed = [...html.matchAll(/<(button|summary)\b([^>]*)>([\s\S]*?)<\/\1>/g)]
		.filter(([, , attrs, inner]) => !inner.replace(/<svg[\s\S]*?<\/svg>/g, "").replace(/<[^>]+>/g, "").trim() && !/\b(title|aria-label)=/.test(attrs))
		.map(m => m[0].slice(0, 80));
	assert.deepEqual(unnamed, []);
});

test("app and standalone gallery load the same UI module before their entry points", () => {
	for (const [page, entry] of [["index.html", "app.js"], ["../../docs/components.html", "components-demo.js"]]) {
		const scripts = [...read(page).matchAll(/<script src="([^"]+)"/g)]
			.map(m => path.resolve(ui, path.dirname(page), m[1]));
		const entryIndex = scripts.indexOf(path.resolve(ui, path.dirname(page), entry));
		const index = scripts.indexOf(path.join(ui, "weights.js"));
		for (const dep of ["components.js", "events.js"]) {
			const depIndex = scripts.indexOf(path.join(ui, dep));
			assert.ok(depIndex >= 0 && depIndex < index && index < entryIndex, page + ": " + dep);
		}
	}
});

test("shared controls initialize without a host and select exactly one matching value", () => {
	const window = {};
	require("node:vm").runInNewContext(read("components.js"), { window });
	const html = window.ChaosUI.segmented("rounds", [[3, "3"], [4, "4"], [5, "5"]], 4);
	assert.equal(html.match(/aria-pressed="true"/g).length, 1);
	assert.match(html, /data-rounds="4" aria-pressed="true"/);
});
