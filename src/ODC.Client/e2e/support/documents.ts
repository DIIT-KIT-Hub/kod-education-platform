import type { Page } from "@playwright/test";
import { expect } from "./fixtures";
import { expectPlace } from "./places";

/**
 * A small valid PDF with one page (the server checks the first bytes against the extension).
 * @param text The text on the page.
 * @returns The file.
 */
export function smallPdf(text: string): Buffer {
    const objects = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
        `<< /Length ${`BT /F1 12 Tf 20 100 Td (${text}) Tj ET`.length} >>\nstream\nBT /F1 12 Tf 20 100 Td (${text}) Tj ET\nendstream`,
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
    ];
    let body = "%PDF-1.4\n";
    const offsets: number[] = [];
    objects.forEach((object, index) => {
        offsets.push(body.length);
        body += `${index + 1} 0 obj\n${object}\nendobj\n`;
    });
    const xref = body.length;
    body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
    for (const offset of offsets) {
        body += `${String(offset).padStart(10, "0")} 00000 n \n`;
    }

    body += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
    return Buffer.from(body, "latin1");
}

/**
 * Opens a drop-down of the design system and chooses an option.
 * @param page The page.
 * @param label The accessible name of the drop-down button.
 * @param option The option text, or null for the first option.
 */
export async function choose(page: Page, label: string | RegExp, option: string | null): Promise<void> {
    const field = page.getByLabel(label).first();
    const choice = (option === null ? page.getByRole("option") : page.getByRole("option", { name: option, exact: true })).first();
    // The page may still be settling after an upload, and a render may close the list between seeing the option and
    // clicking it (a slow machine): open, click and check again, each step with a short limit, until the choice holds.
    await expect(async () => {
        if (!(await choice.isVisible())) {
            await field.click({ timeout: 1500 });
        }

        await choice.click({ timeout: 1500 });
        if (option !== null) {
            await expect(field).toContainText(option, { timeout: 1500 });
        }
    }).toPass({ timeout: 30_000 });
}

/**
 * The full name of a person found by the signers search (the same lookup the editor uses).
 * @param page A signed-in page.
 * @param email The e-mail address.
 * @returns The full name.
 */
export async function fullNameOf(page: Page, email: string): Promise<string> {
    const response = await page.request.get(`/api/v1/documents/signers?term=${encodeURIComponent(email)}`);
    expect(response.status()).toBe(200);
    const found = (await response.json()) as { email?: string | null; fullName: string }[];
    // A person of another organization is found only by the whole address and comes without it.
    const person = found.find((item) => item.email?.toLowerCase() === email) ?? (found.length === 1 ? found[0] : undefined);
    expect(person, `${email} among the signers: ${JSON.stringify(found)}`).toBeTruthy();
    return person?.fullName ?? "";
}

/**
 * Fills the editor form of a new document and saves it.
 * @param page The signed-in page of the author.
 * @param details The title, the signers' e-mail addresses (in route order), whether to send it to signing, the file and
 * the signature format of the route (the option's text; the usual one of the file's type when left out).
 * @returns The names of the signers in route order.
 */
export async function createDocument(
    page: Page,
    details: { title: string; signers: readonly string[]; submit: boolean; parallel?: boolean; content?: Buffer; format?: string },
): Promise<string[]> {
    await page.goto("/documents/new");
    await expect(page.getByRole("heading", { name: "Новий документ" })).toBeVisible();
    // The editor refuses a missing file before anything else.
    // The form has a second field for the annexes, which takes several files: this one is the document itself.
    await page.locator('input[type="file"]:not([multiple])').setInputFiles({
        name: `${details.title}.pdf`,
        mimeType: "application/pdf",
        buffer: details.content ?? smallPdf(details.title),
    });
    await expect(page.getByText(`${details.title}.pdf`).first()).toBeVisible();
    await page.getByLabel(/^Назва/).fill(details.title);
    await choose(page, /Вид документа/, "Наказ");
    const unit = page.getByLabel(/^Підрозділ/).first();
    if (/Оберіть підрозділ/.test((await unit.textContent()) ?? "")) {
        await choose(page, /^Підрозділ/, null);
    }

    await page.getByLabel("Опис").fill("Автоматичний тест");
    const names: string[] = [];
    for (const email of details.signers) {
        const name = await fullNameOf(page, email);
        // Everyone else joins the first person's stage; otherwise each gets a stage of their own.
        if (details.parallel && names.length > 0) {
            await page.getByRole("button", { name: "Додати учасника до етапу 1" }).click();
        }

        names.push(name);
        await page.getByPlaceholder("Прізвище або пошта").fill(email);
        await page.getByRole("button", { name: new RegExp(name) }).click();
        await expect(page.getByRole("list").getByText(name).first()).toBeVisible();
    }

    if (details.format) {
        await page.getByText("Формат підпису для всіх підписантів", { exact: true }).click();
        await choose(page, "Оберіть, у якому форматі підписати документ", details.format);
    }

    await page.getByRole("button", { name: details.submit ? "Створити й надіслати на підпис" : "Зберегти чернетку" }).click();
    await expectPlace(page, /\/documents\/[0-9a-f-]{36}$/);
    await expect(page).toHaveURL(/\/documents$/);
    return names;
}
