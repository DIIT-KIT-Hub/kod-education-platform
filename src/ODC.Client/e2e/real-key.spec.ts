import { readFileSync } from "node:fs";
import type { Locator, Page } from "@playwright/test";
import { accounts, callApi } from "./support/accounts";
import { choose, createDocument, smallPdf } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { codeFromMail } from "./support/mail";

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

/**
 * Signs the document whose card is open, as the account it waits for.
 * @param page The page with the card.
 */
async function signOnCard(page: Page): Promise<void> {
    await page.getByRole("button", { name: "Підписати", exact: true }).click();
    const dialog = page.getByRole("dialog", { name: "Підписання документа" });
    await expect(dialog.getByText("Цілісність підтверджено")).toBeVisible();
    await readKey(dialog);
    await dialog.getByRole("button", { name: "Підписати", exact: true }).click();
    // The statement about the taxpayer number is signed once per account: a later run finds the number confirmed.
    const statement = page.getByRole("region", { name: "Текст заяви" });
    const signed = page.getByText("Документ підписано").first();
    await expect(statement.or(signed)).toBeVisible({ timeout: 120_000 });
    if (await statement.isVisible()) {
        await page.getByText("Заяву прочитано, підписую саме її").click();
        await page.getByRole("button", { name: "Підписати заяву" }).click();
    }

    await expect(signed).toBeVisible({ timeout: 240_000 });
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

    for (const [name, format] of [
        ["inside the PDF", undefined],
        ["in a CMS file", "CAdES. Дані та підпис зберігаються в CMS-файлі (*.p7s)"],
        ["in a container", "ASiC-E. Дані та підпис зберігаються в архіві (розширений формат)"],
    ] as const) {
        test(`a signer confirms the taxpayer number and signs a document ${name}`, async ({ page, problems }) => {
            void problems;
            await signInPage(page, accounts.admin);
            const saved = await callApi(page.request, "PUT", "/api/v1/profile/tax-number", { taxNumber: key.taxNumber });
            expect(saved.status, JSON.stringify(saved.body).replace(/\d{10}/g, "##########")).toBe(204);

            const title = `Справжній підпис ${Date.now()}`;
            await createDocument(page, { title, signers: [accounts.admin], submit: true, format });
            // The editor leaves the author on the card of the new document.
            await signOnCard(page);
            await look(page, `document-signed-${name.replaceAll(" ", "-")}`);
        });
    }

    test("the cabinet keeps a copy of a signed file only after it verified the signature itself", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.admin);
        const saved = await callApi(page.request, "PUT", "/api/v1/profile/tax-number", { taxNumber: key.taxNumber });
        expect(saved.status, JSON.stringify(saved.body).replace(/\d{10}/g, "##########")).toBe(204);
        const name = `copy-${Date.now()}.txt`;
        await page.goto("/signing");
        await page
            .locator('input[type="file"]')
            .first()
            .setInputFiles({ name, mimeType: "text/plain", buffer: Buffer.from("Файл, копію якого зберігає кабінет.\n", "utf8") });
        await expect(page.getByText(name).first()).toBeVisible();
        const copy = page.getByRole("checkbox", { name: /Зберегти копію/ });
        for (let step = 0; step < 2 && !(await copy.isVisible()); step++) {
            await page.getByRole("button", { name: "Далі" }).click();
        }

        await copy.check();
        if (await page.getByRole("button", { name: "Далі" }).isVisible()) {
            await page.getByRole("button", { name: "Далі" }).click();
        }

        await readKey(page);
        await page.getByRole("button", { name: "Підписати", exact: true }).click();
        const statement = page.getByRole("region", { name: "Текст заяви" });
        const signed = page.getByText("Файл підписано").first();
        await expect(statement.or(signed)).toBeVisible({ timeout: 180_000 });
        if (await statement.isVisible()) {
            await page.getByText("Заяву прочитано, підписую саме її").click();
            await page.getByRole("button", { name: "Підписати заяву" }).click();
        }

        await expect(signed).toBeVisible({ timeout: 180_000 });
        await look(page, "copy-kept");
        await page.goto("/signing");
        await expect(page.getByRole("table", { name: "Мої підписані файли" }).getByText(name)).toBeVisible();
    });

    // The second signature of a chain: the account signs first, then a person without an account adds theirs to the
    // signed version. One key serves both, since a person is told from another by the taxpayer number alone; a CMS file
    // takes no second signature of the same key, which only a second person's key could show.
    for (const [name, format] of [
        ["a PDF", "PAdES"],
        ["a CMS file", "CAdES"],
        ["a container", "AsicE"],
    ] as const) {
        test(`an invited person signs ${name} after the first signer`, async ({ page, browser, problems }) => {
            void problems;
            await signInPage(page, accounts.admin);
            const saved = await callApi(page.request, "PUT", "/api/v1/profile/tax-number", { taxNumber: key.taxNumber });
            expect(saved.status, JSON.stringify(saved.body).replace(/\d{10}/g, "##########")).toBe(204);
            const read = async <T>(path: string) => (await (await page.request.get(path)).json()) as T;
            const context = await read<{ user: { id: string } }>("/api/v1/auth/context");
            const type = (await read<{ id: string; name: string }[]>("/api/v1/document-types")).find((item) => item.name === "Наказ");
            const unit = (await read<{ id: string }[]>("/api/v1/documents/author-units"))[0];
            const since = Date.now();
            const email = `invited.${since}@example.com`;
            const created = await callApi(page.request, "POST", "/api/v1/documents", undefined, {
                title: `Два підписи ${since}`,
                typeId: type?.id ?? "",
                organizationUnitId: unit?.id ?? "",
                submit: "true",
                signatureFormat: format,
                "stages[0].participants[0].role": "Sign",
                "stages[0].participants[0].userId": context.user.id,
                "stages[1].participants[0].role": "Sign",
                "stages[1].participants[0].invitedName": "Запрошений підписант",
                "stages[1].participants[0].invitedEmail": email,
                "stages[1].participants[0].invitedTaxNumber": key.taxNumber ?? "",
                file: { name: "document.pdf", mimeType: "application/pdf", buffer: smallPdf("Two signatures") },
            });
            expect(created.status, JSON.stringify(created.body).replace(/\d{10}/g, "##########")).toBeLessThan(300);

            await page.goto(`/documents/${String(created.body?.["id"])}`);
            await signOnCard(page);
            await look(page, `chain-first-${format}`);

            // The invitation goes out when the person's stage opens.
            const code = await codeFromMail(email, since, 120_000, /\b(ORG(?:-[0-9A-Z]{2,})+)\b/);
            const visitor = await browser.newContext();
            const visit = await visitor.newPage();
            await visit.goto("/sign");
            await visit.getByLabel(/^Код запрошення/).fill(code);
            await visit.getByRole("button", { name: "Продовжити" }).click();
            await expect(visit.getByRole("heading", { name: "Підтвердьте особу" })).toBeVisible();
            await readKey(visit);
            await visit.getByRole("button", { name: "Підтвердити особу" }).click();
            await expect(visit.getByRole("region", { name: "Текст заяви" })).toBeVisible({ timeout: 60_000 });
            await visit.getByText("Заяву прочитано, підписую саме її").click();
            await visit.getByRole("button", { name: "Підписати заяву" }).click();
            await expect(visit.getByRole("heading", { name: "Документ на підпис" })).toBeVisible({ timeout: 120_000 });
            await expect(visit.getByText("Уже підписали")).toBeVisible();
            await visit.getByRole("button", { name: "Підписати документ" }).click();
            if (format === "CAdES") {
                // The library adds no second signature of one key to a CMS file, and the person is told so in plain words.
                await expect(visit.getByText(/^Цим ключем документ уже підписано/).first()).toBeVisible({ timeout: 60_000 });
                await visitor.close();
                return;
            }

            await expect(visit.getByRole("heading", { name: "Документ підписано" })).toBeVisible({ timeout: 240_000 });
            await look(visit, `chain-second-${format}`);
            await visitor.close();

            await page.reload();
            await expect(page.getByText("Підписано").first()).toBeVisible();
            await look(page, `chain-card-${format}`);
        });
    }
});
