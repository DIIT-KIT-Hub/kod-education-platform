import { randomBytes } from "node:crypto";
import { accounts, callApi } from "./support/accounts";
import { choose, mailTo, search } from "./support/admin-helpers";
import { expect, signInPage, test } from "./support/fixtures";
import { expectPlace } from "./support/places";
import { codeFromMail } from "./support/mail";

/**
 * The administration pages for the platform administrator: people, the import, roles, unit types, units, organizations
 * and the audit log. Everything created here has a unique name; the demo organizations are never changed.
 */
test.describe("administration", () => {
    test("a person is created, invited, blocked, unblocked and has the password reset", async ({ page, browser, problems }) => {
        void problems;
        test.setTimeout(120_000);
        const suffix = randomBytes(3).toString("hex");
        const email = `e2e.person.${suffix}@odc.local`;
        const lastName = `Тестенко${suffix}`;
        await signInPage(page, accounts.admin);

        await page.goto("/admin/users/new");
        await page.getByRole("textbox", { name: /^Прізвище/ }).fill(lastName);
        await page.getByRole("textbox", { name: /^Ім'я/ }).fill("Андрій");
        await page.getByRole("textbox", { name: /^Електронна пошта/ }).fill(email);
        await choose(page, "Підрозділ", /Відділ кадрів/);
        await choose(page, "Роль", "Фахівець з персоналу");
        await page.getByRole("textbox", { name: "Назва посади" }).fill("Інспектор e2e");
        const created = Date.now();
        await page.getByRole("button", { name: "Створити обліковий запис" }).click();
        await expect(page.getByText("Обліковий запис створено.")).toBeVisible();
        await expectPlace(page, /\/admin\/users\/[0-9a-f-]{36}$/);
        // The address bar shows only the section, never the person's identifier.
        await expect(page).toHaveURL(/\/admin\/users$/);
        await expect(page.getByText("Очікує активації")).toBeVisible();

        // The invitation lands in the mailbox.
        expect(await mailTo(email, created)).toContain(email);

        // The list finds the person and the card opens from it.
        await page.goto("/admin/users");
        await search(page, "Прізвище або пошта", email);
        const row = page.getByRole("row", { name: new RegExp(lastName) });
        await expect(row).toBeVisible();
        await expect(row).toContainText("Інспектор e2e");
        await row.getByRole("link", { name: new RegExp(lastName) }).click();
        await expect(page.getByRole("heading", { name: new RegExp(lastName) })).toBeVisible({ timeout: 40_000 });
        await expect(page.getByRole("textbox", { name: /^Електронна пошта/ })).toHaveValue(email);

        // An invitation can be sent again while the account awaits activation.
        const again = Date.now();
        await page.getByRole("button", { name: "Надіслати запрошення ще раз" }).click();
        await expect(page.getByText(`Запрошення надіслано на ${email}`)).toBeVisible();
        expect(await mailTo(email, again)).toContain(email);

        // The person activates the account in a browser of their own (through the API: the pages are tested elsewhere).
        const owner = await browser.newContext();
        const asked = Date.now();
        expect((await callApi(owner.request, "POST", "/api/v1/auth/activation", { email })).status).toBeLessThan(300);
        const code = await codeFromMail(email, asked);
        expect((await callApi(owner.request, "POST", "/api/v1/auth/activation/code", { code })).status).toBeLessThan(300);
        const password = `Act-${randomBytes(9).toString("base64url")}-4Z`;
        expect((await callApi(owner.request, "POST", "/api/v1/auth/activation/password", { newPassword: password })).status).toBeLessThan(
            300,
        );
        await owner.close();

        // Blocking and unblocking.
        await page.reload();
        await expect(page.getByText("Очікує активації")).toHaveCount(0);
        await page.getByRole("button", { name: "Заблокувати", exact: true }).click();
        await page.getByRole("dialog", { name: "Заблокувати обліковий запис?" }).getByRole("button", { name: "Заблокувати" }).click();
        await expect(page.getByText("Обліковий запис заблоковано", { exact: true })).toBeVisible();
        await expect(page.getByText("Заблоковано", { exact: true })).toBeVisible();
        await page.getByRole("button", { name: "Розблокувати", exact: true }).click();
        await page.getByRole("dialog", { name: "Розблокувати обліковий запис?" }).getByRole("button", { name: "Розблокувати" }).click();
        await expect(page.getByText("Обліковий запис розблоковано", { exact: true })).toBeVisible();
        await expect(page.getByText("Активний", { exact: true })).toBeVisible();

        // Resetting the password sends the owner back through the activation.
        const reset = Date.now();
        await page.getByRole("button", { name: "Скинути пароль", exact: true }).click();
        await page.getByRole("dialog", { name: "Скинути пароль?" }).getByRole("button", { name: "Скинути пароль" }).click();
        await expect(page.getByText("Пароль скинуто.")).toBeVisible();
        await expect(page.getByText("Очікує активації")).toBeVisible();
        expect(await mailTo(email, reset)).toContain(email);
    });

    test("the import offers templates, refuses a wrong file and creates people from a right one", async ({ page, problems }) => {
        void problems;
        problems.allow(/400/);
        const suffix = randomBytes(3).toString("hex");
        const email = `e2e.import.${suffix}@odc.local`;
        await signInPage(page, accounts.admin);
        await page.goto("/admin/users/import");

        // Both templates download.
        for (const [format, extension] of [
            ["XLSX", "xlsx"],
            ["CSV", "csv"],
        ] as const) {
            const download = page.waitForEvent("download");
            await page.getByRole("button", { name: format, exact: true }).first().click();
            expect((await download).suggestedFilename()).toContain(extension);
            await expect(page.getByText(`Шаблон users-import-template.${extension} завантажено.`)).toBeVisible();
        }

        // A file that is no table is refused with its message. The check runs in the background, so its end is waited for longer.
        const checked = { timeout: 30_000 };
        const file = page.locator("input[type=file]");
        await file.setInputFiles({ name: "wrong.csv", mimeType: "text/csv", buffer: Buffer.from("це не таблиця імпорту") });
        await page.getByRole("button", { name: "Перевірити" }).click();
        await expect(
            page.getByText("У файлі немає обов'язкових стовпців: Email, Прізвище, Ім'я. Додайте їх або візьміть шаблон."),
        ).toBeVisible(checked);
        await expect(page.getByRole("button", { name: /^Імпортувати/ })).toHaveCount(0);
        await page.getByRole("button", { name: "Обрати інший файл" }).click();

        // A table with an unknown unit and role reports errors by row and cannot be imported.
        const header = "Email;Прізвище;Ім'я;По батькові;Телефон;Код підрозділу;Код ролі;Посада;Статус";
        await file.setInputFiles({
            name: "bad.csv",
            mimeType: "text/csv",
            buffer: Buffer.from(`${header}\n${email};Імпортенко${suffix};Ігор;;;NO-SUCH-UNIT-${suffix};no-such-role;Посада;активний\n`),
        });
        await page.getByRole("button", { name: "Перевірити" }).click();
        await expect(page.getByRole("heading", { name: "Файл треба виправити" })).toBeVisible(checked);
        await expect(page.getByText(/Знайдено помилок: \d+/).first()).toBeVisible();
        await expect(page.getByRole("table", { name: "Помилки імпорту" })).toContainText(email);
        await expect(page.getByRole("button", { name: /^Імпортувати/ })).toHaveCount(0);
        const problemsFile = page.waitForEvent("download");
        await page.getByRole("button", { name: "Завантажити помилки (Excel)" }).click();
        expect((await problemsFile).suggestedFilename()).toContain("xlsx");
        await page.getByRole("button", { name: "Обрати інший файл" }).click();

        // A right table is checked and then imported.
        await file.setInputFiles({
            name: "good.csv",
            mimeType: "text/csv",
            buffer: Buffer.from(`${header}\n${email};Імпортенко${suffix};Ігор;;;HR;hr-specialist;Інспектор імпорту;активний\n`),
        });
        await page.getByRole("button", { name: "Перевірити" }).click();
        await expect(page.getByRole("heading", { name: "Файл перевірено" })).toBeVisible(checked);

        // A closed page loses nothing: the import waits in «Файли та імпорт» and is confirmed there.
        await page.goto("/exchange");
        await page.getByRole("link", { name: "Імпорт", exact: true }).click();
        await page.getByRole("link", { name: "good.csv" }).first().click();
        await page.getByRole("button", { name: "Імпортувати 1 запис" }).click();
        await expect(page.getByRole("heading", { name: "Імпорт виконано" })).toBeVisible(checked);

        await page.goto("/admin/users");
        await search(page, "Прізвище або пошта", email);
        await expect(page.getByRole("row", { name: new RegExp(`Імпортенко${suffix}`) })).toContainText("Інспектор імпорту");
    });

    test("a role is created with permissions, edited and deleted", async ({ page, problems }) => {
        void problems;
        const suffix = randomBytes(3).toString("hex");
        const name = `Тестова роль ${suffix}`;
        const renamed = `Змінена роль ${suffix}`;
        await signInPage(page, accounts.admin);

        await page.goto("/admin/roles");
        await page.getByRole("link", { name: "Нова роль" }).click();
        await page.getByRole("textbox", { name: /^Код/ }).fill(`e2e-${suffix}`);
        await page.getByRole("textbox", { name: /^Назва/ }).fill(name);
        await page.getByRole("textbox", { name: "Опис" }).fill("Роль для наскрізного тесту");
        const permissions = page.locator("fieldset input[type=checkbox]");
        for (const index of [0, 1, 2]) {
            await permissions.nth(index).check({ force: true });
        }

        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        await expect(page.getByText("Роль збережено")).toBeVisible();
        await expect(page).toHaveURL(/\/admin\/roles$/);

        await search(page, "Назва або код ролі", suffix);
        const row = page.getByRole("row", { name: new RegExp(name) });
        await expect(row).toBeVisible();
        await expect(row.getByRole("cell").nth(3)).toHaveText("3");

        // Edit: another name and one permission less.
        await row.getByRole("link", { name }).click();
        await expect(page.getByRole("heading", { name })).toBeVisible();
        await page.locator("fieldset input[type=checkbox]").nth(2).uncheck({ force: true });
        await page.getByRole("textbox", { name: /^Назва/ }).fill(renamed);
        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        await expect(page.getByText("Роль збережено")).toBeVisible();
        await search(page, "Назва або код ролі", suffix);
        const changed = page.getByRole("row", { name: new RegExp(renamed) });
        await expect(changed.getByRole("cell").nth(3)).toHaveText("2");

        // Delete.
        await changed.getByRole("link", { name: renamed }).click();
        await page.getByRole("button", { name: "Видалити роль" }).click();
        await page.getByRole("dialog", { name: "Видалити роль?" }).getByRole("button", { name: "Видалити" }).click();
        await expect(page.getByText("Роль видалено")).toBeVisible();
        await search(page, "Назва або код ролі", suffix);
        await expect(page.getByText("Ролей не знайдено")).toBeVisible();
    });

    test("a unit type and a unit are created, renamed and the type is deleted", async ({ page, problems }) => {
        void problems;
        const suffix = randomBytes(3).toString("hex");
        const typeName = `Тип e2e ${suffix}`;
        const unitName = `Підрозділ e2e ${suffix}`;
        await signInPage(page, accounts.admin);

        // The unit type: create, rename, delete.
        await page.goto("/admin/unit-types/new");
        await page.getByRole("textbox", { name: /^Назва/ }).fill(typeName);
        await page.getByRole("textbox", { name: /^Код/ }).fill(`T${suffix}`);
        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        await expect(page.getByText("Тип підрозділу збережено")).toBeVisible();
        await expect(page).toHaveURL(/\/admin\/unit-types$/);
        await page.getByRole("link", { name: typeName }).click();
        await page.getByRole("textbox", { name: /^Назва/ }).fill(`${typeName} (змінено)`);
        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        await expect(page.getByText("Тип підрозділу збережено")).toBeVisible();
        await expect(page.getByRole("link", { name: `${typeName} (змінено)` })).toBeVisible();
        await page.getByRole("link", { name: `${typeName} (змінено)` }).click();
        await page.getByRole("button", { name: "Видалити тип" }).click();
        await page.getByRole("dialog", { name: "Видалити тип підрозділу?" }).getByRole("button", { name: "Видалити" }).click();
        await expect(page.getByText("Тип підрозділу видалено")).toBeVisible();
        await expect(page.getByRole("link", { name: `${typeName} (змінено)` })).toHaveCount(0);

        // The unit under the root of ORG: create and rename (the product has no way to delete a unit, so it is made inactive).
        await page.goto("/admin/units/new");
        await page.getByRole("textbox", { name: /^Повна назва/ }).fill(unitName);
        await page.getByRole("textbox", { name: /^Код/ }).fill(`U${suffix}`);
        await choose(page, "Тип", /^Відділ$/);
        await choose(page, "Батьківський підрозділ", /Моя організація/);
        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        await expect(page.getByText("Підрозділ збережено")).toBeVisible();
        await expect(page).toHaveURL(/\/admin\/units$/);
        await search(page, "Назва або код", suffix);
        const row = page.getByRole("row", { name: new RegExp(unitName) });
        await expect(row).toContainText("Моя організація");
        await row.getByRole("link", { name: unitName }).click();
        await page.getByRole("textbox", { name: /^Повна назва/ }).fill(`${unitName} (змінено)`);
        await page.getByRole("checkbox", { name: /^Активний/ }).uncheck({ force: true });
        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        await expect(page.getByText("Підрозділ збережено")).toBeVisible();
        await search(page, "Назва або код", suffix);
        const changed = page.getByRole("row", { name: new RegExp(`${unitName} \\(змінено\\)`) });
        await expect(changed).toContainText("Неактивний");
    });

    test("an organization is created, suspended, resumed and deleted", async ({ page, problems }) => {
        void problems;
        test.setTimeout(300_000);
        const suffix = randomBytes(3).toString("hex");
        const code = `E2E${suffix}`.toUpperCase();
        const name = `Організація e2e ${suffix}`;
        await signInPage(page, accounts.admin);

        await page.goto("/admin/units/new?top=true");
        await page.getByRole("textbox", { name: /^Повна назва/ }).fill(name);
        await page.getByRole("textbox", { name: /^Код/ }).fill(code);
        await page.getByRole("button", { name: "Зберегти", exact: true }).click();
        // The request only registers the organization: its page follows the creation in the background until it works
        // (creating the database takes a while on a busy server).
        await expectPlace(page, `/admin/organizations/${code}`);
        await expect(page.getByRole("heading", { name })).toBeVisible();
        await expect(page.getByText("Працює").first()).toBeVisible({ timeout: 150_000 });

        await page.goto("/admin/organizations");
        // The registry only lists the organizations; the actions are on the page of one.
        await page.getByRole("link", { name }).click();
        await expectPlace(page, `/admin/organizations/${code}`);
        await expect(page.getByRole("heading", { name })).toBeVisible();

        await page.getByRole("button", { name: "Призупинити" }).click();
        await page
            .getByRole("dialog", { name: `Призупинити «${name}»?` })
            .getByRole("button", { name: "Призупинити" })
            .click();
        await expect(page.getByText(`Організацію «${name}» призупинено`)).toBeVisible();
        await expect(page.getByText("Призупинена").first()).toBeVisible();

        await page.getByRole("button", { name: "Відновити" }).click();
        await expect(page.getByText(`Організація «${name}» знову працює`)).toBeVisible();
        await expect(page.getByRole("button", { name: "Призупинити" })).toBeVisible();

        await page.getByRole("button", { name: "Призупинити" }).click();
        await page
            .getByRole("dialog", { name: `Призупинити «${name}»?` })
            .getByRole("button", { name: "Призупинити" })
            .click();
        await expect(page.getByRole("button", { name: "Видалити" })).toBeVisible();

        // Deleting needs the code typed again, and waits for the days of grace unless it is asked for at once.
        await page.getByRole("button", { name: "Видалити" }).click();
        const dialog = page.getByRole("dialog", { name: "Видалити організацію назавжди?" });
        await expect(dialog.getByRole("button", { name: "Призначити видалення" })).toBeDisabled();
        await dialog.getByRole("textbox").fill(code);
        await expect(dialog.getByRole("button", { name: "Призначити видалення" })).toBeEnabled();
        await dialog.getByRole("checkbox", { name: /Видалити зараз/ }).check();
        await dialog.getByRole("button", { name: "Видалити назавжди" }).click();
        await expect(page).toHaveURL(/\/admin\/organizations$/, { timeout: 150_000 });
        await expect(page.getByRole("link", { name })).toHaveCount(0);
    });

    test("the audit log shows the actions and filters them by category", async ({ page, problems }) => {
        void problems;
        const suffix = randomBytes(3).toString("hex");
        const name = `Аудит роль ${suffix}`;
        await signInPage(page, accounts.admin);

        const permissions = await callApi(page.request, "GET", "/api/v1/permissions");
        const first = (permissions.body as unknown as { code: string }[])[0]?.code ?? "documents.view";
        const made = await callApi(page.request, "POST", "/api/v1/roles", {
            code: `audit-${suffix}`,
            name,
            description: null,
            isLeadership: false,
            permissions: [first],
        });
        expect(made.status, JSON.stringify(made.body)).toBeLessThan(300);

        await page.goto("/admin/audit");
        await search(page, "Користувач або IP", suffix);
        const entry = page.getByRole("row", { name: new RegExp(name) });
        await expect(entry).toContainText("Роль змінено");

        // A category that does not hold the action hides it; the right one shows it.
        await choose(page, "Категорія", "Документи");
        await expect(page.getByText("Подій не знайдено")).toBeVisible();
        await choose(page, "Категорія", "Ролі");
        await expect(entry).toBeVisible();
        await choose(page, "Категорія", "Усі події");
        await expect(entry).toBeVisible();

        // The page of the entry keeps what the action changed: the new role after the save, nothing before it.
        await entry.getByRole("link", { name: "Роль змінено" }).click();
        await expect(page.getByRole("heading", { level: 1, name: "Роль змінено" })).toBeVisible();
        const role = page.getByRole("region", { name: /^Роль / });
        await expect(role).toContainText("Додано");
        await expect(role.getByRole("row", { name: /^Назва / })).toContainText(name);
        await page.goBack();
        await expect(entry).toBeVisible();

        // The role goes away and the log says so.
        const roles = await callApi(page.request, "GET", `/api/v1/roles?search=${suffix}`);
        const id = (roles.body as unknown as { items: { id: string }[] }).items[0]?.id;
        expect((await callApi(page.request, "DELETE", `/api/v1/roles/${id}`)).status).toBeLessThan(300);
        await page.reload();
        await search(page, "Користувач або IP", suffix);
        await expect(page.getByRole("row", { name: new RegExp(`Видалено роль «${name}»`) })).toContainText("Роль видалено");
    });
});
