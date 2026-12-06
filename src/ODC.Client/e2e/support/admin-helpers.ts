import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { expect, type Page } from "@playwright/test";
import { mailFolder } from "./environment";

/**
 * Chooses an option of a select (a combobox button with a listbox popover) by the name of the control.
 * @param page The page.
 * @param control The accessible name of the select (its label).
 * @param option The visible text of the option (exact), or a pattern for it.
 */
export async function choose(page: Page, control: string, option: string | RegExp): Promise<void> {
    const select = page.getByRole("combobox", { name: control, exact: true });
    const choice = page.getByRole("option", typeof option === "string" ? { name: option, exact: true } : { name: option }).first();
    // The list may still be loading when the select is first clicked: open it again until the option shows.
    await expect(async () => {
        if ((await select.getAttribute("aria-expanded")) !== "true") {
            await select.click();
        }

        await choice.click({ timeout: 3000 });
    }).toPass({ timeout: 30_000 });
}

/**
 * Waits for an e-mail to an address written after a moment and returns the whole message (headers and body as stored).
 * @param recipient The address in the To header.
 * @param since The moment from which messages count (ms).
 * @param timeout How long to wait (ms).
 * @returns The raw message.
 */
export async function mailTo(recipient: string, since: number, timeout = 30_000): Promise<string> {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
        if (existsSync(mailFolder)) {
            const names = readdirSync(mailFolder)
                .filter((name) => name.endsWith(".eml"))
                .map((name) => join(mailFolder, name))
                .filter((path) => statSync(path).mtimeMs >= since - 2000)
                .sort((a, b) => statSync(b).mtimeMs - statSync(a).mtimeMs);
            for (const path of names) {
                const text = readFileSync(path, "utf8").replace(/\r?\n[ \t]+/g, " ");
                const to = /^To:.*$/im.exec(text)?.[0] ?? "";
                if (to.toLowerCase().includes(recipient.toLowerCase())) {
                    return text;
                }
            }
        }

        await new Promise((resolve) => setTimeout(resolve, 500));
    }

    throw new Error(`No e-mail to ${recipient} in ${mailFolder}.`);
}

/**
 * Types a search into the search box of a list page and submits it (the box searches on Enter).
 * @param page The page.
 * @param placeholder The placeholder (also the accessible name) of the search box.
 * @param text The text to look for.
 */
export async function search(page: Page, placeholder: string, text: string): Promise<void> {
    const box = page
        .getByRole("searchbox", { name: placeholder })
        .or(page.getByLabel(placeholder, { exact: true }))
        .first();
    await box.fill(text);
    await box.press("Enter");
    await expect(box).toHaveValue(text);
}
