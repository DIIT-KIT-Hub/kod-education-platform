import { randomBytes } from "node:crypto";
import type { Page } from "@playwright/test";
import { accounts } from "./support/accounts";
import { choose, createDocument, smallPdf } from "./support/documents";
import { expect, signInPage, test } from "./support/fixtures";
import { placeOf } from "./support/places";

/**
 * Opens a section of a deal.
 * @param page The page.
 * @param address The address of the deal.
 * @param tab The section, or nothing for the documents.
 */
async function open(page: Page, address: string, tab?: "discussion" | "members" | "timeline"): Promise<void> {
    await page.goto(tab ? `${address}?tab=${tab}` : address);
    await expect(page.getByRole("navigation", { name: "Розділи угоди" })).toBeVisible();
}

test("a deal room from its creation to its closing, with a guest of another organization", async ({ page, pageAs }) => {
    test.setTimeout(360_000);
    const tag = randomBytes(3).toString("hex");
    const name = `Постачання обладнання ${tag}`;
    const title = `Договір постачання ${tag}`;
    const offered = `Специфікація ${tag}`;
    const message = `Договір у документах угоди ${tag}`;

    // The lead sends a document for signing and makes a deal with it.
    await signInPage(page, accounts.director);
    await createDocument(page, { title, signers: [accounts.deputy], submit: true });
    await page.goto("/deals");
    await page.getByRole("button", { name: "Нова угода" }).first().click();
    const creation = page.getByRole("dialog", { name: "Нова угода" });
    await creation.getByRole("button", { name: "Створити угоду" }).click();
    await expect(creation.getByText("Вкажіть назву угоди.")).toBeVisible();
    await creation.getByLabel(/^Назва угоди/).fill(name);
    await creation.getByLabel(/^Опис/).fill("Узгодити договір і специфікацію з постачальником.");
    await creation.getByRole("button", { name: "Створити угоду" }).click();
    await expect(page.getByRole("heading", { name, level: 1 })).toBeVisible();
    await expect(page.getByText("Документів ще немає")).toBeVisible();
    const address = (await placeOf(page)).split("?")[0] ?? "";
    expect(address).toMatch(/\/deals\/[0-9a-f-]{36}$/);

    await page.getByRole("button", { name: "Додати документ" }).first().click();
    const adding = page.getByRole("dialog", { name: "Додати документ до угоди" });
    await adding.getByPlaceholder("Назва або номер").fill(title);
    await adding.getByRole("list", { name: "Знайдені документи" }).getByRole("button").first().click();
    await adding.getByRole("button", { name: "Додати документ" }).click();
    await expect(page.getByText("Документ додано до угоди")).toBeVisible();
    await expect(page.getByRole("link", { name: title })).toBeVisible();

    // A colleague by the name, a person of another organization by the whole address.
    await open(page, address, "members");
    await page.getByRole("button", { name: "Додати учасників" }).first().click();
    const people = page.getByRole("dialog", { name: "Додати учасників" });
    const chosen = people.getByRole("list", { name: "Обрані люди" }).getByRole("listitem");
    for (const [index, email] of [accounts.deputy, accounts.fund].entries()) {
        await people.getByPlaceholder("Прізвище або пошта").fill(email);
        await people.locator("ul:not([aria-label]) button").first().click();
        await expect(chosen).toHaveCount(index + 1);
    }

    await people.getByRole("button", { name: "Додати до угоди" }).click();
    await expect(page.getByText("Учасників додано")).toBeVisible();
    await expect(page.getByText("З іншої організації")).toBeVisible();
    await expect(page.getByRole("link", { name: "Учасники (3)" })).toBeVisible();

    await open(page, address, "discussion");
    await page.getByRole("textbox", { name: "Повідомлення" }).last().click();
    await page.keyboard.type(message);
    await page.getByRole("button", { name: "Надіслати" }).click();
    await expect(page.getByRole("log", { name: "Повідомлення" }).getByText(message)).toBeVisible();

    // The guest reads the document that was sent and the chat, and offers a file.
    const guest = await pageAs(accounts.fund);
    await guest.goto("/deals");
    await guest.getByRole("link", { name }).first().click();
    await expect(guest.getByRole("heading", { name, level: 1 })).toBeVisible();
    await expect(guest.getByText("Ви гість")).toBeVisible();
    await expect(guest.getByRole("link", { name: title })).toBeVisible();
    await expect(guest.getByRole("button", { name: "Додати документ" })).toHaveCount(0);
    await expect(guest.getByRole("button", { name: "Закрити угоду" })).toHaveCount(0);
    const guestAddress = (await placeOf(guest)).split("?")[0] ?? "";
    await guest.getByRole("button", { name: "Запропонувати файл" }).first().click();
    const offer = guest.getByRole("dialog", { name: "Запропонувати файл" });
    await offer
        .locator('input[type="file"]')
        .setInputFiles({ name: `${offered}.pdf`, mimeType: "application/pdf", buffer: smallPdf(offered) });
    await offer.getByRole("button", { name: "Запропонувати файл" }).click();
    await expect(guest.getByText("Файл запропоновано")).toBeVisible();
    await expect(guest.getByText(`${offered}.pdf`, { exact: true })).toBeVisible();
    await open(guest, guestAddress, "discussion");
    await expect(guest.getByRole("log", { name: "Повідомлення" }).getByText(message)).toBeVisible();

    // The lead accepts the file: a draft of their own, which the room hides from the others until it is shown or sent.
    await open(page, address);
    await expect(page.getByText("Файлів на розгляд: 1")).toBeVisible();
    await page.getByRole("button", { name: "Прийняти" }).first().click();
    const accepting = page.getByRole("dialog", { name: "Прийняти файл?" });
    await accepting.getByRole("button", { name: "Прийняти файл" }).click();
    await expect(accepting.getByText("Оберіть вид документа.")).toBeVisible();
    await choose(page, /Вид документа/, "Договір");
    await accepting.getByRole("button", { name: "Прийняти файл" }).click();
    await expect(page.getByText("Файл прийнято, чернетку документа створено")).toBeVisible();
    await expect(page.getByRole("link", { name: offered })).toBeVisible();
    await expect(page.getByText("Учасники ще не бачать")).toBeVisible();

    await open(guest, guestAddress);
    await expect(guest.getByRole("link", { name: title })).toBeVisible();
    await expect(guest.getByText("Прийнято")).toBeVisible();
    await expect(guest.getByRole("link", { name: offered })).toHaveCount(0);

    // A member leaves by themselves and loses the deal.
    const member = await pageAs(accounts.deputy);
    await open(member, address, "members");
    await member.getByRole("button", { name: "Вийти з угоди" }).click();
    await member.getByRole("dialog").getByRole("button", { name: "Вийти з угоди" }).click();
    await expect(member.getByText("Ви вийшли з угоди")).toBeVisible();
    await member.goto(address);
    await expect(member.getByText("Угоду не знайдено")).toBeVisible();

    // The timeline names what happened, and a closed deal takes no new message.
    await open(page, address, "timeline");
    for (const event of ["Угоду створено", "Запропоновано файл", "Запропонований файл прийнято", "Учасник вийшов з угоди"]) {
        await expect(page.getByText(event, { exact: true }).first()).toBeVisible();
    }

    await expect(page.getByText(/відколи Вас додано до угоди/)).toHaveCount(0);
    await open(page, address);
    await page.getByRole("button", { name: "Закрити угоду" }).first().click();
    await page.getByRole("dialog").getByRole("button", { name: "Закрити угоду" }).click();
    await expect(page.getByText("Документи й листування можна читати, але не можна додати нові.")).toBeVisible();
    await expect(page.getByRole("button", { name: "Додати документ" })).toHaveCount(0);
    await open(page, address, "discussion");
    await expect(page.getByRole("log", { name: "Повідомлення" }).getByText(message)).toBeVisible();
    await expect(page.getByRole("textbox", { name: "Повідомлення" })).toHaveCount(0);
    await open(guest, guestAddress);
    await expect(guest.getByRole("button", { name: "Запропонувати файл" })).toHaveCount(0);
});
