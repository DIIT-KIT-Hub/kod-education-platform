import { randomBytes } from "node:crypto";
import type { Locator, Page } from "@playwright/test";
import { accounts, squarePng } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";
import { expectPlace, placeOf } from "./support/places";

/**
 * Finds an article in the news list by its title (through the search box) and opens it.
 * @param page The page of a signed-in reader.
 * @param title The article's title.
 */
async function openFromList(page: Page, title: string): Promise<void> {
    await page.goto("/news");
    await page.getByPlaceholder("Пошук у новинах").fill(title);
    await page
        .getByRole("link", { name: new RegExp(title.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")) })
        .first()
        .click();
    await expect(page.getByRole("heading", { name: title, level: 1 })).toBeVisible();
}

/**
 * The article element of the comment with a text (the deepest one that holds the text, so a reply is not mistaken for
 * the comment it answers).
 * @param page The page.
 * @param text The comment's text.
 * @returns The locator of the comment.
 */
function commentWith(page: Page, text: string): Locator {
    return page
        .locator("article[id^='comment-']")
        .filter({ has: page.getByText(text, { exact: true }) })
        .last();
}

/**
 * Writes a comment or a reply through the form that is open and waits until it is shown.
 * @param page The page.
 * @param label The accessible name of the form's text field.
 * @param submit The name of the form's submit button.
 * @param text The text.
 */
async function send(page: Page, label: string, submit: string, text: string): Promise<void> {
    const form = page.locator("form").filter({ has: page.getByRole("textbox", { name: label }) });
    await form.getByRole("textbox", { name: label }).fill(text);
    await form.getByRole("button", { name: submit, exact: true }).click();
    await expect(page.getByText(text, { exact: true })).toBeVisible();
}

/**
 * Edits an article of the manager through its editor and saves it.
 * @param page The manager's page, at an article.
 * @param button The name of the button that saves it.
 * @param change What to do in the open editor form first.
 */
async function editAndSave(page: Page, button: string, change?: () => Promise<void>): Promise<void> {
    await page.getByRole("link", { name: "Редагувати" }).first().click();
    await expect(page.getByRole("heading", { name: "Редагування новини" })).toBeVisible();
    await change?.();
    await page.getByRole("button", { name: button, exact: true }).click();
    await expect(page).toHaveURL(/\/news\/manage$/);
}

/**
 * The life of a news article: written in the editor by an administrator of the cabinet, read in every organization,
 * discussed, changed and taken down.
 */
test.describe("news", () => {
    test("an article is written, discussed in a nested thread, edited and removed", async ({ page, pageAs, problems }) => {
        void problems;
        const suffix = randomBytes(3).toString("hex");
        const title = `Новина е2е ${suffix}`;
        const renamed = `${title} (оновлено)`;
        await signInPage(page, accounts.admin);

        await test.step("write and publish with the editor", async () => {
            await page.goto("/news/manage/new");
            await page.getByRole("textbox", { name: "Заголовок", exact: true }).fill(title);
            await page.getByLabel("Анонс").fill(`Анонс ${suffix}`);
            const editor = page.getByRole("textbox", { name: "Текст новини" });
            await editor.click();
            await page.getByRole("button", { name: "Заголовок", exact: true }).click();
            await page.keyboard.type(`Розділ ${suffix}`);
            await page.keyboard.press("Enter");
            await page.keyboard.press("Control+b");
            await page.keyboard.type("Жирний текст");
            await page.keyboard.press("Control+b");
            await page.keyboard.press("Enter");
            await page.getByRole("button", { name: "Маркований список" }).click();
            await page.keyboard.type("Перший пункт");
            await page.keyboard.press("Enter");
            await page.keyboard.type("Другий пункт");
            await page
                .locator("input[type='file']")
                .first()
                .setInputFiles({ name: "photo.png", mimeType: "image/png", buffer: squarePng(200) });
            await expect(editor.locator("img")).toHaveCount(1);
            await expect(page.getByText(/^Завантаження фото/)).toHaveCount(0);
            await page.getByRole("button", { name: "Опублікувати", exact: true }).click();
            await expect(page.getByText("Новину опубліковано")).toBeVisible();
            await expect(page).toHaveURL(/\/news\/manage$/);
            await expect(page.getByText(title).first()).toBeVisible();
        });

        await test.step("it shows in the list and opens by its address", async () => {
            await openFromList(page, title);
            await expectPlace(page, /\/news\/[^/]+$/);
            await expect(page).toHaveURL(/\/news$/);
            const body = page.locator("main");
            await expect(body.getByRole("heading", { name: `Розділ ${suffix}`, level: 2 })).toBeVisible();
            await expect(body.locator("strong", { hasText: "Жирний текст" })).toBeVisible();
            await expect(body.getByRole("listitem").filter({ hasText: "Другий пункт" })).toBeVisible();
            const image = body.locator("img[src*='/media/']").first();
            await expect(image).toBeVisible();
            await expect.poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBeGreaterThan(0);
        });
        const address = await placeOf(page);

        await test.step("a person of another organization reads it in their own", async () => {
            const other = await pageAs(accounts.fund);
            await openFromList(other, title);
            await expectPlace(other, /\/news\/[^/]+$/);
        });

        const reader = await pageAs(accounts.headDev);
        const first = `Перший коментар ${suffix}`;
        const answer = `Відповідь автора ${suffix}`;
        const nested = `Відповідь на відповідь ${suffix}`;
        const second = `Друга гілка ${suffix}`;
        let answerId = "";

        await test.step("a reader comments, the author answers, the reader replies to the answer", async () => {
            await reader.goto(address);
            await expect(reader.getByRole("heading", { name: title, level: 1 })).toBeVisible();
            await send(reader, "Новий коментар", "Надіслати", first);

            await page.reload();
            await commentWith(page, first).getByRole("button", { name: "Відповісти", exact: true }).first().click();
            await send(page, "Відповідь на коментар", "Відповісти", answer);
            answerId = ((await commentWith(page, answer).getAttribute("id")) ?? "").replace("comment-", "");
            expect(answerId).not.toBe("");

            await reader.reload();
            await commentWith(reader, answer).getByRole("button", { name: "Відповісти", exact: true }).first().click();
            await send(reader, "Відповідь на коментар", "Відповісти", nested);

            // The nesting is real: the answer sits inside the comment it answers, the last reply inside the answer.
            await expect(commentWith(reader, first).locator("article", { hasText: answer }).first()).toBeVisible();
            await expect(reader.locator(`#comment-${answerId}`).locator("article", { hasText: nested })).toHaveCount(1);
            await expect(commentWith(reader, nested)).toContainText("відповідь на коментар");
        });

        await test.step("a link to a reply scrolls to it", async () => {
            await send(reader, "Новий коментар", "Надіслати", second);
            await reader.goto(`${address}#comment-${answerId}`);
            const target = reader.locator(`#comment-${answerId}`);
            await expect(target).toBeVisible();
            await expect
                .poll(async () => {
                    const box = await target.boundingBox();
                    const height = reader.viewportSize()?.height ?? 0;
                    return box !== null && box.y >= 0 && box.y < height;
                })
                .toBe(true);
        });

        await test.step("a reaction counts and the threads are sorted", async () => {
            await reader.getByRole("button", { name: "Поставити реакцію" }).first().click();
            const option = reader.getByRole("menuitemradio").first();
            const name = (await option.getAttribute("aria-label")) ?? "";
            await option.click();
            await expect(reader.getByRole("button", { name: new RegExp(`${name}:\\s*1`) }).first()).toBeVisible();

            const firstArticle = () => reader.locator("article[id^='comment-']").first();
            await expect(firstArticle()).toContainText(first);
            await reader.getByLabel("Порядок коментарів").click();
            await reader.getByRole("option", { name: "Нові" }).click();
            await expect(firstArticle()).toContainText(second);
            await reader.getByLabel("Порядок коментарів").click();
            await reader.getByRole("option", { name: "Старі" }).click();
            await expect(firstArticle()).toContainText(first);
        });

        await test.step("the author edits the article", async () => {
            await page.goto(address);
            await editAndSave(page, "Зберегти зміни", async () => {
                await page.getByRole("textbox", { name: "Заголовок", exact: true }).fill(renamed);
            });
            await openFromList(reader, renamed);
        });

        await test.step("unpublished, it disappears for the reader", async () => {
            await openFromList(page, renamed);
            await editAndSave(page, "Зняти з публікації");
            await reader.goto("/news");
            await reader.getByPlaceholder("Пошук у новинах").fill(suffix);
            await expect(reader.getByText("Новин не знайдено")).toBeVisible();
        });

        await test.step("the author deletes it", async () => {
            await page.goto("/news/manage");
            await page.getByPlaceholder("Заголовок або анонс").fill(suffix);
            await page
                .getByRole("link", { name: new RegExp(suffix) })
                .first()
                .click();
            await expect(page.getByRole("heading", { name: "Редагування новини" })).toBeVisible();
            await page.getByRole("button", { name: "Видалити", exact: true }).click();
            await page.getByRole("dialog").getByRole("button", { name: "Видалити", exact: true }).click();
            await expect(page).toHaveURL(/\/news\/manage$/);
            await page.getByPlaceholder("Заголовок або анонс").fill(suffix);
            await expect(page.getByText("Новин не знайдено")).toBeVisible();
            await reader.goto(address);
            await expect(reader.getByText("Новину не знайдено").first()).toBeVisible();
        });
    });
});
