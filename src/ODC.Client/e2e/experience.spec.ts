import type { Page } from "@playwright/test";
import { accounts, callApi } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";
import { expectPlace, placeOf } from "./support/places";

/**
 * Checks that a page does not scroll sideways.
 * @param page The page.
 */
async function expectNoHorizontalScroll(page: Page): Promise<void> {
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
}

/**
 * How the cabinet adapts to the person: language, manual, theme, keyboard and a phone.
 */
test.describe("experience", () => {
    test("the interface language switches to English, survives a reload and switches back", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.lviv);
        try {
            await page.goto("/profile");
            await page.locator("label").filter({ hasText: "English" }).click();
            await expect(page.getByText("Interface language").first()).toBeVisible();
            await expect(page.locator("html")).toHaveAttribute("lang", "en");

            await page.reload();
            await expect(page.getByText("Interface language").first()).toBeVisible();
            await page.goto("/news");
            await expect(page.getByRole("heading", { name: "News", level: 1 })).toBeVisible();

            await page.goto("/profile");
            await page.locator("label").filter({ hasText: "Українська" }).click();
            await expect(page.getByText("Мова інтерфейсу").first()).toBeVisible();
            await page.reload();
            await expect(page.getByText("Мова інтерфейсу").first()).toBeVisible();
            await expect(page.locator("html")).toHaveAttribute("lang", "uk");
        } finally {
            // The language is kept in the profile: leave the account Ukrainian for the other runs.
            await callApi(page.request, "PUT", "/api/v1/auth/language", { language: "uk" });
        }
    });

    test("the manual opens, searches, moves between pages and leads back to the cabinet", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.lviv);
        await page.goto("/documents");
        await expect(page.getByRole("heading", { level: 1 }).first()).toBeVisible();

        await page.getByRole("link", { name: "Довідка", exact: true }).first().click();
        await expect(page).toHaveURL(/\/help$/);
        await expect(page.getByRole("heading", { level: 1, name: "Довідка", exact: true })).toBeVisible();

        // The manual's keyboard shortcut is attached by an effect after the heading shows (review R7-W07: a press right
        // after it was sometimes lost), so it is pressed again until the search opens — only while it is closed, so a
        // second press never closes it again.
        const search = page.getByRole("dialog", { name: "Пошук у довідці" });
        await expect(async () => {
            if (!(await search.isVisible())) {
                await page.keyboard.press("Control+k");
            }

            await expect(search).toBeVisible({ timeout: 1_000 });
        }).toPass({ timeout: 15_000 });
        await search.getByRole("combobox").fill("підписати документ");
        await expect(search.getByRole("option").first()).toBeVisible();
        await page.keyboard.press("Enter");
        await expectPlace(page, /\/help\/.+/);
        await expect(page).toHaveURL(/\/help$/);
        await expect(search).toBeHidden();
        const topic = await placeOf(page);
        const heading = page.locator("#help-content h1");
        await expect(heading).toBeVisible();
        const title = await heading.innerText();

        // The address changes before the page is drawn: the links of the former page still show for a moment, and its
        // "previous" leads elsewhere, so the new heading is awaited too.
        const neighbours = page.getByRole("navigation", { name: "Попередня й наступна сторінки" });
        await neighbours.getByRole("link", { name: /^Далі/ }).click();
        await expect.poll(() => placeOf(page)).not.toBe(topic);
        await expect(heading).not.toHaveText(title);
        await neighbours.getByRole("link", { name: /^Назад/ }).click();
        await expectPlace(page, topic);

        await page.getByRole("button", { name: "Повернутися до кабінету" }).click();
        await expect(page).toHaveURL(/\/documents$/);
    });

    test("the theme is chosen in the profile and remembered", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.lviv);
        const theme = () => page.locator("html").getAttribute("data-theme");
        const before = (await theme()) === "dark" ? "dark" : "light";
        const other = before === "dark" ? "light" : "dark";

        const choose = (value: string) =>
            page
                .getByRole("radiogroup", { name: "Тема оформлення" })
                .locator("label")
                .filter({ hasText: value === "dark" ? "Темна" : "Світла" })
                .click();
        await page.goto("/profile");
        await choose(other);
        await expect(page.locator("html")).toHaveAttribute("data-theme", other);
        await page.reload();
        await expect(page.locator("#main")).toBeVisible();
        await expect(page.locator("html")).toHaveAttribute("data-theme", other);

        await choose(before);
        await expect(page.locator("html")).toHaveAttribute("data-theme", before);
        await page.reload();
        await expect(page.locator("html")).toHaveAttribute("data-theme", before);
    });

    test("colours chosen in the profile are shown at once, follow the person to another browser and go with them", async ({
        page,
        pageAs,
        problems,
    }) => {
        void problems;
        await signInPage(page, accounts.lviv);
        const accentOf = (where: Page) =>
            where.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue("--ds-color-primary").trim());
        try {
            await page.emulateMedia({ colorScheme: "light" });
            await page.goto("/profile");
            await page.getByRole("button", { name: "Океан" }).click();
            await expect.poll(() => accentOf(page)).toBe("#0b5cad");
            // The colours of a ready set are folded; a palette of one's own stays open (after the reload below).
            await page.getByText("Власні кольори", { exact: true }).click();
            await page.getByLabel("Основний колір", { exact: true }).fill("#1f6b3a");
            await page.getByRole("button", { name: "Зберегти кольори" }).click();
            await expect(page.getByText("Кольори збережено", { exact: true })).toBeVisible();

            await page.reload();
            await expect(page.getByLabel("Основний колір", { exact: true })).toBeVisible();
            await expect(page.getByLabel("Основний колір", { exact: true })).toHaveValue("#1f6b3a");
            await expect(page.locator("body")).toHaveCSS("background-color", "rgb(234, 242, 251)");

            // The theme's own colours stand on the sign-in page of the next person at this browser.
            const other = await pageAs(accounts.lviv);
            await other.emulateMedia({ colorScheme: "light" });
            await other.goto("/news");
            await expect(other.locator("#main")).toBeVisible();
            await expect.poll(() => accentOf(other)).toBe("#1f6b3a");
            await callApi(other.request, "POST", "/api/v1/auth/logout");
            await other.goto("/login");
            await expect(other.getByRole("heading").first()).toBeVisible();
            await expect.poll(() => other.evaluate(() => document.documentElement.getAttribute("style") ?? "")).toBe("");
            expect(await other.evaluate(() => localStorage.getItem("odc-colors"))).toBeNull();

            await page.getByRole("button", { name: "Стандартні" }).click();
            await page.getByRole("button", { name: "Зберегти кольори" }).click();
            await expect(page.getByText("Кольори збережено", { exact: true })).toBeVisible();
            await expect.poll(() => page.evaluate(() => document.documentElement.getAttribute("style") ?? "")).toBe("");
        } finally {
            await callApi(page.request, "PUT", "/api/v1/profile/colors", { light: null, dark: null });
        }
    });

    test("the sidebar collapses to its rail and back in one motion, and turns around in the middle of it", async ({ page, problems }) => {
        void problems;
        await page.setViewportSize({ width: 1440, height: 900 });
        await signInPage(page, accounts.lviv);
        await page.goto("/documents");
        await expect(page.getByRole("heading", { level: 1 })).toBeVisible();

        /**
         * Clicks the sidebar's button and follows the move to its end, frame by frame.
         * @param again After how many frames to click again (a person who changed their mind).
         * @returns The places of the icons, the right edges of the page and of the panel, in every frame.
         */
        const follow = (again?: number) =>
            page.evaluate(async (turn) => {
                const sidebar = document.getElementById("app-sidebar") as HTMLElement;
                const toggle = sidebar.nextElementSibling as HTMLElement;
                const content = document.querySelector("#main > div") as HTMLElement;
                const icons = [...sidebar.querySelectorAll("nav > a svg, nav > button svg, nav > div > button > svg:first-child")];
                const frames: { icons: string; page: number; panel: number }[] = [];
                const frame = () => new Promise((resolve) => requestAnimationFrame(resolve));
                toggle.click();
                do {
                    await frame();
                    if (frames.length === turn) {
                        toggle.click();
                    }

                    frames.push({
                        icons: icons
                            .map((icon) => icon.getBoundingClientRect())
                            .map((box) => `${Math.round(box.x)}:${Math.round(box.y)}`)
                            .join(" "),
                        page: Math.round(content.getBoundingClientRect().right),
                        panel: Math.round(sidebar.getBoundingClientRect().right),
                    });
                } while (frames.length < 5 || sidebar.getAnimations({ subtree: true }).some((move) => move.playState === "running"));
                return frames;
            }, again);

        const collapse = await follow();
        // On the rail the photo and the sign-out stand one under another without touching.
        const card = await page.locator("#app-sidebar").evaluate((sidebar) => {
            const photo = sidebar.querySelector('a[href$="/profile"]:has(+ div) > :first-child');
            const buttons = photo?.closest("a")?.nextElementSibling?.querySelectorAll("button") ?? [];
            return [photo, ...buttons]
                .map((part) => part?.getBoundingClientRect())
                .map((box) => ({ top: box?.top ?? 0, bottom: box?.bottom ?? 0 }));
        });
        expect(card).toHaveLength(2);
        for (const [index, part] of card.slice(1).entries()) {
            expect(part.top - (card[index]?.bottom ?? 0)).toBeGreaterThanOrEqual(3);
        }

        const expand = await follow();
        // No icon leaves its place and the right edge of the page stands still in every frame, also in the last one.
        for (const frames of [collapse, expand]) {
            expect(new Set(frames.map((frame) => frame.icons)).size).toBe(1);
            expect(Math.max(...frames.map((frame) => frame.page)) - Math.min(...frames.map((frame) => frame.page))).toBeLessThanOrEqual(1);
        }

        const wide = expand.at(-1)?.panel ?? 0;
        const rail = collapse.at(-1)?.panel ?? 0;
        expect(rail).toBeLessThan(wide / 3);

        // A second click on the way brings the panel back from where it is.
        const turned = await follow(5);
        expect(turned.at(-1)?.panel).toBe(wide);
        await expectNoHorizontalScroll(page);
    });

    test("the heading of a grid stays in sight, under the top bar too, while the page scrolls down its rows", async ({
        page,
        problems,
    }) => {
        void problems;
        await signInPage(page, accounts.lviv);
        for (const size of [
            { width: 1366, height: 420 },
            { width: 768, height: 420 },
        ]) {
            await page.setViewportSize(size);
            await page.goto("/admin/users");
            const grid = page.getByRole("table").first();
            await expect(grid.getByRole("row").nth(5)).toBeVisible();
            const places = await grid.evaluate(async (table) => {
                // The page rises by a few pixels as it appears: what is measured meanwhile stands lower than it will.
                const entering = document.getAnimations().filter((motion) => motion.effect?.getComputedTiming().endTime !== Infinity);
                await Promise.allSettled(entering.map((motion) => motion.finished));
                const head = table.querySelector("thead");
                const last = table.querySelector("tbody > tr:last-child");
                if (!head || !last) {
                    throw new Error("The grid has no rows.");
                }

                const bar = [...document.querySelectorAll("header")].find((header) => getComputedStyle(header).position === "sticky");
                window.scrollTo({ top: window.scrollY + last.getBoundingClientRect().top - window.innerHeight / 2, behavior: "instant" });
                await new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)));
                return {
                    frame: table.getBoundingClientRect().top,
                    head: head.getBoundingClientRect().top,
                    under: bar && bar.offsetHeight > 0 ? bar.getBoundingClientRect().bottom : 0,
                };
            });
            expect(places.frame, "the table began above the window").toBeLessThan(places.under - 20);
            expect(Math.abs(places.head - places.under), "the heading stands at the edge of what covers the page").toBeLessThan(2);
        }
    });

    test("the skip link moves the focus to the content", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.lviv);
        await page.keyboard.press("Tab");
        const skip = page.getByRole("link", { name: "Перейти до змісту" });
        await expect(skip).toBeFocused();
        await page.keyboard.press("Enter");
        await expect(page.locator("#main")).toBeFocused();
    });

    test.describe("on a phone", () => {
        test.use({ viewport: { width: 375, height: 812 } });

        test("the burger opens the whole menu, nothing stands at the bottom and nothing scrolls sideways", async ({ page, problems }) => {
            void problems;
            await signInPage(page, accounts.lviv);
            await expect(page.getByRole("complementary", { name: "Головне меню" })).toBeHidden();
            // The burger is the only way to the menu: no bar of quick links at the bottom.
            await expect(page.getByRole("navigation", { name: "Швидка навігація" })).toHaveCount(0);
            const burger = page.getByRole("button", { name: "Меню", exact: true });
            const drawer = page.locator("#app-drawer");

            await burger.click();
            await expect(drawer).toBeVisible();
            await drawer.getByRole("button", { name: "Спілкування" }).click();
            await drawer.getByRole("link", { name: "Новини" }).click();
            await expect(page).toHaveURL(/\/news$/);
            await expect(drawer).toBeHidden();

            // The profile has no entry: the user's card at the bottom of the drawer leads there.
            await burger.click();
            await drawer.getByRole("link", { name: /Мій профіль/ }).click();
            await expect(page).toHaveURL(/\/profile$/);
            await expect(drawer).toBeHidden();

            await burger.click();
            await expect(drawer).toBeVisible();
            await drawer.getByRole("button", { name: "Документообіг" }).click();
            await drawer.getByRole("link", { name: "Документи" }).click();
            await expect(page).toHaveURL(/\/documents$/);
            await expect(drawer).toBeHidden();

            for (const route of ["/", "/documents", "/chats", "/news"]) {
                await test.step(route, async () => {
                    await page.goto(route);
                    await expect(page.locator("h1").first()).toBeVisible();
                    await expect(page.locator("[aria-busy='true']:visible")).toHaveCount(0, { timeout: 40_000 });
                    await expectNoHorizontalScroll(page);
                });
            }
        });
    });
});
