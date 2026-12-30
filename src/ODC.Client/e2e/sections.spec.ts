import { randomBytes } from "node:crypto";
import type { APIRequestContext, Page } from "@playwright/test";
import { accounts, callApi } from "./support/accounts";
import { choose, fullNameOf, smallPdf } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { codeFromMail } from "./support/mail";
import { expectPlace, placeOf } from "./support/places";

/**
 * A short way through each of the sections around the documents (review R11-E06): citizens' appeals, contracts, cases,
 * assignments, and signing by a person without an account.
 */

/** Who takes part in a document that is made to prepare a scenario. */
interface Participant {
    /** The identifier of an account; null for an invited person. */
    readonly userId: string | null;
    /** What is asked of them. */
    readonly role: "Approve" | "Sign";
    /** The fields of an invited person. */
    readonly invited?: Record<string, string>;
}

/** An item of a catalog of the API. */
interface CatalogItem {
    /** The identifier. */
    readonly id: string;
    /** The stable code. */
    readonly code: string;
}

/**
 * Makes a document and sends it, through the API: the form itself is the subject of `documents.spec.ts`.
 * @param request The author's browser.
 * @param title The title.
 * @param typeCode The code of the document's type.
 * @param participant Whom it waits for.
 * @returns The document's identifier.
 */
async function sendDocument(request: APIRequestContext, title: string, typeCode: string, participant: Participant): Promise<string> {
    const read = async <T>(path: string) => (await (await request.get(path)).json()) as T;
    const type = (await read<CatalogItem[]>("/api/v1/document-types")).find((item) => item.code === typeCode);
    const unit = (await read<CatalogItem[]>("/api/v1/documents/author-units"))[0];
    expect(type, `the type ${typeCode}`).toBeTruthy();
    const place = "stages[0].participants[0].";
    const created = await callApi(request, "POST", "/api/v1/documents", undefined, {
        title,
        typeId: type?.id ?? "",
        organizationUnitId: unit?.id ?? "",
        submit: "true",
        [`${place}role`]: participant.role,
        ...(participant.userId ? { [`${place}userId`]: participant.userId } : {}),
        ...Object.fromEntries(Object.entries(participant.invited ?? {}).map(([name, value]) => [`${place}${name}`, value])),
        file: { name: "document.pdf", mimeType: "application/pdf", buffer: smallPdf("Document") },
    });
    expect(created.status, JSON.stringify(created.body)).toBeLessThan(300);
    return String(created.body?.["id"]);
}

/**
 * Approves a document as the person it waits for.
 * @param request The person's browser.
 * @param id The document.
 */
async function approve(request: APIRequestContext, id: string): Promise<void> {
    const card = (await (await request.get(`/api/v1/documents/${id}`)).json()) as { submittedAt: string };
    const approved = await callApi(request, "POST", `/api/v1/documents/${id}/approval`, { submittedAt: card.submittedAt, comment: null });
    expect(approved.status, JSON.stringify(approved.body)).toBeLessThan(300);
}

/**
 * The account a page is signed in as.
 * @param page The page.
 * @returns Its identifier.
 */
async function idOf(page: Page): Promise<string> {
    const context = (await (await page.request.get("/api/v1/auth/context")).json()) as { user: { id: string } };
    return context.user.id;
}

test.describe("the sections around the documents", () => {
    const suffix = randomBytes(3).toString("hex");

    test("an appeal is registered, answered and closed", async ({ page, problems }) => {
        void problems;
        const subject = `Освітлення двору ${suffix}`;
        await signInPage(page, accounts.clerk);
        await page.goto("/appeals/new");
        await page.getByRole("textbox", { name: "Короткий зміст" }).fill(subject);
        await page.getByLabel(/ПІБ заявника/).fill(`Заявник ${suffix}`);
        await expect(page.getByText(/^Відповідь потрібно дати до/)).toBeVisible();
        await page.getByRole("button", { name: "Зареєструвати звернення" }).click();
        await expectPlace(page, /\/appeals\/[0-9a-f-]{36}$/);
        await expect(page.getByRole("heading", { level: 1, name: subject })).toBeVisible();

        await page.getByRole("button", { name: "Закрити звернення" }).click();
        const dialog = page.getByRole("dialog");
        await choose(page, "Підсумок розгляду", "Надано роз'яснення");
        await dialog.getByLabel(/Як надали відповідь/).fill("Листом");
        await dialog.getByRole("button", { name: "Закрити звернення" }).click();

        await expect(dialog).toBeHidden();
        await expect(page.getByRole("button", { name: "Закрити звернення" })).toHaveCount(0);
        await expect(page.getByText("Надано роз'яснення").first()).toBeVisible();
    });

    test("a contract with its terms stands in the register once everybody approved it, and its document goes into a case", async ({
        page,
        pageAs,
        problems,
    }) => {
        void problems;
        const title = `Договір послуг ${suffix}`;
        const deputy = await pageAs(accounts.deputy);
        await signInPage(page, accounts.clerk);
        const id = await sendDocument(page.request, title, "Contract", { userId: await idOf(deputy), role: "Approve" });
        await approve(deputy.request, id);

        await test.step("the terms are filled in and the contract is in the register", async () => {
            await page.goto(`/documents/${id}`);
            await page.getByRole("button", { name: "Заповнити умови" }).click();
            const terms = page.getByRole("dialog");
            await terms.getByLabel(/^Предмет договору/).fill("Прибирання приміщень");
            await terms.getByLabel(/^Сума/).first().fill("120000");
            await terms.getByRole("button", { name: "Зберегти умови" }).click();
            await expect(terms).toBeHidden();
            await expect(page.getByText("Прибирання приміщень").first()).toBeVisible();

            await page.goto("/contracts");
            await page.getByRole("searchbox").first().fill(title);
            await expect(page.getByRole("row", { name: new RegExp(title) })).toBeVisible();
        });

        await test.step("a case is added, takes the document and is closed", async () => {
            const heading = `Договори ${suffix}`;
            await page.goto("/case-files/new");
            await page.getByRole("textbox", { name: /^Індекс/ }).fill(`E-${suffix}`);
            await page.getByRole("textbox", { name: /^Заголовок/ }).fill(heading);
            await choose(page, /^Підрозділ/, null);
            await page.getByRole("button", { name: "Зберегти справу" }).click();
            await expectPlace(page, /\/case-files\/[0-9a-f-]{36}$/);
            const caseFile = await placeOf(page);

            await page.goto(`/documents/${id}`);
            await page.getByRole("button", { name: "Покласти до справи" }).click();
            const filing = page.getByRole("dialog");
            await filing.getByRole("searchbox").fill(suffix);
            await filing.getByRole("button", { name: new RegExp(heading) }).click();
            await filing.getByRole("button", { name: "Покласти до справи" }).click();
            await expect(filing).toBeHidden();

            await page.goto(caseFile);
            await expect(page.getByRole("row", { name: new RegExp(title) })).toBeVisible();
            await page.getByRole("button", { name: "Закрити справу" }).click();
            await page.getByRole("dialog").getByRole("button", { name: "Закрити справу" }).click();
            await expect(page.getByText("Закрита", { exact: true }).first()).toBeVisible();
        });
    });

    test("an assignment is given, reported and accepted", async ({ page, pageAs, problems }) => {
        void problems;
        const task = `Підготувати довідку ${suffix}`;
        const engineer = await pageAs(accounts.engineer);
        const deputy = await pageAs(accounts.deputy);
        await signInPage(page, accounts.director);
        const name = await fullNameOf(page, accounts.engineer);
        const id = await sendDocument(page.request, `Лист із дорученням ${suffix}`, "Order", {
            userId: await idOf(deputy),
            role: "Approve",
        });

        await page.goto(`/documents/${id}`);
        await page.getByRole("button", { name: "Дати доручення" }).click();
        const giving = page.getByRole("dialog");
        await giving.getByRole("textbox", { name: /Що потрібно зробити/ }).fill(task);
        await giving.getByRole("searchbox").fill(name);
        await giving.getByRole("button", { name: new RegExp(name) }).click();
        await giving.getByRole("button", { name: "Дати доручення" }).click();
        await expect(giving).toBeHidden();

        // The assignment opens the document to a person who is on no route.
        await engineer.goto("/documents/resolutions");
        await engineer.getByRole("row", { name: new RegExp(task) }).click();
        await expectPlace(engineer, new RegExp(`/documents/${id}`));
        await engineer.getByRole("button", { name: "Відзвітувати" }).click();
        const report = engineer.getByRole("dialog");
        await report.getByRole("textbox").first().fill("Довідку підготовлено");
        await report.getByRole("button", { name: "Надіслати звіт" }).click();
        await expect(report).toBeHidden();

        await page.reload();
        await expect(page.getByText("Довідку підготовлено")).toBeVisible();
        await page.getByRole("button", { name: "Прийняти звіт" }).click();
        await page.getByRole("dialog").getByRole("button", { name: "Прийняти звіт" }).click();
        await expect(page.getByText("Звіт прийнято").first()).toBeVisible();
    });

    test("an invited person without an account enters with the e-mailed code and must prove who they are", async ({
        page,
        browser,
        problems,
    }) => {
        void problems;
        const title = `Таємний договір ${suffix}`;
        const email = `invited.${suffix}@example.com`;
        await signInPage(page, accounts.clerk);
        const since = Date.now();
        await sendDocument(page.request, title, "Order", {
            userId: null,
            role: "Sign",
            invited: { invitedName: "Мельник Анна Петрівна", invitedEmail: email, invitedTaxNumber: "1234567899" },
        });
        const code = await codeFromMail(email, since, 60_000, /\b(ORG(?:-[0-9A-Z]{2,})+)\b/);

        const visitor = await browser.newContext();
        const visit = await visitor.newPage();
        await visit.goto("/sign");
        await expect(visit.getByRole("heading", { name: "Підписання за запрошенням" })).toBeVisible();
        await visit.getByLabel(/^Код запрошення/).fill(`${code.slice(0, -1)}${code.endsWith("0") ? "1" : "0"}`);
        await visit.getByRole("button", { name: "Продовжити" }).click();
        await expect(visit.getByLabel(/^Код запрошення/)).toHaveAttribute("aria-invalid", "true");

        await visit.getByLabel(/^Код запрошення/).fill(code);
        await visit.getByRole("button", { name: "Продовжити" }).click();
        await expect(visit.getByRole("heading", { name: "Підтвердьте особу" })).toBeVisible();
        // The code alone shows nothing of the document: neither its title nor its file.
        await expect(visit.getByText(title)).toHaveCount(0);
        expect((await visit.request.get("/api/v1/external-signing/document")).status()).toBeGreaterThanOrEqual(400);
        // Nor does it open the cabinet.
        expect((await visit.request.get("/api/v1/documents")).status()).toBe(401);
        await visitor.close();
    });
});
