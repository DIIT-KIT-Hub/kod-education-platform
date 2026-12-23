import { test as base, expect, type BrowserContext, type Page } from "@playwright/test";
import { signIn } from "./accounts";

export { expect };

/**
 * What went wrong in the pages of a test, collected while they are open.
 */
export interface Problems {
    /** Content Security Policy violations (the strict CSP breaks pages silently otherwise). */
    readonly violations: string[];
    /** Uncaught errors and console errors. */
    readonly errors: string[];
    /**
     * Accepts console errors a test causes on purpose (a refused request it checks).
     * @param pattern What the expected messages match.
     */
    allow(pattern: RegExp): void;
}

/**
 * Watches a page for CSP violations (reported by a script that runs before any of the page's own), uncaught errors and
 * console errors.
 * @param page The page.
 * @param problems Where to collect them.
 * @param allowed The console errors to ignore.
 */
async function watch(page: Page, problems: Problems, allowed: RegExp[]): Promise<void> {
    await page.exposeFunction("reportCspViolation", (text: string) => problems.violations.push(text));
    await page.addInitScript(() => {
        document.addEventListener("securitypolicyviolation", (event) => {
            // A policy that only reports (Trusted Types for now) blocks nothing: its findings go to the server's log.
            if (event.disposition === "report") {
                return;
            }

            const report = (window as unknown as { reportCspViolation: (text: string) => void }).reportCspViolation;
            report(`${event.violatedDirective} blocked ${event.blockedURI || "inline"} at ${event.sourceFile}:${event.lineNumber}`);
        });
    });
    page.on("pageerror", (error) => problems.errors.push(`uncaught: ${error.message}`));
    page.on("console", (message) => {
        // A refused request is logged by the browser as a failed resource: the pages show those as toasts themselves.
        const text = message.text();
        const reportOnly = text.startsWith("[Report Only]");
        if (
            message.type() === "error" &&
            !reportOnly &&
            !text.startsWith("Failed to load resource") &&
            !allowed.some((pattern) => pattern.test(text))
        ) {
            problems.errors.push(`console: ${text}`);
        }
    });
}

/**
 * The fixtures of the end-to-end tests.
 */
interface Fixtures {
    /** The problems of every page of the test; the test fails when there are any. */
    problems: Problems;
    /**
     * Opens a page signed in as an account, in a browser context of its own (another person at another computer).
     * @param email The account.
     * @returns The page, at the home page.
     */
    pageAs: (email: string) => Promise<Page>;
}

/**
 * The test function of the end-to-end tests: every page (the default one and those of `pageAs`) is watched, and a CSP
 * violation, an uncaught error or a console error fails the test after it ran.
 */
export const test = base.extend<Fixtures>({
    problems: async ({ page }, provide) => {
        const allowed: RegExp[] = [];
        const problems: Problems = { violations: [], errors: [], allow: (pattern) => allowed.push(pattern) };
        await watch(page, problems, allowed);
        (page.context() as BrowserContext & { odcProblems?: Problems }).odcProblems = problems;
        await provide(problems);
        expect(problems.violations, "CSP violations").toEqual([]);
        expect(problems.errors, "errors in the page").toEqual([]);
    },
    pageAs: async ({ browser, problems }, provide) => {
        const contexts: BrowserContext[] = [];
        const allowed: RegExp[] = [];
        const own: Problems = { violations: problems.violations, errors: problems.errors, allow: (pattern) => allowed.push(pattern) };
        await provide(async (email) => {
            const context = await browser.newContext();
            contexts.push(context);
            const page = await context.newPage();
            await watch(page, own, allowed);
            await signIn(context, email);
            await page.goto("/");
            await expect(page.locator("#main")).toBeVisible();
            return page;
        });
        await Promise.all(contexts.map((context) => context.close()));
    },
});

/**
 * Signs the default page of a test in as an account and opens the home page.
 * @param page The page.
 * @param email The account.
 */
export async function signInPage(page: Page, email: string): Promise<void> {
    await signIn(page.context(), email);
    await page.goto("/");
    await expect(page.locator("#main")).toBeVisible();
}
