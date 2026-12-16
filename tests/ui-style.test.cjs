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
	assert.doesNotMatch(read("app.js"), /classList\.toggle\("(on|active)",\s*\w+ === b\)/, "app.js: use pressOne()");
});

test("icon-only buttons in the page have a name", () => {
	const html = read("index.html");
	const unnamed = [...html.matchAll(/<(button|summary)\b([^>]*)>([\s\S]*?)<\/\1>/g)]
		.filter(([, , attrs, inner]) => !inner.replace(/<svg[\s\S]*?<\/svg>/g, "").replace(/<[^>]+>/g, "").trim() && !/\b(title|aria-label)=/.test(attrs))
		.map(m => m[0].slice(0, 80));
	assert.deepEqual(unnamed, []);
});
