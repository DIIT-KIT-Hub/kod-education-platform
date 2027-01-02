import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import type { Page } from "@playwright/test";
import axe from "axe-core";
import { accounts } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";
import { cabinetRoutes, moreCabinetRoutes, publicRoutes } from "./support/routes";

/**
 * The sweep of accessibility (docs/ACCESSIBILITY.md): every route without an identifier is checked by axe-core against
 * the success criteria of WCAG 2.2 at the levels A and AA that a program can judge, and walked with the Tab key: the focus
 * moves on at every press and what takes it is never hidden whole behind something that stays in place (2.4.11; what is
 * hidden in part, 2.4.12 of the level AAA, is only noted in the report). A program finds
 * about a third of what an audit finds: the rest is the list of manual checks of that document.
 *
 * A plain `pnpm e2e` runs both themes at 1280 px. More is asked for by the environment:
 * - `A11Y_THEMES` (`light,dark`) and `A11Y_WIDTHS` (default `1280`; `390` is a phone, where the menu is a drawer);
 * - `A11Y_ROUTES`: a regular expression the routes must match;
 * - `A11Y_OUT`: the folder of the report (default `test-results/accessibility`): `<who>-<theme>-<width>.json`.
 */
const themes = (process.env["A11Y_THEMES"] ?? "light,dark").split(",").filter(Boolean);

/**
 * The widths of the window.
 */
const widths = (process.env["A11Y_WIDTHS"] ?? "1280").split(",").filter(Boolean).map(Number);

/**
 * The routes asked for.
 */
const wanted = new RegExp(process.env["A11Y_ROUTES"] ?? "");

/**
 * Where the report goes.
 */
const out = process.env["A11Y_OUT"] ?? join("test-results", "accessibility");

/**
 * The rules of axe-core that stand for a success criterion of WCAG 2.2, levels A and AA.
 */
const criteria = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];

/**
 * How many times Tab is pressed on a page.
 */
const presses = 40;

/**
 * An element a rule found wrong.
 */
interface FoundNode {
    /** The selector of the element. */
    readonly target: string;
    /** The beginning of its markup. */
    readonly html: string;
    /** What is wrong with it, in the words of the rule. */
    readonly summary: string;
}

/**
 * What one rule found.
 */
interface Finding {
    /** The rule. */
    readonly rule: string;
    /** How much it hinders a person, as axe-core judges it. */
    readonly impact: string;
    /** What the rule asks. */
    readonly help: string;
    /** The success criteria it stands for. */
    readonly tags: readonly string[];
    /** The page. */
    readonly route: string;
    /** The elements. */
    readonly nodes: readonly FoundNode[];
}

/**
 * Where the focus stood after a press of Tab.
 */
interface Focused {
    /** The element, in short. */
    readonly element: string;
    /** Whether it is the very element the press before left the focus on. */
    readonly same: boolean;
    /** Whether it is a field of a date or a time, which Tab walks through part by part. */
    readonly parts: boolean;
    /** How much of it is in sight, from 0 to 1. */
    readonly shown: number;
    /** What hides the rest. */
    readonly cover: string;
}

/**
 * Checks the page as it stands with axe-core.
 * @param page The page.
 * @param route Its route.
 * @returns What the rules found.
 */
async function check(page: Page, route: string): Promise<Finding[]> {
    await page.evaluate(axe.source);
    const found = await page.evaluate(async (tags) => {
        const engine = (window as unknown as { axe: typeof axe }).axe;
        const results = await engine.run(document, { runOnly: { type: "tag", values: tags }, resultTypes: ["violations"] });
        return results.violations.map((violation) => ({
            rule: violation.id,
            impact: violation.impact ?? "",
            help: violation.help,
            tags: violation.tags.filter((tag) => /^wcag\d{3,}$/.test(tag)),
            nodes: violation.nodes.slice(0, 8).map((node) => ({
                target: node.target.join(" "),
                html: node.html.slice(0, 220),
                summary: (node.failureSummary ?? "").replace(/\s+/g, " ").slice(0, 300),
            })),
        }));
    }, criteria);
    return found.map((finding) => ({ ...finding, route }));
}

/**
 * Walks the page with the Tab key.
 * @param page The page.
 * @param route Its route.
 * @param partly Takes what the walk found hidden only in part.
 * @returns What is wrong on the way, in words.
 */
async function walkWithKeyboard(page: Page, route: string, partly: string[]): Promise<string[]> {
    const problems: string[] = [];
    let stuck = 0;
    for (let press = 0; press < presses; press++) {
        await page.keyboard.press("Tab");
        const focused = await page.evaluate(async (): Promise<Focused | null> => {
            const element = document.activeElement;
            if (!(element instanceof HTMLElement) || element === document.body) {
                return null;
            }

            const kept = window as unknown as { focusedBefore?: Element };
            const same = kept.focusedBefore === element;
            kept.focusedBefore = element;
            // A field of a date or a time is one element with several stops inside it (the hours, the minutes, the button of
            // the calendar): Tab walks through them before it leaves the field.
            const parts = element instanceof HTMLInputElement && ["date", "time", "datetime-local", "month", "week"].includes(element.type);
            const name = (element.getAttribute("aria-label") ?? element.textContent ?? "").replace(/\s+/g, " ").trim().slice(0, 40);
            const described = `${element.tagName.toLowerCase()}${element.id ? `#${element.id}` : ""} "${name}"`;
            // The page and the areas inside it scroll to what took the focus, smoothly: it is measured once it stands still.
            const place = (): string => `${element.getBoundingClientRect().left}:${element.getBoundingClientRect().top}`;
            let last = "";
            for (let frame = 0; frame < 90 && last !== place(); frame++) {
                last = place();
                await new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)));
            }

            // An input drawn by its label (a check box, a file field) is shown by that label, wherever its own box lies.
            const shown = [element, ...(element instanceof HTMLInputElement ? (element.labels ?? []) : [])];
            // Nine places of the element are looked at: it is in sight where it lies inside the window with nothing else over it.
            const judge = (): { shown: number; cover: string } => {
                let best = { shown: -1, cover: "" };
                for (const part of shown) {
                    // A link that runs over two lines has its middle outside its own text: the first of its boxes is measured.
                    const box = part.getClientRects()[0] ?? part.getBoundingClientRect();
                    if (box.width === 0 || box.height === 0) {
                        continue;
                    }

                    let seen = 0;
                    let cover = "";
                    for (const across of [0.15, 0.5, 0.85]) {
                        for (const down of [0.15, 0.5, 0.85]) {
                            const x = box.left + box.width * across;
                            const y = box.top + box.height * down;
                            if (x < 0 || y < 0 || x >= window.innerWidth || y >= window.innerHeight) {
                                cover ||= "the edge of the window";
                                continue;
                            }

                            const top = document.elementFromPoint(x, y);
                            if (top === null || part.contains(top) || top.contains(part)) {
                                seen++;
                            } else {
                                const text = (top.textContent ?? "").replace(/\s+/g, " ").trim().slice(0, 30);
                                cover = `${top.tagName.toLowerCase()}.${String(top.className).slice(0, 40)} "${text}"`;
                            }
                        }
                    }

                    if (seen / 9 > best.shown) {
                        best = { shown: seen / 9, cover };
                    }
                }

                // Nothing of it has a box: there is nothing to judge.
                return best.shown < 0 ? { shown: 1, cover: "" } : best;
            };

            let judged = judge();
            if (judged.shown < 1) {
                // What covered it may be on its way out (the link that skips to the content slides away): one more look.
                await new Promise((resolve) => setTimeout(resolve, 600));
                judged = judge();
            }

            return { element: described, same, parts, shown: judged.shown, cover: judged.cover };
        });
        if (focused === null) {
            // The focus left the page for the browser's own bar: the walk is over.
            break;
        }

        // Hidden whole, it breaks 2.4.11 (level AA); hidden in part, only 2.4.12 (level AAA), which the report notes.
        if (focused.shown === 0) {
            problems.push(`${route}: the focus on ${focused.element} is hidden behind ${focused.cover}`);
        } else if (focused.shown < 1) {
            partly.push(`${route}: a part of the focused ${focused.element} is hidden behind ${focused.cover}`);
        }

        // Chromium gives a time three stops and a date with a time seven: only more presses than a field has stops show that
        // the focus is caught (review R17-03: the field of /admin/maintenance was taken for a trap after the third press).
        stuck = focused.same ? stuck + 1 : 0;
        if (stuck === (focused.parts ? 8 : 2)) {
            problems.push(`${route}: Tab does not leave ${focused.element}`);
            break;
        }
    }

    return problems;
}

/**
 * Opens a route and waits until it stands still.
 * @param page The page.
 * @param route The route.
 */
async function open(page: Page, route: string): Promise<void> {
    await page.goto(route);
    await page
        .locator("h1")
        .first()
        .waitFor({ timeout: 15_000 })
        .catch(() => undefined);
    await page.waitForLoadState("networkidle", { timeout: 5000 }).catch(() => undefined);
}

/**
 * Walks routes and writes the report.
 * @param page The page.
 * @param who Whose walk it is, for the name of the report.
 * @param routes The routes.
 * @param theme The theme.
 * @returns What was found, in lines.
 */
async function sweep(page: Page, who: string, routes: readonly string[], theme: string): Promise<string[]> {
    const lines: string[] = [];
    for (const width of widths) {
        await page.setViewportSize({ width, height: width < 768 ? 844 : 800 });
        const findings: Finding[] = [];
        const keyboard: string[] = [];
        const partly: string[] = [];
        for (const route of routes.filter((candidate) => wanted.test(candidate))) {
            await open(page, route);
            findings.push(...(await check(page, route)));
            if (theme === themes[0]) {
                keyboard.push(...(await walkWithKeyboard(page, route, partly)));
            }
        }

        mkdirSync(out, { recursive: true });
        writeFileSync(join(out, `${who}-${theme}-${width}.json`), JSON.stringify({ findings, keyboard, partly }, null, 2));
        const rules = new Map<string, Finding[]>();
        for (const finding of findings) {
            rules.set(finding.rule, [...(rules.get(finding.rule) ?? []), finding]);
        }

        for (const [rule, found] of rules) {
            const nodes = found.reduce((sum, finding) => sum + finding.nodes.length, 0);
            lines.push(
                `${who} ${theme} ${width}: ${rule} (${found[0]?.impact}) on ${found.length} pages, ${nodes} elements, first ${found[0]?.route}: ${found[0]?.nodes[0]?.target}`,
            );
        }

        lines.push(...keyboard.map((line) => `${who} ${theme} ${width}: ${line}`));
    }

    return lines;
}

test.describe("accessibility", () => {
    test.setTimeout(30 * 60_000);

    for (const theme of themes) {
        test(`the public pages meet the rules a program can check (${theme})`, async ({ page, problems }) => {
            void problems;
            await page.addInitScript((chosen) => window.localStorage.setItem("odc-theme", chosen), theme);
            const found = await sweep(page, "visitor", publicRoutes, theme);
            expect(found, found.join("\n")).toEqual([]);
        });

        test(`every page of the cabinet meets the rules a program can check (${theme})`, async ({ page, problems }) => {
            // A page that does not exist answers 404 for its data on purpose.
            problems.allow(/404|Failed to load resource/);
            await page.addInitScript((chosen) => window.localStorage.setItem("odc-theme", chosen), theme);
            await signInPage(page, accounts.admin);
            const found = await sweep(page, "administrator", [...cabinetRoutes, ...moreCabinetRoutes], theme);
            expect(found, found.join("\n")).toEqual([]);
        });
    }
});
