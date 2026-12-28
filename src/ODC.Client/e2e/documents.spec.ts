import { randomBytes } from "node:crypto";
import type { Page } from "@playwright/test";
import { accounts, callApi } from "./support/accounts";
import { choose, createDocument, fullNameOf } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { cutOffPdf, damagedPdf, readingField, readingPages, readingPdf, twoSumsPdf, unseenPdf } from "./support/pdf";
import { expectPlace, placeOf } from "./support/places";

/**
 * Reads the PDF of {@link readingPdf} in the open viewer: what is drawn, the pages, the zoom, by mouse and keyboard.
 * @param page The page.
 * @param name The name of the file.
 * @param mark The text on every page of the file.
 */
async function readInViewer(page: Page, name: string, mark: string): Promise<void> {
    const viewer = page.getByRole("dialog", { name });
    const pages = viewer.getByRole("region", { name: `Сторінки файлу ${name}` });
    const number = viewer.getByRole("textbox", { name: "Номер сторінки" });
    const first = viewer.getByRole("group", { name: `Сторінка 1 з ${readingPages}`, exact: true });
    await expect(first.getByText(`Page 1 of ${readingPages}`)).toBeVisible();
    await expect(first.getByText(mark)).toBeVisible();
    // The script of the file does not run (an alert would fail the test), and the person is told that there is one.
    await expect(viewer.getByText("У файлі є сценарії. Кабінет їх не виконує", { exact: false })).toBeVisible();

    // The value of the field that has no appearance of its own is drawn: there is ink where the field is.
    const ink = await first.locator("canvas").evaluate((canvas: HTMLCanvasElement, field) => {
        const scale = canvas.width / field.pageWidth;
        const context = canvas.getContext("2d");
        if (!context) {
            return 0;
        }

        const { data } = context.getImageData(
            Math.round(field.left * scale),
            Math.round(field.top * scale),
            Math.round(field.width * scale),
            Math.round(field.height * scale),
        );
        return data.reduce((dark, value, index) => (index % 4 === 0 && value < 100 ? dark + 1 : dark), 0);
    }, readingField);
    expect(ink).toBeGreaterThan(100);
    await expect(viewer.getByRole("alert")).toBeHidden();

    // The keyboard starts on the pages and scrolls them.
    await expect(pages).toBeFocused();
    await page.keyboard.press("End");
    await expect(number).toHaveValue(String(readingPages));
    const last = viewer.getByRole("group", { name: `Сторінка ${readingPages} з ${readingPages}` });
    await expect(last.getByText(`Page ${readingPages} of ${readingPages}`)).toBeVisible();
    // The pages far from the window hold no picture.
    await expect(first.locator("canvas")).toHaveCount(0);

    await viewer.getByRole("button", { name: "Попередня сторінка" }).click();
    await expect(number).toHaveValue(String(readingPages - 1));
    await number.fill("5");
    await number.press("Enter");
    await expect(
        viewer.getByRole("group", { name: `Сторінка 5 з ${readingPages}` }).getByText(`Page 5 of ${readingPages}`),
    ).toBeInViewport();

    const width = async () => (await viewer.getByRole("group", { name: `Сторінка 5 з ${readingPages}` }).boundingBox())?.width ?? 0;
    const fitted = await width();
    await viewer.getByRole("button", { name: "Збільшити" }).click();
    await expect(viewer.getByText("125%")).toBeVisible();
    await expect.poll(async () => (await width()) / fitted).toBeCloseTo(1.25, 1);
    await expect(number).toHaveValue("5");
    await viewer.getByRole("button", { name: "Зменшити" }).click();
}

/**
 * The documents of the people of the demo organization: the whole life of one document through the pages, then drafts.
 */
test.describe.serial("documents", () => {
    const suffix = randomBytes(3).toString("hex");
    const title = `E2E Наказ ${suffix}`;
    const mark = `Order ${suffix}`;
    const content = readingPdf(mark);
    let cardUrl = "";

    test("the clerk creates a document, sends it to signing and sees the route", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.clerk);
        const names = await createDocument(page, {
            title,
            signers: [accounts.director, accounts.headFin],
            submit: true,
            parallel: true,
            content,
        });
        cardUrl = await placeOf(page);

        await expect(page.getByRole("heading", { name: title })).toBeVisible();
        await expect(page.getByText("На розгляді").first()).toBeVisible();
        const route = page.getByRole("heading", { name: "Маршрут документа" }).locator("xpath=ancestor::section[1] | ancestor::div[1]");
        await expect(route.first()).toBeVisible();
        for (const name of names) {
            await expect(page.getByText(name).first()).toBeVisible();
        }

        await expect(page.getByText(/у будь-якому порядку/).first()).toBeVisible();
        await expect(page.getByText(/Очікується підпис/)).toHaveCount(2);
        // The author is not a signer: no signing buttons, but the file is the registered one.
        await expect(page.getByRole("button", { name: "Підписати" })).toHaveCount(0);
        await expect(page.getByText(`${title}.pdf`).first()).toBeVisible();
    });

    test("the director finds it awaiting their signature, downloads the file and opens the signing window", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.director);

        // The home page lists it among the documents awaiting the signature.
        await expect(page.getByText(title).first()).toBeVisible();

        await page.goto("/documents?scope=AwaitingMe");
        await page.getByRole("searchbox").or(page.getByPlaceholder("Назва або номер")).first().fill(title);
        const row = page.getByRole("row", { name: new RegExp(title) });
        await expect(row).toBeVisible();
        // The row says what it asks of the person and opens by a press anywhere in it.
        await expect(row.getByText("Ваш підпис")).toBeVisible();
        await expect(row.getByRole("link")).toHaveCount(1);
        await row.getByText("Ваш підпис").click();
        await expectPlace(page, cardUrl);
        await expect(page.getByText("Документ очікує Вашого підпису")).toBeVisible();

        const [download] = await Promise.all([
            page.waitForEvent("download"),
            page.getByRole("link", { name: "Завантажити" }).first().click(),
        ]);
        expect(download.suggestedFilename()).toBe(`${title}.pdf`);
        const path = await download.path();
        const { statSync } = await import("node:fs");
        expect(statSync(path).size).toBe(content.length);

        // The signing window is one step: the integrity of the file, the key, and folded the signature the author chose for
        // the route (no format to choose, only the «Алгоритм підпису»); no key is available, so it is closed.
        await page.getByRole("button", { name: "Підписати" }).click();
        const dialog = page.getByRole("dialog", { name: "Підписання документа" });
        await expect(dialog).toBeVisible();
        await expect(dialog.getByText("Цілісність підтверджено")).toBeVisible();
        await expect(dialog.getByRole("button", { name: "Далі" })).toHaveCount(0);
        await expect(dialog.getByRole("button", { name: "Підписати" })).toBeDisabled();
        await dialog.getByText("Параметри підпису", { exact: true }).click();
        await expect(dialog.getByText("Параметри підпису задав автор маршруту", { exact: false })).toBeVisible();
        await expect(dialog.getByText("PAdES", { exact: true })).toBeVisible();
        await expect(dialog.getByText("PAdES-B-LT", { exact: true })).toBeVisible();
        await expect(dialog.getByRole("radiogroup", { name: "Оберіть, у якому форматі підписати документ" })).toHaveCount(0);
        await expect(dialog.getByRole("combobox", { name: "Алгоритм підпису" })).toHaveText("ДСТУ 4145 з ДСТУ 7564");
        await dialog.getByRole("button", { name: "Закрити" }).first().click();
        await expect(dialog).toBeHidden();
        await expect(page.getByText("Документ очікує Вашого підпису")).toBeVisible();
    });

    test("the director reads the PDF in the cabinet, on the card and in the signing window", async ({ page, problems }) => {
        void problems;
        const alerts: string[] = [];
        page.on("dialog", (alert) => {
            alerts.push(alert.message());
            void alert.dismiss();
        });
        await signInPage(page, accounts.director);
        await page.goto(cardUrl);
        const worker = page.waitForResponse((response) => response.url().endsWith("/pdf.worker.min.js"));
        await page.getByRole("button", { name: "Переглянути" }).click();
        await readInViewer(page, `${title}.pdf`, mark);
        // The code that parses the file reaches nothing: its own policy, set by the server.
        expect((await worker).headers()["content-security-policy"]).toContain("default-src 'none'");
        await page.keyboard.press("Escape");
        await expect(page.getByRole("dialog", { name: `${title}.pdf` })).toBeHidden();
        await expect(page.getByRole("button", { name: "Переглянути" })).toBeFocused();

        // The signing window shows the bytes it checked, without another download.
        await page.getByRole("button", { name: "Підписати" }).click();
        const signing = page.getByRole("dialog", { name: "Підписання документа" });
        await expect(signing.getByText("Цілісність підтверджено")).toBeVisible();
        const downloads: string[] = [];
        page.on("request", (request) => {
            if (request.url().endsWith("/file")) {
                downloads.push(request.url());
            }
        });
        await signing.getByRole("button", { name: "Переглянути" }).click();
        await readInViewer(page, `${title}.pdf`, mark);
        expect(downloads).toEqual([]);
        // Escape closes the file only: the signing window and its turn stay.
        await page.keyboard.press("Escape");
        await expect(page.getByRole("dialog", { name: `${title}.pdf` })).toBeHidden();
        await expect(signing).toBeVisible();
        expect(alerts).toEqual([]);
    });

    test("the viewer fits every screen from 320 to 1920 pixels", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.director);
        for (const [width, height] of [
            [320, 568],
            [320, 640],
            [768, 1024],
            [1366, 650],
            [1920, 1080],
        ] as const) {
            await test.step(`${width} × ${height}`, async () => {
                await page.setViewportSize({ width, height });
                await page.goto(cardUrl);
                await page.getByRole("button", { name: "Переглянути" }).click();
                const viewer = page.getByRole("dialog", { name: `${title}.pdf` });
                await expect(viewer.getByText(`Page 1 of ${readingPages}`)).toBeVisible();

                // Everything is inside the window, and at 100 % the page needs no sideways scrolling.
                for (const name of ["Попередня сторінка", "Наступна сторінка", "Зменшити", "Збільшити", "Закрити"]) {
                    await expect(viewer.getByRole("button", { name })).toBeInViewport({ ratio: 1 });
                }

                await expect(viewer.getByRole("link", { name: "Завантажити" })).toBeInViewport({ ratio: 1 });
                const pages = viewer.getByRole("region", { name: /^Сторінки файлу/ });
                await expect(pages).toBeInViewport({ ratio: 0.99 });
                const [overflow, room] = await pages.evaluate((element) => [
                    element.scrollWidth - element.clientWidth,
                    element.clientHeight,
                ]);
                expect(overflow).toBeLessThanOrEqual(0);
                expect(room).toBeGreaterThan(height / 3);
                const aside = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
                expect(aside).toBeLessThanOrEqual(0);
            });
        }
    });

    test("the viewer says which page of a damaged file it does not show whole", async ({ page, problems }) => {
        void problems;
        const damaged = `E2E Скан ${suffix}`;
        await signInPage(page, accounts.clerk);
        await createDocument(page, { title: damaged, signers: [accounts.director], submit: false, parallel: false, content: damagedPdf() });
        await page.getByRole("button", { name: "Переглянути" }).click();
        const viewer = page.getByRole("dialog", { name: `${damaged}.pdf` });
        await expect(viewer.getByText("Whole page")).toBeVisible();

        // The scan is missing, the text beside it is there, and nobody takes the page for a whole one.
        await viewer.getByRole("button", { name: "Наступна сторінка" }).click();
        await expect(viewer.getByRole("alert")).toContainText("Сторінки: 2. Перед підписанням завантажте файл");
        await expect(viewer.getByText("Beside the scan")).toBeVisible();
        await viewer.getByRole("button", { name: "Наступна сторінка" }).click();
        await expect(viewer.getByText("Last page")).toBeVisible();
        await expect(viewer.getByRole("alert")).toContainText("Сторінки: 2.");
    });

    test("the viewer names the pages an error cuts off, and an enormous image closes nothing", async ({ page, problems }) => {
        void problems;
        const cut = `E2E Обірваний ${suffix}`;
        await signInPage(page, accounts.clerk);
        await createDocument(page, { title: cut, signers: [accounts.director], submit: false, parallel: false, content: cutOffPdf() });
        await page.getByRole("button", { name: "Переглянути" }).click();
        const viewer = page.getByRole("dialog", { name: `${cut}.pdf` });
        await expect(viewer.getByText("Whole page")).toBeVisible();

        // What stands after the error is shown too, by the tolerant reading.
        const next = viewer.getByRole("button", { name: "Наступна сторінка" });
        await next.click();
        await expect(viewer.getByText("Penalty 900")).toBeVisible();
        await next.click();
        await next.click();
        await expect(viewer.getByText("Beside the image")).toBeVisible();
        // The first page is whole, so it is not among them.
        await expect(viewer.getByRole("alert")).toContainText("Сторінки: 2–4.");
    });

    test("the viewer tells of what a file holds and the screen does not show", async ({ page, problems }) => {
        void problems;
        const unseen = `E2E Приховане ${suffix}`;
        await signInPage(page, accounts.clerk);
        await createDocument(page, { title: unseen, signers: [accounts.director], submit: false, parallel: false, content: unseenPdf() });
        await page.getByRole("button", { name: "Переглянути" }).click();
        const viewer = page.getByRole("dialog", { name: `${unseen}.pdf` });
        await expect(viewer.getByText("Signed in Kyiv")).toBeVisible();
        await expect(viewer.getByText("Pay 100 UAH")).toBeVisible();

        await expect(viewer.getByText("У файлі є вимкнені шари.", { exact: false })).toBeVisible();
        await expect(viewer.getByText("Частину вмісту файлу видно лише на папері", { exact: false })).toBeVisible();
        await expect(viewer.getByText("У цей файл вкладено інші файли.", { exact: false })).toBeVisible();
        // A screen reader is not given the line nobody sees, and the page is whole as it is.
        await expect(viewer.getByText("Penalty 900")).toHaveCount(0);
        await expect(viewer.getByRole("alert")).toBeHidden();
    });

    test("the viewer warns of a file that other programs show with another sum, and not of its control", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.clerk);
        for (const [name, damaged, shown] of [
            ["Дві суми", true, "Pay 100 UAH"],
            ["Одна сума", false, "Pay 900 UAH"],
        ] as const) {
            await test.step(name, async () => {
                const sums = `E2E ${name} ${suffix}`;
                await createDocument(page, {
                    title: sums,
                    signers: [accounts.director],
                    submit: false,
                    parallel: false,
                    content: twoSumsPdf(damaged),
                });
                await page.getByRole("button", { name: "Переглянути" }).click();
                const viewer = page.getByRole("dialog", { name: `${sums}.pdf` });
                await expect(viewer.getByText(shown)).toBeVisible();

                const warning = viewer.getByRole("alert");
                await (damaged ? expect(warning).toContainText("інші програми можуть показати його інакше") : expect(warning).toBeHidden());
            });
        }
    });

    test("the head of finance rejects it with a reason and the clerk sees it", async ({ page, pageAs, problems }) => {
        void problems;
        await signInPage(page, accounts.headFin);
        await page.goto(cardUrl);
        await page.getByRole("button", { name: "Відмовити" }).click();
        const dialog = page.getByRole("dialog", { name: "Відмовити в підписанні?" });
        // A reason is required.
        await dialog.getByRole("button", { name: "Відмовити" }).click();
        await expect(dialog.getByText("Вкажіть причину відмови.")).toBeVisible();
        const reason = `Не відповідає бюджету ${suffix}`;
        await dialog.getByLabel("Причина").fill(reason);
        await dialog.getByRole("button", { name: "Відмовити" }).click();
        await expect(page.getByText("Документ відхилено").first()).toBeVisible();
        await expect(page.getByText("Відхилено").first()).toBeVisible();
        await expect(page.getByText(reason)).toBeVisible();

        const clerk = await pageAs(accounts.clerk);
        await clerk.goto(cardUrl);
        await expect(clerk.getByText("Документ відхилено").first()).toBeVisible();
        await expect(clerk.getByText(reason)).toBeVisible();
        // The route names the role first: «Підписує · Відмова · <when>».
        await expect(clerk.getByText(/Підписує · Відмова · /).first()).toBeVisible();

        // The notification of the rejection.
        await clerk
            .getByRole("button", { name: /^Сповіщення/ })
            .first()
            .click();
        await expect(
            clerk
                .getByRole("dialog", { name: "Сповіщення" })
                .or(clerk.locator("[popover]:popover-open"))
                .getByText(/Документ відхилено/)
                .first(),
        ).toBeVisible();
    });

    test("a route is saved from a document, chosen in another one, undone, changed and deleted", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.clerk);
        const route = `E2E Маршрут ${suffix}`;
        await page.goto("/documents/new");
        const names: string[] = [];
        for (const email of [accounts.director, accounts.engineer]) {
            const name = await fullNameOf(page, email);
            names.push(name);
            await page.getByPlaceholder("Прізвище або пошта").fill(email);
            await page.getByRole("button", { name: new RegExp(name) }).click();
        }

        await page.getByRole("button", { name: "Зберегти як маршрут" }).click();
        const saving = page.getByRole("dialog", { name: "Зберегти маршрут?" });
        await expect(saving.getByLabel(/^Назва маршруту/)).toBeFocused();
        await saving.getByLabel(/^Назва маршруту/).fill(route);
        await saving.getByLabel(/^Назва маршруту/).press("Enter");
        await expect(page.getByText("Маршрут збережено")).toBeVisible();
        await expect(page.getByRole("group", { name: "Обраний маршрут" })).toContainText(route);

        // The page of the routes starts a document with it; the clerk keeps the base ones too, so their own have a tab.
        page.once("dialog", (leaving) => void leaving.accept());
        await page.goto("/documents/routes");
        await page.getByRole("link", { name: /^Мої \(/ }).click();
        await page.getByPlaceholder("Назва або прізвище").fill(suffix);
        const card = page.getByRole("row").filter({ hasText: route });
        // Two participants, then two stages.
        await expect(card.getByRole("cell", { name: "2", exact: true })).toHaveCount(2);
        await card.getByRole("link", { name: "Створити документ" }).click();
        await expect(page.getByRole("heading", { name: "Новий документ" })).toBeVisible();
        for (const name of names) {
            await expect(page.getByText(name, { exact: true })).toBeVisible();
        }

        // Chosen by hand in an empty form, then undone.
        // By way of the list: the same address again is a reload, which keeps the route the page was opened with.
        await page.goto("/documents");
        await page.goto("/documents/new");
        const quick = page.getByRole("region", { name: "Збережені маршрути" });
        await quick.getByRole("button", { name: new RegExp(route) }).click();
        const line = page.getByRole("group", { name: "Обраний маршрут" });
        await expect(line).toBeFocused();
        await expect(page.getByRole("button", { name: "Прибрати", exact: true })).toHaveCount(2);
        await line.getByRole("button", { name: "Скасувати вибір" }).click();
        await expect(page.getByRole("button", { name: "Прибрати", exact: true })).toHaveCount(0);

        // Another order, written back into the saved route.
        await quick.getByRole("button", { name: new RegExp(route) }).click();
        await page.getByRole("button", { name: "Перемістити етап 1 нижче" }).click();
        await expect(line).toContainText("Змінено в цьому документі");
        await line.getByRole("button", { name: "Оновити маршрут" }).click();
        await expect(page.getByText("Маршрут оновлено")).toBeVisible();
        await expect(line).toContainText("Збережений маршрут");

        page.once("dialog", (leaving) => void leaving.accept());
        await page.goto("/documents/routes");
        await page.getByRole("link", { name: /^Мої \(/ }).click();
        await page.getByPlaceholder("Назва або прізвище").fill(suffix);
        await card.getByRole("button", { name: "Видалити" }).click();
        await page.getByRole("dialog", { name: "Видалити маршрут?" }).getByRole("button", { name: "Видалити маршрут" }).click();
        await expect(page.getByText("Маршрут видалено")).toBeVisible();
        await expect(card).toHaveCount(0);
    });

    test("a draft is edited and deleted by its author; the list finds it by title and filters", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.clerk);
        const draft = `E2E Чернетка ${suffix}`;
        await createDocument(page, { title: draft, signers: [accounts.engineer], submit: false });
        const draftUrl = await placeOf(page);
        await expect(page.getByText("Чернетка").first()).toBeVisible();

        // Edit: another title and one more signer.
        await page.getByRole("link", { name: "Редагувати" }).click();
        await expect(page.getByRole("heading", { name: "Редагування документа" })).toBeVisible();
        const renamed = `${draft} (змінено)`;
        await page.getByLabel(/^Назва/).fill(renamed);
        const name = await fullNameOf(page, accounts.deputy);
        await page.getByPlaceholder("Прізвище або пошта").fill(accounts.deputy);
        await page.getByRole("button", { name: new RegExp(name) }).click();
        await page.getByRole("button", { name: "Зберегти зміни" }).click();
        await expectPlace(page, draftUrl);
        await expect(page.getByRole("heading", { name: renamed })).toBeVisible();
        await expect(page.getByText(name).first()).toBeVisible();

        // The registry: search by title, the status and kind filters.
        await page.goto("/documents?scope=Authored");
        await page.getByPlaceholder("Назва або номер").fill(suffix);
        await expect(page.getByRole("link", { name: renamed })).toBeVisible();
        await expect(page.getByRole("link", { name: title })).toBeVisible();
        await choose(page, "Статус", "Чернетка");
        await expect(page.getByRole("link", { name: renamed })).toBeVisible();
        await expect(page.getByRole("link", { name: title })).toHaveCount(0);
        await choose(page, "Статус", "Відхилено");
        await expect(page.getByRole("link", { name: title })).toBeVisible();
        await expect(page.getByRole("link", { name: renamed })).toHaveCount(0);
        await choose(page, "Статус", "Усі статуси");
        await choose(page, "Вид документа", "Договір");
        await expect(page.getByText("Документів не знайдено")).toBeVisible();
        // The empty list offers the way out of its filters.
        await page.getByRole("button", { name: "Скинути фільтри" }).click();
        await expect(page.getByLabel("Вид документа").first()).toContainText("Усі види");
        await expect(page.getByPlaceholder("Назва або номер")).toHaveValue("");

        // Delete from the card.
        await page.goto(draftUrl);
        await page.getByRole("button", { name: "Видалити" }).click();
        await page.getByRole("dialog", { name: "Видалити документ?" }).getByRole("button", { name: "Видалити" }).click();
        await expect(page.getByText("Документ видалено")).toBeVisible();
        await expect(page).toHaveURL(/\/documents$/);
        const gone = await callApi(page.request, "GET", `/api/v1${draftUrl}`);
        expect(gone.status).toBe(404);
    });

    // A draft may have no signers: the client then sends no signer list at all.
    test("a draft without signers can be saved", async ({ page }) => {
        await signInPage(page, accounts.clerk);
        await createDocument(page, { title: `E2E Без підписантів ${suffix}`, signers: [], submit: false });
    });
});
