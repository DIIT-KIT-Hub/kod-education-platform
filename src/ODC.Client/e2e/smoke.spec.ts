import { accounts } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";

/**
 * Every page of the cabinet opens under the strict CSP without errors: the public pages for a visitor and every route
 * for the platform administrator (who holds every permission).
 */
test.describe("smoke", () => {
    test("the public pages open for a visitor", async ({ page, problems }) => {
        void problems;
        await page.goto("/");
        await expect(page).toHaveURL(/\/account\/login/);
        await expect(page.getByRole("heading", { name: "Вхід до кабінету" })).toBeVisible();

        await page.getByRole("link", { name: "Активувати" }).click();
        await expect(page).toHaveURL(/\/account\/activate/);
        await expect(page.getByRole("heading", { name: "Активація облікового запису" })).toBeVisible();

        const live = await page.request.get("/health/live");
        expect(live.ok()).toBe(true);
        // Ready, not only alive (review R7-Q06): the IIT library loaded, the trust list approved, every organization
        // migrated and no dead outbox message — a server that would answer "Degraded" fails the run. The tests' server
        // keeps the trust list shipped with the release (scripts/e2e-server.mjs, review R7-X03), so the answer does not
        // depend on what the publisher's site serves today.
        const ready = await page.request.get("/health/ready");
        expect(`${ready.status()} ${await ready.text()}`).toBe("200 Healthy");
        const api = await page.request.get("/api/v1/documents");
        expect(api.status()).toBe(401);
    });

    test("the security headers are sent", async ({ page, problems }) => {
        void problems;
        const response = await page.goto("/account/login");
        const headers = response?.headers() ?? {};
        expect(headers["content-security-policy"]).toContain("script-src 'self'");
        expect(headers["x-content-type-options"]).toBe("nosniff");
        expect(headers["server"]).toBeUndefined();
    });

    test("every route opens for the platform administrator", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.admin);
        const routes = [
            "/",
            "/documents",
            "/documents/new",
            "/documents/routes",
            "/documents/routes/new",
            "/documents/groups",
            "/documents/reassignment",
            "/documents/overview",
            "/documents/import",
            "/documents/resolutions",
            "/documents/control",
            "/documents/journals",
            "/documents/incoming/new",
            "/documents/seal-uses",
            "/contracts",
            "/counterparties",
            "/counterparties/new",
            "/counterparties/import",
            "/appeals",
            "/appeals/new",
            "/appeals/report",
            "/case-files",
            "/case-files/new",
            "/case-files/long-term",
            "/case-files/acts",
            "/case-files/acts/new",
            "/chats",
            "/news",
            "/news/manage",
            "/news/manage/new",
            "/signing",
            "/signing/verify",
            "/structure",
            "/integrations",
            "/requests",
            "/requests/new",
            "/notifications",
            "/profile",
            "/profile/notifications",
            "/profile/security",
            "/admin/users",
            "/admin/users/new",
            "/admin/users/import",
            "/admin/organizations",
            "/admin/sign-in-providers",
            "/admin/backups",
            "/admin/roles",
            "/admin/roles/new",
            "/admin/units",
            "/admin/units/new",
            "/admin/unit-types",
            "/admin/unit-types/new",
            "/admin/document-types",
            "/admin/document-types/new",
            "/admin/document-types/packs",
            "/admin/registration-journals",
            "/admin/registration-journals/new",
            "/admin/appeal-topics",
            "/admin/non-working-days",
            "/admin/requests",
            "/admin/audit",
            "/help",
            "/help/documents",
            "/help/documents-create",
        ];
        for (const route of routes) {
            await test.step(route, async () => {
                await page.goto(route);
                await expect(page.locator("h1").first()).toBeVisible();
                await expect(page.locator("[aria-busy='true']:visible")).toHaveCount(0);
            });
        }

        await page.goto("/no-such-page");
        await expect(page.getByText("Сторінку не знайдено").first()).toBeVisible();
        await expect(page).toHaveTitle(/Сторінку не знайдено/);
    });

    test("a long term of a description list leaves its values room", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.admin);
        await page.goto("/admin/organizations");
        await page.locator("#main a[href*='/admin/organizations/']").first().click();
        const list = page.locator("#main dl").first();
        await expect(list).toBeVisible();

        // The terms of a signature's report are whole sentences: they once squeezed the values to a letter a line.
        const share = await list.evaluate((element) => {
            const [term, value] = element.firstElementChild?.children ?? [];
            if (!term || !value) {
                return 0;
            }

            term.textContent = "Час підпису (підтверджено кваліфікованою позначкою часу для підпису від Надавача)";
            return value.getBoundingClientRect().width / element.getBoundingClientRect().width;
        });
        expect(share).toBeGreaterThan(0.4);
    });

    test("the organizations open at their own addresses", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.admin);
        await page.goto("/admin/organizations");
        const codes = await page.request
            .get("/api/v1/auth/context")
            .then(async (r) => ((await r.json()) as { organizations: { code: string }[] }).organizations.map((o) => o.code));
        expect(codes.length).toBeGreaterThanOrEqual(2);
        for (const code of codes) {
            await page.goto(`/o/${code}/`);
            await expect(page.locator("h1").first()).toBeVisible();
            await page.goto(`/admin/organizations/${code}`);
            await expect(page.locator("h1").first()).toBeVisible();
        }
    });
});
