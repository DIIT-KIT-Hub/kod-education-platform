import type { Page } from "@playwright/test";
import { accounts } from "./support/accounts";
import { createDocument } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { placeOf } from "./support/places";

/**
 * Prints the open page to a PDF as the browser's dialog does and counts its sheets.
 * @param page The page.
 * @returns The number of sheets.
 */
async function printedPages(page: Page): Promise<number> {
    const pdf = (await page.pdf({ preferCSSPageSize: true, printBackground: true })).toString("latin1");
    return pdf.match(/\/Type\s*\/Page\b/g)?.length ?? 0;
}

test("a sheet is printed alone, without a page before or after it", async ({ page, problems }) => {
    void problems;
    await signInPage(page, accounts.press);
    await createDocument(page, { title: `Аркуш для друку ${Date.now()}`, signers: [accounts.press], submit: false });
    const card = await placeOf(page);

    for (const paper of ["sheet", "protocol"]) {
        await page.goto(`${card}/${paper}`);
        await expect(page.getByRole("button", { name: "Друкувати" })).toBeVisible();
        await expect(page.getByRole("article")).toBeVisible();
        expect(await printedPages(page), paper).toBe(1);
        await page.emulateMedia({ media: "print" });
        await expect(page.getByRole("region", { name: "Поточна організація" })).toBeHidden();
        await page.emulateMedia({ media: null });
    }
});

test("a page of the manual is printed without a blank sheet at its end", async ({ page }) => {
    await signInPage(page, accounts.press);
    await page.goto("/help/profile-sessions");
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    const height = await page.evaluate(() => document.querySelector("main")?.getBoundingClientRect().height ?? 0);
    expect(await printedPages(page)).toBeLessThanOrEqual(Math.ceil(height / 900) + 1);
});
