// Fails when a built stylesheet repeats a rule another stylesheet of the build already holds.
//
// The styles of a page arrive in pieces, one per lazily loaded part of the application, and the browser keeps them in the
// order they arrived. A rule that exists once always comes before the rules of the components that build on it (a part
// loads what it depends on first). A rule that exists twice does not: the second copy arrives with some later page and
// then stands after the component's own rules, which it overrides from that moment on — for the rest of the visit, and
// depending on which pages the person opened before. That is how the button of a calendar left its field and the spacing
// of pages changed with the order of navigation.
//
// Copies come from `composes: name from "other.module.css"`: the bundler puts the whole other file into every stylesheet
// that composes from it. A component carries the shared class beside its own instead
// (`className={`${ink.ink} ${styles.page}`}`). Run after `vite build` (pnpm build does).
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const assets = join(dirname(fileURLToPath(import.meta.url)), "..", "dist", "assets");

/**
 * Lists the style rules of a stylesheet, those inside `@media` and other conditional blocks too.
 * @param {string} css The stylesheet.
 * @returns {string[]} Every rule as `selector{declarations}`, with the conditions it stands in.
 */
function rulesOf(css) {
    const rules = [];
    /** @type {string[]} */
    const blocks = [];
    let start = 0;
    let quote = "";
    for (let index = 0; index < css.length; index++) {
        const char = css[index];
        if (quote) {
            if (char === "\\") {
                index += 1;
            } else if (char === quote) {
                quote = "";
            }
        } else if (char === '"' || char === "'") {
            quote = char;
        } else if (char === "{") {
            blocks.push(css.slice(start, index).trim());
            start = index + 1;
        } else if (char === "}") {
            const prelude = blocks.pop() ?? "";
            const inside = css.slice(start, index).trim();
            // A rule with declarations of its own (a block that only holds other blocks ends with nothing here).
            if (inside && prelude.startsWith(".") && !blocks.some((block) => block.startsWith("@keyframes"))) {
                rules.push(`${blocks.join(" ")} ${prelude}{${inside}}`.trim());
            }

            start = index + 1;
        } else if (char === ";" && blocks.length === 0) {
            start = index + 1;
        }
    }

    return rules;
}

/** @type {Map<string, string>} */
const owners = new Map();
/** @type {Map<string, Set<string>>} */
const copies = new Map();
for (const name of readdirSync(assets).filter((file) => file.endsWith(".css"))) {
    for (const rule of new Set(rulesOf(readFileSync(join(assets, name), "utf8")))) {
        const owner = owners.get(rule);
        if (owner === undefined) {
            owners.set(rule, name);
        } else {
            const pair = `${owner} and ${name}`;
            copies.set(pair, (copies.get(pair) ?? new Set()).add(rule));
        }
    }
}

if (copies.size > 0) {
    console.error("The build holds the same style rules in more than one stylesheet:");
    for (const [pair, rules] of copies) {
        console.error(`  ${pair}: ${rules.size} rules, the first one ${[...rules][0]?.slice(0, 100)}`);
    }

    console.error(
        'A copy loaded after a component\'s own rules overrides them. Look for `composes: … from "…"` in a CSS module: give the element both classes instead (scripts/check-styles.mjs says why).',
    );
    process.exit(1);
}

console.log(`Styles: ${owners.size} rules, each in one stylesheet.`);
