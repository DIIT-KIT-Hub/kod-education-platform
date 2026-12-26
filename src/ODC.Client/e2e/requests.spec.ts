import { randomBytes } from "node:crypto";
import { accounts, callApi } from "./support/accounts";
import { choose, search } from "./support/admin-helpers";
import { expect, signInPage, test } from "./support/fixtures";
import { expectPlace, placeOf } from "./support/places";

/**
 * Requests to the support: an author submits one with a file, a handler answers and classifies it, the author sees the
 * answer and replies, and another person cannot read it.
 */
test.describe("requests", () => {
    test("a request goes from its author to a handler and back", async ({ page, pageAs, problems }) => {
        void problems;
        const suffix = randomBytes(3).toString("hex");
        const subject = `Тест звернення ${suffix}`;
        const description = `Опис звернення для перевірки наскрізного сценарію ${suffix}`;
        const answer = `Відповідь підтримки ${suffix}`;
        const reply = `Відповідь автора ${suffix}`;
        let ticketId = "";

        await test.step("the author submits a request with an attachment", async () => {
            await signInPage(page, accounts.hr);
            await page.goto("/requests/new");
            await page.getByRole("textbox", { name: /^Тема/ }).fill(subject);
            await page.getByRole("textbox", { name: /^Опис/ }).fill(description);
            await page.locator("input[type=file]").setInputFiles({
                name: `e2e-${suffix}.txt`,
                mimeType: "text/plain",
                buffer: Buffer.from(`Вкладення ${suffix}`),
            });
            await expect(page.getByText(`e2e-${suffix}.txt`)).toBeVisible();
            await page.getByRole("button", { name: "Надіслати звернення" }).click();
            await expectPlace(page, /\/requests\/[0-9a-f-]{36}$/);
            ticketId = /\/requests\/([0-9a-f-]{36})$/.exec(await placeOf(page))?.[1] ?? "";
            await expect(page.getByRole("heading", { name: subject })).toBeVisible();
            await expect(page.getByText(description)).toBeVisible();
            await expect(page.getByText(`e2e-${suffix}.txt`)).toBeVisible();
        });

        await test.step("it shows in the author's own requests", async () => {
            await page.goto("/requests");
            await search(page, "Номер або тема", suffix);
            await expect(page.getByRole("link", { name: new RegExp(subject) })).toBeVisible();
        });

        const admin = await pageAs(accounts.admin);

        await test.step("the handler finds it, answers and classifies it", async () => {
            await admin.goto("/admin/requests");
            await search(admin, "Номер, тема або автор", suffix);
            await admin.getByRole("link", { name: new RegExp(subject) }).click();
            await expect(admin.getByRole("heading", { name: subject })).toBeVisible();

            await admin.getByLabel("Повідомлення", { exact: true }).fill(answer);
            await admin.getByRole("button", { name: "Надіслати", exact: true }).click();
            await expect(admin.getByText(answer)).toBeVisible();
            // The first answer of a handler takes the request into work and assigns it to them.
            await expect(admin.getByText("У роботі").first()).toBeVisible();

            await choose(admin, "Пріоритет", "Високий");
            await expect(admin.getByRole("combobox", { name: "Пріоритет", exact: true })).toContainText("Високий");
            await choose(admin, "Виконавець", "Не призначено");
            await expect(admin.getByRole("button", { name: "Взяти собі" })).toBeVisible();
            await admin.getByRole("button", { name: "Взяти собі" }).click();
            await expect(admin.getByRole("button", { name: "Взяти собі" })).toBeHidden();
            await choose(admin, "Статус", "Очікує відповіді автора");
            await expect(admin.getByText(/Статус змінено на «Очікує відповіді автора»/)).toBeVisible();
        });

        await test.step("the author sees the answer, the state and the notifications", async () => {
            await page.goto(`/requests/${ticketId}`);
            await expect(page.getByText(answer)).toBeVisible();
            await expect(page.getByText(/Статус змінено на «Очікує відповіді автора»/)).toBeVisible();
            await expect(page.getByText("Підтримка").first()).toBeVisible();

            await page.goto("/notifications");
            await expect(page.getByText("Нова відповідь у зверненні до підтримки").first()).toBeVisible();
        });

        await test.step("the author answers and the request returns to work", async () => {
            await page.goto(`/requests/${ticketId}`);
            await page.getByLabel("Повідомлення", { exact: true }).fill(reply);
            await page.getByRole("button", { name: "Надіслати", exact: true }).click();
            await expect(page.getByText(reply)).toBeVisible();
            await expect(page.getByText(/Статус змінено на «У роботі»/).first()).toBeVisible();
            await admin.reload();
            await expect(admin.getByText(reply)).toBeVisible();
        });

        await test.step("a person who is not the author or a handler cannot read it", async () => {
            const outsider = await pageAs(accounts.external);
            const answered = await callApi(outsider.request, "GET", `/api/v1/tickets/${ticketId}`);
            expect([403, 404]).toContain(answered.status);
            await outsider.goto(`/requests/${ticketId}`);
            await expect(outsider.getByText(description)).toHaveCount(0);
            await expect(outsider.getByText(answer)).toHaveCount(0);
        });
    });
});
