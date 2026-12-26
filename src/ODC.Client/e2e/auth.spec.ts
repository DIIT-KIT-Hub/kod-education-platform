import { randomBytes } from "node:crypto";
import { accounts, callApi, nextCode, passwordOf, readAccount, rememberAccount, signIn, squarePng } from "./support/accounts";
import { expect, signInPage, test } from "./support/fixtures";
import { codeFromMail } from "./support/mail";

/**
 * Signing in, out and in again through the pages, ending the sessions of other devices, and the activation of an
 * account an administrator created.
 */
test.describe("sign-in", () => {
    test("a person signs in and out through the pages", async ({ browser, page, problems }) => {
        void problems;
        // The first sign-in enrolls the authenticator; later runs know its key already.
        if (!readAccount(accounts.engineer).authenticatorKey) {
            const first = await browser.newContext();
            await signIn(first, accounts.engineer);
            await first.close();
        }

        await page.goto("/account/login");
        await page.getByLabel("Електронна пошта").fill(accounts.engineer);
        await page.getByLabel("Пароль", { exact: true }).fill(passwordOf(accounts.engineer));
        await page.getByRole("button", { name: "Продовжити" }).click();
        await expect(page.getByRole("heading", { name: "Код з автентифікатора" })).toBeVisible();
        // A complete code submits itself.
        await page.getByLabel("Код підтвердження").fill(await nextCode(accounts.engineer));
        await expect(page.locator("#main")).toBeVisible();
        await expect(page).not.toHaveURL(/\/account\//);

        await page.getByRole("button", { name: "Вийти" }).click();
        const dialog = page.getByRole("dialog", { name: "Вийти з кабінету?" });
        await dialog.getByRole("button", { name: "Вийти" }).click();
        await expect(page).toHaveURL(/\/account\/login/);
        expect((await page.request.get("/api/v1/documents")).status()).toBe(401);
    });

    test("a person adds a passkey, signs in with it and removes it", async ({ page, problems }) => {
        void problems;
        await signInPage(page, accounts.engineer);
        // The browser's own authenticator of the DevTools protocol: a device that verifies the person at once.
        const devtools = await page.context().newCDPSession(page);
        await devtools.send("WebAuthn.enable");
        await devtools.send("WebAuthn.addVirtualAuthenticator", {
            options: {
                protocol: "ctap2",
                transport: "internal",
                hasResidentKey: true,
                hasUserVerification: true,
                isUserVerified: true,
                automaticPresenceSimulation: true,
            },
        });

        await page.goto("/profile/security");
        await page.getByRole("button", { name: "Додати ключ доступу" }).click();
        const form = page.getByRole("form", { name: "Новий ключ доступу" });
        await form.getByLabel("Назва нового ключа").fill("Ключ перевірки");
        await form.getByLabel("Код із застосунку-автентифікатора").fill(await nextCode(accounts.engineer));
        await form.getByRole("button", { name: "Додати ключ доступу" }).click();
        await expect(page.getByText("Ключ доступу додано")).toBeVisible();

        await page.getByRole("button", { name: "Вийти", exact: true }).click();
        await page.getByRole("dialog", { name: "Вийти з кабінету?" }).getByRole("button", { name: "Вийти" }).click();
        await expect(page).toHaveURL(/\/account\/login/);
        await page.getByRole("button", { name: "Увійти з ключем доступу" }).click();
        await expect(page.locator("#main")).toBeVisible();
        await expect(page).not.toHaveURL(/\/account\//);

        await page.goto("/profile/security");
        await expect(page.getByText(/Останній вхід/)).toBeVisible();
        await page.getByRole("button", { name: "Видалити ключ доступу «Ключ перевірки»" }).click();
        await page
            .getByRole("dialog", { name: "Видалити ключ доступу «Ключ перевірки»?" })
            .getByRole("button", { name: "Видалити ключ доступу" })
            .click();
        await expect(page.getByText("Ключів доступу ще немає.")).toBeVisible();
    });

    test("a wrong password is refused", async ({ page, problems }) => {
        problems.allow(/401|400/);
        await page.goto("/account/login");
        await page.getByLabel("Електронна пошта").fill(accounts.projectsFund);
        await page.getByLabel("Пароль", { exact: true }).fill("Wrong-password-123");
        await page.getByRole("button", { name: "Продовжити" }).click();
        await expect(page.getByRole("status").or(page.getByRole("alert")).first()).toBeVisible();
        await expect(page).toHaveURL(/\/account\/login/);
    });

    test("ending the other sessions stops the other browser's changes", async ({ browser, page, problems }) => {
        void problems;
        await signInPage(page, accounts.deputy);
        const other = await browser.newContext();
        await signIn(other, accounts.deputy);
        // A change only a signed-in person makes (a visitor may choose a language too).
        const change = () => callApi(other.request, "PUT", "/api/v1/auth/session/activity", { secondsAgo: 0 });
        expect((await change()).status).toBeLessThan(300);

        await page.goto("/profile/security");
        await page.getByRole("button", { name: "Вийти на інших пристроях" }).click();
        await page
            .getByRole("dialog", { name: "Вийти на всіх інших пристроях?" })
            .getByRole("button", { name: "Вийти на інших пристроях" })
            .click();
        await expect(page.getByText("Сеанси на інших пристроях завершено", { exact: true })).toBeVisible();

        // The revoked sign-in is anonymous now: its antiforgery token or its authentication is refused.
        expect([400, 401]).toContain((await change()).status);
        expect((await callApi(page.request, "PUT", "/api/v1/auth/session/activity", { secondsAgo: 0 })).status).toBeLessThan(300);
        await other.close();
    });

    test("an account the administrator created is activated by its owner", async ({ browser, page, problems }) => {
        void problems;
        const email = `e2e.${randomBytes(4).toString("hex")}@odc.local`;
        const admin = await browser.newContext();
        await signIn(admin, accounts.admin);
        const created = await callApi(admin.request, "POST", "/api/v1/users", {
            email,
            lastName: "Тестова",
            firstName: "Олена",
            middleName: null,
            phoneNumber: null,
            positions: [],
            grantedPermissions: [],
            deniedPermissions: [],
        });
        expect(created.status, JSON.stringify(created.body)).toBeLessThan(300);
        await admin.close();

        await page.goto("/account/activate");
        await page.getByLabel("Електронна пошта").fill(email);
        const since = Date.now();
        await page.getByRole("button", { name: "Надіслати код" }).click();
        await expect(page.getByRole("heading", { name: "Введіть код із листа" })).toBeVisible();
        // A complete code submits itself.
        await page.getByLabel("Код із листа").fill(await codeFromMail(email, since));

        const password = `Act-${randomBytes(9).toString("base64url")}-4Z`;
        await expect(page.getByRole("heading", { name: "Вітаємо, Олено!" })).toBeVisible();
        await page.getByLabel("Новий пароль").fill(password);
        await page.getByLabel("Повторіть пароль").fill(password);
        await page.getByRole("button", { name: "Зберегти пароль" }).click();

        await expect(page.getByRole("heading", { name: "Захистіть вхід" })).toBeVisible();
        const key = (await page.locator("code").first().innerText()).replace(/\s+/g, "");
        rememberAccount(email, { password, authenticatorKey: key, lastStep: 0 });
        // A complete code submits itself.
        await page.getByLabel("Код із застосунку").fill(await nextCode(email));
        await expect(page.getByRole("heading", { name: "Автентифікатор підключено" })).toBeVisible();
        await page.getByRole("button", { name: "Далі" }).click();

        await expect(page.getByRole("heading", { name: "Додайте фото профілю" })).toBeVisible();
        await page
            .locator("input[type=file]")
            .setInputFiles({ name: "photo.png", mimeType: "image/png", buffer: squarePng(240, [30, 90, 160]) });
        await page.getByRole("button", { name: "Зберегти фото" }).click();
        await expect(page.locator("#main")).toBeVisible();
        await expect(page).not.toHaveURL(/\/account\//);
    });
});
