import { randomBytes } from "node:crypto";
import { statSync } from "node:fs";
import type { Locator, Page } from "@playwright/test";
import { accounts, squarePng } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";
import { expectPlace, placeOf } from "./support/places";

/**
 * The message list of the open conversation.
 * @param page The page.
 * @returns The list.
 */
function log(page: Page): Locator {
    return page.getByRole("log", { name: "Повідомлення" });
}

/**
 * A message of the open conversation by its text.
 * @param page The page.
 * @param text A text the message contains.
 * @returns The message.
 */
function message(page: Page, text: string): Locator {
    return log(page).getByRole("listitem").filter({ hasText: text });
}

/**
 * Writes into the composer and sends the message.
 * @param page The page.
 * @param text The text.
 */
async function send(page: Page, text: string): Promise<void> {
    await page.getByRole("textbox", { name: "Повідомлення" }).last().click();
    await page.keyboard.type(text);
    await page.getByRole("button", { name: "Надіслати" }).click();
    await expect(message(page, text)).toBeVisible();
}

/**
 * Starts a chat from the list page: finds the people by what is typed (a whole e-mail address for a person of another
 * organization), chooses the first match of each and starts it.
 * @param page The page, at the chat list.
 * @param searches What to type for every person.
 * @param title The name of a group chat.
 */
async function startChat(page: Page, searches: readonly string[], title?: string): Promise<void> {
    await page.getByRole("button", { name: "Новий чат" }).first().click();
    const dialog = page.getByRole("dialog", { name: "Новий чат" });
    for (const search of searches) {
        await dialog.getByPlaceholder("Ім'я, прізвище або електронна пошта").fill(search);
        await dialog.locator("button[aria-pressed=false]").first().click();
        await expect(dialog.getByRole("list", { name: "Обрані люди" }).getByRole("listitem")).not.toHaveCount(0);
    }

    if (title) {
        await dialog.getByLabel(/^Назва чату/).fill(title);
    }

    await dialog.getByRole("button", { name: searches.length > 1 ? "Створити груповий чат" : "Почати чат" }).click();
    await expectPlace(page, /\/chats\/[0-9a-f-]{36}$/);
}

/**
 * The list entry of a chat by something in its preview or name.
 * @param page The page.
 * @param text The text.
 * @returns The link.
 */
function inList(page: Page, text: string): Locator {
    return page.getByRole("navigation", { name: "Список чатів" }).getByRole("link").filter({ hasText: text });
}

/**
 * Chats between people of two organizations through two browser contexts that watch each other live.
 */
test.describe.serial("chats", () => {
    const suffix = randomBytes(3).toString("hex");

    test("a one-to-one chat with a person of another organization: live messages both ways", async ({ page, pageAs, problems }) => {
        void problems;
        await signInPage(page, accounts.headIt);
        const other = await pageAs(accounts.hrFund);
        await other.goto("/chats");
        await expect(other.getByRole("heading", { name: "Чати" })).toBeVisible();

        // A person of another organization is found only by the whole e-mail address.
        await page.goto("/chats");
        await page.getByRole("button", { name: "Новий чат" }).first().click();
        const dialog = page.getByRole("dialog", { name: "Новий чат" });
        await dialog.getByPlaceholder("Ім'я, прізвище або електронна пошта").fill("hr.fun");
        await expect(dialog.getByText("Нікого не знайдено.")).toBeVisible();
        await dialog.getByRole("button", { name: "Скасувати" }).click();

        await startChat(page, [accounts.hrFund]);
        const first = `Вітання з іншої організації ${suffix}`;
        await send(page, first);

        // The other person sees it without a reload: the badge of the menu, then the entry of the list.
        await expect(other.getByLabel(/Непрочитаних: [1-9]/).first()).toBeVisible();
        const entry = inList(other, first);
        await expect(entry).toBeVisible({ timeout: 40_000 });
        await entry.click();
        await expect(message(other, first)).toBeVisible();

        const answer = `Відповідь фонду ${suffix}`;
        await send(other, answer);
        await expect(message(page, answer)).toBeVisible({ timeout: 40_000 });
    });

    test("an attachment (a photo and a text file) is sent and downloaded by the other person", async ({ page, pageAs, problems }) => {
        void problems;
        await signInPage(page, accounts.headIt);
        const other = await pageAs(accounts.hrFund);
        await page.goto("/chats");
        await startChat(page, [accounts.hrFund]);
        await other.goto(`/o/ORG${await placeOf(page)}`);
        await expect(log(other)).toBeVisible();

        const caption = `Файли ${suffix}`;
        const note = Buffer.from(`Нотатка ${suffix}`, "utf8");
        await page.locator('input[type="file"]').setInputFiles([
            { name: `фото-${suffix}.png`, mimeType: "image/png", buffer: squarePng() },
            { name: `нотатка-${suffix}.txt`, mimeType: "text/plain", buffer: note },
        ]);
        await expect(page.getByRole("list", { name: "Вкладення" }).getByRole("listitem")).toHaveCount(2);
        await page.getByRole("textbox", { name: "Повідомлення" }).last().click();
        await page.keyboard.type(caption);
        await page.getByRole("button", { name: "Надіслати" }).click();

        const received = message(other, caption);
        await expect(received).toBeVisible();
        const [file] = await Promise.all([other.waitForEvent("download"), received.getByRole("link", { name: /нотатка/ }).click()]);
        expect(file.suggestedFilename()).toBe(`нотатка-${suffix}.txt`);
        expect(statSync(await file.path()).size).toBe(note.length);

        // The photo opens in a viewer that offers the download.
        await received.getByRole("button", { name: /Відкрити фото/ }).click();
        const viewer = other.getByRole("dialog", { name: `фото-${suffix}.png` });
        await expect(viewer).toBeVisible();
        const [photo] = await Promise.all([other.waitForEvent("download"), viewer.getByRole("link", { name: "Завантажити" }).click()]);
        // Photos are re-encoded to AVIF by the server.
        expect(photo.suggestedFilename()).toMatch(new RegExp(`^фото-${suffix}[.](png|avif)$`));
        expect(statSync(await photo.path()).size).toBeGreaterThan(0);
    });

    test("an own message is edited and deleted for everyone, another's is hidden for oneself", async ({ page, pageAs, problems }) => {
        void problems;
        await signInPage(page, accounts.headIt);
        const other = await pageAs(accounts.hrFund);
        await page.goto("/chats");
        await startChat(page, [accounts.hrFund]);
        await other.goto(`/o/ORG${await placeOf(page)}`);
        await expect(log(other)).toBeVisible();

        const original = `Початковий текст ${suffix}`;
        await send(page, original);
        await expect(message(other, original)).toBeVisible();

        // Edit.
        const mine = message(page, original);
        await mine.hover();
        await mine.getByRole("button", { name: "Змінити" }).click();
        const editor = log(page).getByRole("textbox", { name: "Повідомлення" });
        await editor.click();
        await page.keyboard.press("Control+A");
        const edited = `Виправлений текст ${suffix}`;
        await page.keyboard.type(edited);
        await log(page).getByRole("button", { name: "Зберегти" }).click();
        await expect(message(page, edited)).toContainText("змінено");
        await expect(message(other, edited)).toBeVisible();
        await expect(message(other, original)).toHaveCount(0);

        // Delete for everyone.
        const target = message(page, edited);
        await target.hover();
        await target.getByRole("button", { name: "Видалити" }).click();
        const confirm = page.getByRole("dialog", { name: "Видалити повідомлення?" });
        await expect(confirm.getByRole("checkbox")).toBeChecked();
        await confirm.getByRole("button", { name: "Видалити" }).click();
        await expect(message(page, edited)).toHaveCount(0);
        await expect(other.getByText("Повідомлення видалено").last()).toBeVisible();
        await expect(message(other, edited)).toHaveCount(0);

        // Hide another's message for oneself only.
        const keep = `Лишається в автора ${suffix}`;
        await send(page, keep);
        const theirs = message(other, keep);
        await expect(theirs).toBeVisible();
        await theirs.hover();
        await theirs.getByRole("button", { name: "Видалити" }).click();
        await other.getByRole("dialog", { name: "Видалити повідомлення?" }).getByRole("button", { name: "Видалити" }).click();
        await expect(message(other, keep)).toHaveCount(0);
        await expect(message(page, keep)).toBeVisible();
        await other.reload();
        await expect(log(other)).toBeVisible();
        await expect(message(other, keep)).toHaveCount(0);
    });

    test("a group chat is created, renamed and a member leaves", async ({ page, pageAs, problems }) => {
        void problems;
        await signInPage(page, accounts.headIt);
        const other = await pageAs(accounts.hrFund);
        await page.goto("/chats");
        const name = `Група ${suffix}`;
        await startChat(page, [accounts.hrFund, accounts.hr], name);
        await expect(page.getByRole("heading", { name })).toBeVisible();
        await expect(page.getByText("Учасників: 3")).toBeVisible();
        const hello = `Усім привіт ${suffix}`;
        await send(page, hello);

        // The member reads it, opening the chat from the list.
        await other.goto("/chats");
        await inList(other, name).click();
        await expect(message(other, hello)).toBeVisible();

        // The owner renames the group.
        await page.getByRole("button", { name: "Учасники" }).click();
        const members = page.getByRole("dialog", { name: "Учасники чату" });
        const renamed = `${name} (нова назва)`;
        await members.getByLabel("Назва чату").fill(renamed);
        await members.getByRole("button", { name: "Зберегти" }).click();
        await expect(page.getByRole("heading", { name: renamed })).toBeVisible();
        await members.getByRole("button", { name: "Закрити" }).first().click();
        await expect(other.getByRole("heading", { name: renamed })).toBeVisible();

        // A member leaves: the chat leaves their list and the owner sees two members.
        await other.getByRole("button", { name: "Учасники" }).click();
        await other.getByRole("dialog", { name: "Учасники чату" }).getByRole("button", { name: "Вийти з чату" }).click();
        await other.getByRole("dialog", { name: "Вийти з чату?" }).getByRole("button", { name: "Вийти з чату" }).click();
        // The page leads to the list only once the server answered: a navigation of the test's own before then could cut
        // the request off on a slow machine.
        await expectPlace(other, /\/chats$/);
        await expect(other.getByRole("heading", { name: "Чати" })).toBeVisible();
        await expect(inList(other, renamed)).toHaveCount(0);
        await page.reload();
        await expect(page.getByText("Учасників: 2")).toBeVisible();
    });
});
