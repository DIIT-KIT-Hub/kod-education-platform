import { readFileSync } from "node:fs";
import { accounts } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";

/**
 * An export from the button to the file: the background service makes it, the menu counts it, and the person takes it on the
 * page of the files alone.
 */
test.describe("files and imports", () => {
    test("an export is prepared in the background, counted in the menu and downloaded only on the page of the files", async ({
        page,
        problems,
    }) => {
        void problems;
        test.setTimeout(120_000);
        const downloads: string[] = [];
        page.on("download", (download) => downloads.push(download.suggestedFilename()));
        await signInPage(page, accounts.hr);

        await page.goto("/exchange");
        const menu = page.getByRole("complementary", { name: "Головне меню" });
        const entry = menu.getByRole("link", { name: /Файли та імпорт/ });
        // What an earlier run of the same database left is seen first.
        await expect(page.getByRole("table", { name: "Експорт" }).or(page.getByText("Експортів ще не було"))).toBeVisible();
        await page.waitForLoadState("networkidle");
        await page.goto("/admin/users");
        await page.waitForLoadState("networkidle");
        await expect(entry).toBeVisible();
        await expect(entry.getByLabel(/Нових/)).toHaveCount(0);
        await page.getByRole("button", { name: "Експорт" }).click();
        await page.getByRole("menuitem", { name: /Excel/ }).click();
        await expect(page.getByText("Файл готується. Завантажити його можна буде у «Файли та імпорт».")).toBeVisible();

        // The number appears by itself, and nothing was saved meanwhile.
        await expect(entry.getByLabel("Нових: 1")).toBeVisible({ timeout: 60_000 });
        expect(downloads).toEqual([]);

        // The page shows which file is new and gives it on a press; the number goes, the mark stays for this visit.
        await entry.click();
        const row = page
            .getByRole("table", { name: "Експорт" })
            .getByRole("row", { name: /users-.*\.xlsx/ })
            .first();
        await expect(row.getByText("Новий")).toBeVisible();
        await expect(page.getByText("Новий", { exact: true })).toHaveCount(1);
        await expect(entry.getByLabel(/Нових/)).toHaveCount(0);
        const [file] = await Promise.all([page.waitForEvent("download"), row.getByRole("button", { name: "Завантажити" }).click()]);
        expect(file.suggestedFilename()).toMatch(/^users-\d{8}-\d{4}\.xlsx$/);
        expect(
            readFileSync(await file.path())
                .subarray(0, 2)
                .toString("latin1"),
        ).toBe("PK");

        // On a phone the list stays usable too.
        await page.setViewportSize({ width: 375, height: 812 });
        await expect(row.getByText("Новий")).toBeVisible();
    });
});
