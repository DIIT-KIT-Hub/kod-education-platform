import { expect, type Page } from "@playwright/test";

/**
 * The real path of the page. The address bar shows only the section (`/documents` for a document's card): the router
 * keeps the real location in the history entry (`history.state.masked`).
 * @param page The page.
 * @returns The path the router works on, with the organization's prefix.
 */
export async function placeOf(page: Page): Promise<string> {
    return page.evaluate(() => {
        const state: unknown = window.history.state;
        const masked = typeof state === "object" && state !== null ? (state as { masked?: { pathname?: string } }).masked : undefined;
        return masked?.pathname ?? window.location.pathname;
    });
}

/**
 * Waits until the page is at a real path.
 * @param page The page.
 * @param pattern The expected path.
 */
export async function expectPlace(page: Page, pattern: RegExp | string): Promise<void> {
    if (typeof pattern === "string") {
        await expect.poll(() => placeOf(page)).toBe(pattern);
        return;
    }

    await expect.poll(() => placeOf(page)).toMatch(pattern);
}
