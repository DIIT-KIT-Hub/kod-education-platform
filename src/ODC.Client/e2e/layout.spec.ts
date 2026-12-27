import { randomBytes } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import type { Browser, Page } from "@playwright/test";
import { accounts, callApi, confirmSignIn, passwordOf, readAccount, rememberAccount, signIn } from "./support/accounts";
import { createDocument } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { clearMarks, forgetMarks, inspectLayout, inspectOpened, markTriggers, settle, type LayoutFinding } from "./support/layout";
import { codeFromMail } from "./support/mail";
import { cabinetRoutes, moreCabinetRoutes, publicRoutes } from "./support/routes";

/**
 * The sweep of the layout (docs/UI-FILTERS-AND-SPACING.md): every route, at several widths, measured mechanically — the
 * page never scrolls sideways, no control leaves the window or is cut, a placeholder and a short value fit in their
 * field, an icon stays in its control, nothing covers a control — and every panel a page opens (a select, a calendar, a
 * filter panel, a menu, a folded part) lies inside the window beside what opened it.
 *
 * A plain `pnpm e2e` runs the short form: the platform administrator and a visitor at 320, 1280 and 2560 px. The whole
 * matrix is asked for by the environment:
 * - `LAYOUT_ROLES`: names of `people` below, or `all` (default `system-admin`);
 * - `LAYOUT_WIDTHS`: the widths to measure (default `320,1280,2560`; the whole set is `320,360,390,768,1024,1280,1440,1920,2560`);
 * - `LAYOUT_OPEN_WIDTHS`: the widths at which every panel is opened too (default `320,1280`);
 * - `LAYOUT_THEMES` (`light,dark`) and `LAYOUT_LANGUAGES` (`uk,en`): default `light` and `uk`;
 * - `LAYOUT_ROUTES`: a regular expression the routes must match;
 * - `LAYOUT_NAVIGATION`: `app` (default) goes from page to page inside the application, as a person does, so the styles of
 *   every page visited before are loaded when the next one is measured; `load` loads every page anew;
 * - `LAYOUT_OUT`: a folder for the report (`<role>-<language>-<theme>.json`) and the screenshots;
 * - `LAYOUT_SHOTS`: `all` for a screenshot of every page and panel, `errors` (default) only of those with a finding.
 */
const everyWidth = [320, 360, 390, 768, 1024, 1280, 1440, 1920, 2560] as const;

/**
 * The window of a width: the height of a common screen that wide.
 */
const heights: Record<number, number> = {
    320: 640,
    360: 740,
    390: 844,
    768: 1024,
    1024: 768,
    1280: 800,
    1440: 900,
    1920: 1080,
    2560: 1440,
};

/**
 * Whom the sweep signs in as.
 */
interface Persona {
    /** The account. */
    readonly email: string;
    /** The organization whose address the person works at, when it is not their own. */
    readonly organization?: string;
    /** What must exist before the person signs in: an account of the sweep's own, an admission. */
    readonly prepare?: (browser: Browser) => Promise<void>;
    /** Whether the person stops at the photo step, so the cabinet's pages are closed to them. */
    readonly withoutPhoto?: boolean;
}

/** The accounts the sweep makes for itself: the demo data names nobody for them. */
const own = {
    /** A deputy head of a unit. */
    deputyOfUnit: "layout.deputy.unit@odc.local",
    /** A person who has an authenticator and no photo yet. */
    withoutPhoto: "layout.no.photo@odc.local",
} as const;

/**
 * Makes an account of the sweep's own and activates it with the e-mailed code, once per database (the state folder
 * remembers its password).
 * @param browser The browser.
 * @param email The account.
 * @param lastName Its last name.
 * @param position The unit and the role of its position by their codes, or null for a person without one.
 */
async function prepareAccount(
    browser: Browser,
    email: string,
    lastName: string,
    position: { unit: string; role: string } | null,
): Promise<void> {
    if (readAccount(email).password) {
        return;
    }

    const admin = await browser.newContext();
    await signIn(admin, accounts.admin);
    const positions: { unitId: string; roleId: string; title: string; isPrimary: boolean }[] = [];
    if (position) {
        const units = await callApi(admin.request, "GET", `/api/v1/organization-units/list?Search=${position.unit}&PageSize=100`);
        const roles = await callApi(admin.request, "GET", "/api/v1/roles?PageSize=100");
        const unit = (units.body?.["items"] as { id: string; code: string }[] | undefined)?.find((item) => item.code === position.unit);
        const role = (roles.body?.["items"] as { id: string; code: string }[] | undefined)?.find((item) => item.code === position.role);
        expect(unit, `the unit ${position.unit}`).toBeTruthy();
        expect(role, `the role ${position.role}`).toBeTruthy();
        positions.push({ unitId: unit?.id ?? "", roleId: role?.id ?? "", title: "Заступник керівника", isPrimary: true });
    }

    const created = await callApi(admin.request, "POST", "/api/v1/users", {
        email,
        lastName,
        firstName: "Олена",
        middleName: null,
        phoneNumber: null,
        positions,
        grantedPermissions: [],
        deniedPermissions: [],
    });
    // An account left by a run whose state was lost is activated again below: the administrator resets nothing here.
    expect([200, 201, 204, 409], JSON.stringify(created.body)).toContain(created.status);
    await admin.close();

    const owner = await browser.newContext();
    const asked = Date.now();
    expect((await callApi(owner.request, "POST", "/api/v1/auth/activation", { email })).status).toBeLessThan(300);
    const code = await codeFromMail(email, asked);
    expect((await callApi(owner.request, "POST", "/api/v1/auth/activation/code", { code })).status).toBeLessThan(300);
    const password = `Lay-${randomBytes(9).toString("base64url")}-4Z`;
    const set = await callApi(owner.request, "POST", "/api/v1/auth/activation/password", { newPassword: password });
    expect(set.status, JSON.stringify(set.body)).toBeLessThan(300);
    rememberAccount(email, { password });
    await owner.close();
}

/**
 * Has a person of the second organization admitted to the first one: the head of the first sends them a document to sign.
 * @param browser The browser.
 */
async function admitGuest(browser: Browser): Promise<void> {
    const guest = await browser.newContext();
    await signIn(guest, accounts.fund);
    const context = (await (await guest.request.get("/api/v1/auth/context")).json()) as {
        organizations?: { code: string; access: string }[];
    };
    await guest.close();
    if (context.organizations?.some((item) => item.code === "ORG" && item.access === "Guest")) {
        return;
    }

    const author = await browser.newContext();
    await signIn(author, accounts.director);
    const page = await author.newPage();
    await createDocument(page, { title: `Огляд макета ${randomBytes(3).toString("hex")}`, signers: [accounts.fund], submit: true });
    await author.close();
}

const people: Record<string, Persona> = {
    "system-admin": { email: accounts.admin },
    // The platform administrator in an organization they hold no position in.
    platform: { email: accounts.admin, organization: "FUND" },
    head: { email: accounts.director },
    "deputy-head": { email: accounts.deputy },
    "head-of-unit": { email: accounts.headIt },
    "deputy-head-of-unit": {
        email: own.deputyOfUnit,
        prepare: (browser) => prepareAccount(browser, own.deputyOfUnit, "Макетна", { unit: "IT", role: "deputy-head-of-unit" }),
    },
    "records-clerk": { email: accounts.clerk },
    "hr-specialist": { email: accounts.hr },
    employee: { email: accounts.engineer },
    external: { email: accounts.external },
    // The head of the second organization, a guest of the first one: a route there names them.
    guest: { email: accounts.fund, organization: "ORG", prepare: admitGuest },
    // An account that has not chosen its photo: every page of the cabinet leads to that step.
    "awaiting-photo": {
        email: own.withoutPhoto,
        withoutPhoto: true,
        prepare: (browser) => prepareAccount(browser, own.withoutPhoto, "Безфотна", null),
    },
};

/**
 * Reads a list from the environment.
 * @param name The variable.
 * @param fallback The value when it is not set.
 * @returns The items.
 */
function listOf(name: string, fallback: string): string[] {
    return (process.env[name] ?? fallback)
        .split(",")
        .map((item) => item.trim())
        .filter(Boolean);
}

const roles = listOf("LAYOUT_ROLES", "system-admin").flatMap((name) => (name === "all" ? Object.keys(people) : [name]));
const widths = listOf("LAYOUT_WIDTHS", "320,1280,2560").flatMap((item) => (item === "all" ? [...everyWidth] : [Number(item)]));
const openWidths = new Set(listOf("LAYOUT_OPEN_WIDTHS", "320,1280").flatMap((item) => (item === "all" ? [...everyWidth] : [Number(item)])));
const themes = listOf("LAYOUT_THEMES", "light");
const languages = listOf("LAYOUT_LANGUAGES", "uk");
const routeFilter = process.env["LAYOUT_ROUTES"] ? new RegExp(process.env["LAYOUT_ROUTES"]) : null;
const outFolder = process.env["LAYOUT_OUT"] ?? null;
const shotsMode = process.env["LAYOUT_SHOTS"] ?? "errors";
const insideApp = (process.env["LAYOUT_NAVIGATION"] ?? "app") === "app";

/**
 * A finding with the place it was made at.
 */
interface PlacedFinding extends LayoutFinding {
    /** The route. */
    readonly route: string;
    /** The width of the window. */
    readonly width: number;
    /** What was open: `page`, or the names of the opened triggers. */
    readonly state: string;
}

/**
 * One walk of the routes: a person (or a visitor), a language and a theme.
 */
interface Walk {
    /** The name of the run, for files. */
    readonly name: string;
    /** The prefix of every route (`/o/CODE` for another organization). */
    readonly prefix: string;
    /** Everything found. */
    readonly findings: PlacedFinding[];
    /** The shapes of routes already walked (`/documents/:id`). */
    readonly shapes: Set<string>;
    /** The routes still to walk. */
    readonly queue: string[];
    /** The triggers of the frame around the pages already opened at a width. */
    readonly shellDone: Set<string>;
    /** Whether the application is loaded, so the next route is reached inside it. */
    loaded: boolean;
}

/**
 * The shape of a route: its path with every identifier replaced, so one document's card stands for all of them.
 * @param path The path, without the organization's prefix.
 * @returns The shape.
 */
function shapeOf(path: string): string {
    const parts = path.split("/").filter(Boolean);
    return `/${parts
        .map((part, index) => {
            const before = parts[index - 1];
            if (/^[0-9a-f]{8}-[0-9a-f]{4}-/i.test(part) || /^\d+$/.test(part)) {
                return ":id";
            }

            if (
                (before === "news" && part !== "manage") ||
                before === "help" ||
                before === "organizations" ||
                before === "verify" ||
                before === "chats"
            ) {
                return ":name";
            }

            return part;
        })
        .join("/")}`;
}

/**
 * A name of a file from a text.
 * @param text The text.
 * @returns Letters, digits and dashes.
 */
function slug(text: string): string {
    return (
        text
            .replace(/[^\p{L}\p{N}]+/gu, "-")
            .replace(/^-|-$/g, "")
            .slice(0, 80) || "home"
    );
}

/**
 * Saves a screenshot of the page as it is, when the run keeps them.
 * @param page The page.
 * @param walk The walk.
 * @param route The route.
 * @param width The width.
 * @param state What is open.
 * @param failed Whether the state has an error.
 */
async function shoot(page: Page, walk: Walk, route: string, width: number, state: string, failed: boolean): Promise<void> {
    if (!outFolder || (shotsMode !== "all" && !failed)) {
        return;
    }

    const folder = join(outFolder, "shots", walk.name, String(width));
    mkdirSync(folder, { recursive: true });
    await page
        .screenshot({
            path: join(folder, `${slug(route)}${state === "page" ? "" : `--${slug(state)}`}.jpg`),
            type: "jpeg",
            quality: 70,
            fullPage: state === "page",
            animations: "disabled",
        })
        .catch(() => undefined);
}

/**
 * Measures the page (or its open panels) and keeps what it finds.
 * @param page The page.
 * @param walk The walk.
 * @param route The route.
 * @param width The width.
 * @param state What is open.
 * @param root The panels to measure, or nothing for the whole page.
 * @param more Findings already made about this state.
 */
async function measure(
    page: Page,
    walk: Walk,
    route: string,
    width: number,
    state: string,
    root?: string,
    more: LayoutFinding[] = [],
): Promise<void> {
    const found = [...more, ...(await inspectLayout(page, { ...(root ? { root } : {}), hitTest: true, mark: outFolder !== null }))];
    walk.findings.push(...found.map((finding) => ({ ...finding, route, width, state })));
    await shoot(
        page,
        walk,
        route,
        width,
        state,
        found.some((finding) => finding.severity === "error"),
    );
    await clearMarks(page);
}

/**
 * Opens everything a part of the page opens — selects, calendars, menus, filter panels, folded parts — one after
 * another, measures each and closes it again; what a panel itself opens is opened too (two levels).
 * @param page The page.
 * @param walk The walk.
 * @param route The route.
 * @param width The width.
 * @param scope `main`, `shell` or a selector of the open panels.
 * @param depth How deep the panels are nested.
 * @param trail The names of the triggers opened above.
 * @param counter The next number of a trigger.
 */
async function openEverything(
    page: Page,
    walk: Walk,
    route: string,
    width: number,
    scope: string,
    depth: number,
    trail: string,
    counter: { next: number },
): Promise<void> {
    const triggers = await markTriggers(page, scope, counter.next);
    counter.next += triggers.length;
    for (const trigger of triggers.slice(0, 30)) {
        if (scope === "shell") {
            const key = `${width}|${trigger.signature}`;
            if (walk.shellDone.has(key)) {
                continue;
            }

            walk.shellDone.add(key);
        }

        const opener = page.locator(`[data-layout-trigger="${trigger.id}"]`);
        const address = page.url();
        const state = `${trail}${trail ? " › " : ""}${trigger.signature.split("|").slice(1).filter(Boolean).join(" ")}`;
        try {
            await opener.click({ timeout: 3000 });
        } catch {
            walk.findings.push({
                kind: "trigger-unreachable",
                severity: "note",
                element: trigger.signature,
                detail: "could not be pressed (covered, moving or gone)",
                box: [0, 0, 0, 0],
                route,
                width,
                state,
            });
            continue;
        }

        await settle(page);
        if (page.url() !== address) {
            await page.goBack();
            await settle(page);
            continue;
        }

        const opened = await inspectOpened(page, trigger.id, depth);
        const panels = `[data-layout-panel="${depth}"]`;
        if (opened.panels > 0) {
            await measure(page, walk, route, width, state, panels, opened.findings);
            if (depth < 2) {
                await openEverything(page, walk, route, width, panels, depth + 1, state, counter);
            }

            await page.keyboard.press("Escape");
            await settle(page);
            if ((await page.locator(`${panels}:visible`).count()) > 0) {
                await opener.click({ timeout: 2000 }).catch(() => undefined);
                await settle(page);
            }

            if ((await page.locator(`${panels}:visible`).count()) > 0) {
                walk.findings.push({
                    kind: "panel-stays-open",
                    severity: "error",
                    element: trigger.signature,
                    detail: "neither Escape nor its trigger closes the panel",
                    box: [0, 0, 0, 0],
                    route,
                    width,
                    state,
                });
                await page.goto(address);
                await settle(page);
                return;
            }

            await forgetMarks(page, depth);
        } else if (opened.unfolded) {
            await measure(page, walk, route, width, state);
            if (depth < 2) {
                await openEverything(page, walk, route, width, scope, depth + 1, state, counter);
            }

            await opener.click({ timeout: 2000 }).catch(() => undefined);
            await settle(page);
        }
    }
}

/**
 * Walks one route at every width.
 * @param page The page.
 * @param walk The walk.
 * @param route The route, without the prefix.
 */
async function walkRoute(page: Page, walk: Walk, route: string): Promise<void> {
    await page.setViewportSize({ width: widths[0] ?? 1280, height: heights[widths[0] ?? 1280] ?? 800 });
    if (insideApp && walk.loaded) {
        // As a link of the application does it: the router reads the new address, nothing is loaded anew.
        const left = await page.evaluate((path) => {
            const heading = document.querySelector("h1");
            heading?.setAttribute("data-sweep-left", "");
            window.history.pushState(null, "", path);
            window.dispatchEvent(new PopStateEvent("popstate", { state: null }));
            return heading?.textContent ?? null;
        }, `${walk.prefix}${route}`);
        await page.waitForTimeout(50);
        // The page before stays on the screen until the script and the data of the next one came, which takes seconds on
        // a busy machine: it must not be measured under the next route's name. It is gone once its heading is, or once
        // that heading reads otherwise (two routes of one page component keep the element).
        await page
            .waitForFunction(
                (text) => {
                    const heading = document.querySelector("h1[data-sweep-left]");
                    return !heading || heading.textContent !== text;
                },
                left,
                { timeout: 10_000 },
            )
            .catch(() => undefined);
    } else {
        await page.goto(`${walk.prefix}${route}`);
        walk.loaded = true;
    }

    await page
        .locator("h1")
        .first()
        .waitFor({ timeout: 15_000 })
        .catch(() =>
            walk.findings.push({
                kind: "no-heading",
                severity: "note",
                element: "h1",
                detail: "the page shows no heading",
                box: [0, 0, 0, 0],
                route,
                width: 0,
                state: "page",
            }),
        );
    for (const width of widths) {
        await page.setViewportSize({ width, height: heights[width] ?? 900 });
        await settle(page);
        await measure(page, walk, route, width, "page");
        if (openWidths.has(width)) {
            const counter = { next: 0 };
            await openEverything(page, walk, route, width, "shell", 1, "", counter);
            await openEverything(page, walk, route, width, "main", 1, "", counter);
            await forgetMarks(page);
        }

        // The pages with an identifier: one of each shape, found from the links of the pages walked.
        const links = await page.evaluate(() =>
            [...document.querySelectorAll<HTMLAnchorElement>("#main a[href]")]
                .filter((link) => link.origin === window.location.origin && !link.hasAttribute("download") && link.target !== "_blank")
                .map((link) => link.pathname),
        );
        for (const link of links) {
            const path = link.replace(/^\/o\/[^/]+(?=\/|$)/, "") || "/";
            const shape = shapeOf(path);
            if (!walk.shapes.has(shape) && !/^\/(api|media|account\/sign-out|notifications\/open)/.test(path) && walk.shapes.size < 220) {
                walk.shapes.add(shape);
                walk.queue.push(path);
            }
        }
    }
}

/**
 * Walks every route of a list and those it leads to, then writes the report.
 * @param page The page.
 * @param name The name of the run.
 * @param prefix The prefix of every route.
 * @param routes The routes to begin with.
 * @returns The errors, a line each.
 */
async function walkAll(page: Page, name: string, prefix: string, routes: readonly string[]): Promise<string[]> {
    const begin = routes.filter((route) => !routeFilter || routeFilter.test(route));
    const walk: Walk = {
        name,
        prefix,
        findings: [],
        shapes: new Set(begin.map(shapeOf)),
        queue: [...begin],
        shellDone: new Set(),
        loaded: false,
    };
    for (let route = walk.queue.shift(); route !== undefined; route = walk.queue.shift()) {
        if (!routeFilter || routeFilter.test(route)) {
            const current = route;
            await test.step(current, () => walkRoute(page, walk, current));
        }
    }

    if (outFolder) {
        mkdirSync(outFolder, { recursive: true });
        writeFileSync(join(outFolder, `${name}.json`), JSON.stringify(walk.findings, null, 1));
    }

    return walk.findings
        .filter((finding) => finding.severity === "error")
        .map((finding) => `${finding.route} @${finding.width} [${finding.state}] ${finding.kind}: ${finding.element} — ${finding.detail}`);
}

test.describe("layout", () => {
    test.beforeEach(async ({ page }) => {
        // The cabinet's own answer to "reduce motion": nothing is measured in the middle of a transition.
        await page.emulateMedia({ reducedMotion: "reduce" });
    });

    for (const theme of themes) {
        test(`the public pages keep their layout (${theme})`, async ({ page, problems }) => {
            test.setTimeout(30 * 60_000);
            void problems;
            await page.addInitScript((chosen) => window.localStorage.setItem("odc-theme", chosen), theme);
            const errors: string[] = [];
            for (const language of languages) {
                await page.goto("/account/login");
                const changed = await callApi(page.request, "POST", "/api/v1/auth/language", { language });
                expect(changed.status, JSON.stringify(changed.body)).toBeLessThan(300);
                errors.push(...(await walkAll(page, `visitor-${language}-${theme}`, "", publicRoutes)));
            }

            await callApi(page.request, "POST", "/api/v1/auth/language", { language: "uk" });
            expect(errors, "what the layout breaks").toEqual([]);
        });
    }

    for (const role of roles) {
        const person = people[role];
        if (!person) {
            throw new Error(`LAYOUT_ROLES names «${role}»: the sweep knows ${Object.keys(people).join(", ")}.`);
        }

        for (const theme of themes) {
            test(`every page keeps its layout for ${role} (${theme})`, async ({ browser, page, problems }) => {
                test.setTimeout(6 * 60 * 60_000);
                // A page the role may not open answers with a refusal the console names.
                problems.allow(/403|404|Forbidden|Not Found/i);
                await page.addInitScript((chosen) => window.localStorage.setItem("odc-theme", chosen), theme);
                await person.prepare?.(browser);
                if (person.withoutPhoto) {
                    const login = await callApi(page.request, "POST", "/api/v1/auth/login", {
                        email: person.email,
                        password: passwordOf(person.email),
                        rememberMe: false,
                    });
                    expect(login.status, JSON.stringify(login.body)).toBe(200);
                    await confirmSignIn(page.request, person.email, login.body?.["next"]);
                    await page.goto("/account/photo");
                } else {
                    await signInPage(page, person.email);
                }

                const routes = person.withoutPhoto ? ["/account/photo", "/"] : [...cabinetRoutes, ...moreCabinetRoutes];
                const errors: string[] = [];
                try {
                    for (const language of languages) {
                        const changed = await callApi(page.request, "PUT", "/api/v1/auth/language", { language });
                        expect(changed.status, JSON.stringify(changed.body)).toBeLessThan(300);
                        const prefix = person.organization ? `/o/${person.organization}` : "";
                        errors.push(...(await walkAll(page, `${role}-${language}-${theme}`, prefix, routes)));
                    }
                } finally {
                    await callApi(page.request, "PUT", "/api/v1/auth/language", { language: "uk" });
                }

                expect(errors, "what the layout breaks").toEqual([]);
            });
        }
    }
});
