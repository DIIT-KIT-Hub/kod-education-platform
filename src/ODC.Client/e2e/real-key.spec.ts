import { readFileSync } from "node:fs";
import type { Locator, Page } from "@playwright/test";
import { accounts, callApi } from "./support/accounts";
import { choose, createDocument, smallPdf } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { placeOf } from "./support/places";

/**
 * The flows that need a real signing key, with the providers' real servers behind the relay. They run only when a
 * person names a key: `E2E_KEY_FILE` (a file key), `E2E_KEY_PASSWORD` and `E2E_KEY_TAX_NUMBER` (the number of its
 * certificate). Nothing of the three is ever written to the log, a trace or the repository.
 */
const key = {
    file: process.env.E2E_KEY_FILE,
    password: process.env.E2E_KEY_PASSWORD,
    taxNumber: process.env.E2E_KEY_TAX_NUMBER,
};

/**
 * Puts a secret into a field without it reaching the log of a failed action or a trace.
 * @param field The field.
 * @param secret The value.
 */
async function fillSecret(field: Locator, secret: string): Promise<void> {
    await field.evaluate((element, value) => {
        const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")?.set;
        setter?.call(element, value);
        element.dispatchEvent(new Event("input", { bubbles: true }));
    }, secret);
}

/**
 * Saves what the page shows, for a person who writes the steps.
 * @param page The page.
 * @param name The name of the picture.
 */
async function look(page: Page, name: string): Promise<void> {
    await page.screenshot({ path: `test-results/real-key/${name}.png`, fullPage: true });
}

/**
 * Reads the key in the key step of a signing wizard.
 * @param scope The page or the dialog that holds the step.
 */
async function readKey(scope: Page | Locator): Promise<void> {
    await scope
        .locator('input[type="file"][accept*=".jks"]')
        .setInputFiles({ name: "key.jks", mimeType: "application/octet-stream", buffer: readFileSync(key.file ?? "") });
    await fillSecret(scope.locator("input[autocomplete=new-password]"), key.password ?? "");
    await scope.getByRole("button", { name: "Зчитати ключ" }).click();
    // The provider is asked for the certificate through the relay.
    await expect(scope.getByRole("button", { name: "Інший ключ" })).toBeVisible({ timeout: 120_000 });
}

test.describe("with a real key", () => {
    test.skip(!key.file || !key.password || !key.taxNumber, "E2E_KEY_FILE, E2E_KEY_PASSWORD and E2E_KEY_TAX_NUMBER name a real key");
    test.setTimeout(300_000);

    test("a visitor signs a file of their own", async ({ page, problems }) => {
        void problems;
        await page.goto("/sign-file");
        await page
            .locator('input[type="file"]')
            .first()
            .setInputFiles({
                name: "заява.txt",
                mimeType: "text/plain",
                buffer: Buffer.from("Файл для перевірки підпису справжнім ключем.\n", "utf8"),
            });
        await expect(page.getByText("заява.txt").first()).toBeVisible();
        await page.getByRole("button", { name: "Далі" }).click();
        await page.getByRole("button", { name: "Далі" }).click();
        await readKey(page);
        await page.getByRole("button", { name: "Підписати", exact: true }).click();
        await expect(page.getByText("Файл підписано").first()).toBeVisible({ timeout: 180_000 });
        await look(page, "sign-file-signed");
        const download = page.waitForEvent("download");
        await page
            .getByRole("button", { name: /^Завантажити/ })
            .first()
            .click();
        const file = await download;
        console.log("signed file:", file.suggestedFilename().replace(/\d{10}/g, "##########"));
        const path = await file.path();
        expect(readFileSync(path).length).toBeGreaterThan(1000);
    });

    test("a visitor signs a PDF inside the file", async ({ page, problems }) => {
        void problems;
        await page.goto("/sign-file");
        await page
            .locator('input[type="file"]')
            .first()
            .setInputFiles({ name: "document.pdf", mimeType: "application/pdf", buffer: smallPdf("A real PAdES signature") });
        await expect(page.getByText("document.pdf").first()).toBeVisible();
        await page.getByRole("button", { name: "Далі" }).click();
        await choose(page, "Оберіть, у якому форматі підписати документ", "PAdES. Дані та підпис зберігаються в PDF-файлі (*.pdf)");
        await page.getByRole("button", { name: "Далі" }).click();
        await readKey(page);
        await page.getByRole("button", { name: "Підписати", exact: true }).click();
        await expect(page.getByText("Файл підписано").first()).toBeVisible({ timeout: 180_000 });
        const download = page.waitForEvent("download");
        await page
            .getByRole("button", { name: /^Завантажити/ })
            .first()
            .click();
        const file = await download;
        await file.saveAs("test-results/real-key/signed.pdf");
    });

    test("a signer confirms the taxpayer number and signs a document", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.admin);
        const saved = await callApi(page.request, "PUT", "/api/v1/profile/tax-number", { taxNumber: key.taxNumber });
        expect(saved.status, JSON.stringify(saved.body).replace(/\d{10}/g, "##########")).toBe(204);

        const title = `Справжній підпис ${Date.now()}`;
        await createDocument(page, { title, signers: [accounts.admin], submit: true });
        // The editor leaves the author on the card of the new document.
        const card = await placeOf(page);
        console.log("card:", card);
        await page.getByRole("button", { name: "Підписати", exact: true }).click();
        const dialog = page.getByRole("dialog", { name: "Підписання документа" });
        await expect(dialog.getByText("Цілісність підтверджено")).toBeVisible();
        await readKey(dialog);
        await look(page, "document-key-read");
        await dialog.getByRole("button", { name: "Підписати", exact: true }).click();
        await look(page, "document-after-sign-click");
        // The statement about the taxpayer number is signed once per account: a second run finds the number confirmed.
        const statement = page.getByRole("region", { name: "Текст заяви" });
        const signed = page.getByText("Документ підписано").first();
        await expect(statement.or(signed)).toBeVisible({ timeout: 120_000 });
        if (await statement.isVisible()) {
            await page.getByText("Заяву прочитано, підписую саме її").click();
            await page.getByRole("button", { name: "Підписати заяву" }).click();
        }

        await expect(signed).toBeVisible({ timeout: 240_000 });
        await look(page, "document-signed");
    });
});
