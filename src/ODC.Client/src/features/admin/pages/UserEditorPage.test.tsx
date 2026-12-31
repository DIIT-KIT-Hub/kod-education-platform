import { act, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { formatDateTime } from "@/shared/i18n/format";
import { Permissions } from "@/shared/session/session";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import {
    answerConfirm,
    choose,
    clearToastsAfterEach,
    findToast,
    ids,
    leaveFor,
    makeCatalog,
    makePosition,
    makeRoleOptions,
    makeUnitOptions,
    makeUserDetails,
    toastTone,
    userWith,
} from "@/features/admin/testing/helpers";
import { UserEditorPage } from "./UserEditorPage";

clearToastsAfterEach();

/** An HR specialist: manages accounts and their security, not roles. */
const hr = userWith(Permissions.usersView, Permissions.usersManage, Permissions.usersSecurity);

/**
 * Mocks the choices of the editor (registered after `/users/{id}`, so they win over it).
 */
function mockChoices() {
    mockApi("get", "/api/v1/users/units", makeUnitOptions());
    mockApi("get", "/api/v1/users/roles", makeRoleOptions());
    mockApi("get", "/api/v1/permissions", makeCatalog());
    mockApi("get", "/api/v1/users/{id}/sign-in-links", []);
}

/**
 * Renders the editor of an existing account.
 * @param details The account.
 * @param user The signed-in user.
 * @returns The rendered page.
 */
function renderExisting(details = makeUserDetails(), user = userWith(...Object.values(Permissions))) {
    mockApi("get", "/api/v1/users/{id}", details);
    mockApi("get", "/api/v1/members/{memberId}/absences", { absences: [], standsInFor: [], canRecord: true });
    mockChoices();
    return renderPage(<UserEditorPage />, { path: "/admin/users/:id", url: `/admin/users/${details.id}`, user });
}

/**
 * Renders the editor of a new account.
 * @param user The signed-in user.
 * @returns The rendered page.
 */
function renderNew(user = userWith(...Object.values(Permissions))) {
    mockChoices();
    return renderPage(<UserEditorPage />, { path: "/admin/users/new", user });
}

describe("UserEditorPage — absences", () => {
    it("lets a manager of the people record an absence, and hides the card from whoever only reads", async () => {
        const manager = renderExisting();
        expect(await screen.findByRole("heading", { name: "Відсутність і заступник" })).toBeInTheDocument();
        expect(await screen.findByRole("button", { name: "Записати відсутність" })).toBeInTheDocument();
        manager.unmount();

        renderExisting(makeUserDetails({ canEditAccount: false, canEditPositions: false }), userWith(Permissions.usersView));
        expect(await screen.findByRole("heading", { level: 1 })).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Відсутність і заступник" })).not.toBeInTheDocument();
    });
});

describe("UserEditorPage — a new account", () => {
    it("explains that the user activates the account from an invitation", async () => {
        renderNew();

        expect(await screen.findByText(/створюється без пароля: користувач отримає лист-запрошення/)).toBeInTheDocument();
        expect(screen.queryByText(/тимчасов/)).not.toBeInTheDocument();
    });

    it("creates an account with a position and opens it", async () => {
        const created = mockApi("post", "/api/v1/users", { id: "u-new" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Прізвище/ }), "Бондар");
        await page.user.type(screen.getByRole("textbox", { name: /Ім'я/ }), "Олег");
        await page.user.type(screen.getByRole("textbox", { name: /Електронна пошта/ }), "oleg@odc.local");
        await choose(page.user, screen.getByRole("combobox", { name: "Підрозділ" }), /Кафедра права/);
        await choose(page.user, screen.getByRole("combobox", { name: "Роль" }), "Керівник");
        await page.user.type(screen.getByRole("textbox", { name: "Назва посади" }), " Завідувач ");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        // What was typed is saved, so leaving the form asks nothing.
        expect(await navigatedTo()).toBe("/admin/users/u-new");
        expect(created[0]?.body).toEqual({
            email: "oleg@odc.local",
            lastName: "Бондар",
            firstName: "Олег",
            middleName: null,
            phoneNumber: null,
            taxNumber: null,
            positions: [{ unitId: ids.department, roleId: ids.otherRole, title: "Завідувач", isPrimary: true }],
            grantedPermissions: [],
            deniedPermissions: [],
        });
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("asks for the names and a valid e-mail", async () => {
        const created = mockApi("post", "/api/v1/users", { id: "never" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Електронна пошта/ }), "не пошта");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        expect(await screen.findByText("Вкажіть прізвище.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть ім'я.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть повну адресу, наприклад name@example.com.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("takes a taxpayer number of ten digits with its check digit only", async () => {
        const created = mockApi("post", "/api/v1/users", { id: "u-new" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Прізвище/ }), "Бондар");
        await page.user.type(screen.getByRole("textbox", { name: /Ім'я/ }), "Олег");
        await page.user.type(screen.getByRole("textbox", { name: /Електронна пошта/ }), "oleg@odc.local");
        const taxNumber = screen.getByRole("textbox", { name: /РНОКПП/ });
        await page.user.type(taxNumber, "12345");
        await choose(page.user, screen.getByRole("combobox", { name: "Підрозділ" }), /Кафедра права/);
        await choose(page.user, screen.getByRole("combobox", { name: "Роль" }), "Керівник");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        expect(await screen.findByText("РНОКПП має складатися з 10 цифр.")).toBeInTheDocument();
        expect(created).toHaveLength(0);

        await page.user.type(taxNumber, "67890");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        expect(await screen.findByText("У РНОКПП помилка: контрольна цифра не збігається. Перевірте номер.")).toBeInTheDocument();
        expect(created).toHaveLength(0);

        await page.user.type(taxNumber, "{Backspace}9");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        expect(await navigatedTo()).toBe("/admin/users/u-new");
        expect(created[0]?.body).toMatchObject({ taxNumber: "1234567899" });
    });

    it("refuses a position without a unit or role", async () => {
        const created = mockApi("post", "/api/v1/users", { id: "never" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Прізвище/ }), "Бондар");
        await page.user.type(screen.getByRole("textbox", { name: /Ім'я/ }), "Олег");
        await page.user.type(screen.getByRole("textbox", { name: /Електронна пошта/ }), "oleg@odc.local");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        await findToast("Для кожної посади оберіть підрозділ і роль.");
        expect(created).toHaveLength(0);
    });
});

describe("UserEditorPage — an existing account", () => {
    it("shows the account state and saves changes", async () => {
        const updated = mockApi("put", "/api/v1/users/{id}");
        const page = renderExisting();

        expect(await screen.findByRole("heading", { name: "Коваленко Марія Андріївна" })).toBeInTheDocument();
        expect(screen.getByText("Активний")).toBeInTheDocument();
        expect(screen.getByText("2FA увімкнено")).toBeInTheDocument();
        const phone = screen.getByRole("textbox", { name: "Телефон" });
        await page.user.clear(phone);
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Зміни збережено");
        expect(updated[0]?.body).toMatchObject({
            email: "maria@odc.local",
            phoneNumber: null,
            positions: [{ unitId: ids.department, roleId: ids.role, title: "Доцент", isPrimary: true }],
        });
    });

    it("grants and denies individual permissions on top of the roles", async () => {
        const updated = mockApi("put", "/api/v1/users/{id}");
        const page = renderExisting();

        const panel = (await screen.findByText("Індивідуальні дозволи")).closest("details") as HTMLDetailsElement;
        expect(panel.open).toBe(false);
        await page.user.click(within(panel).getByText("Індивідуальні дозволи"));
        expect(panel.open).toBe(true);
        await choose(page.user, screen.getByRole("combobox", { name: /Створення документів/ }), "Надати");
        await choose(page.user, screen.getByRole("combobox", { name: /Перегляд документів/ }), "Заборонити");
        // The folded panel would still tell how many settings differ from the roles.
        expect(within(panel.querySelector("summary") as HTMLElement).getByText("2")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await waitFor(() =>
            expect(updated[0]?.body).toMatchObject({ grantedPermissions: ["documents.create"], deniedPermissions: ["documents.view"] }),
        );
    });

    it("hides individual permissions from someone who does not manage roles", async () => {
        const permissions = mockApi("get", "/api/v1/permissions", makeCatalog());
        mockApi("get", "/api/v1/users/{id}", makeUserDetails());
        mockApi("get", "/api/v1/users/units", makeUnitOptions());
        mockApi("get", "/api/v1/users/roles", makeRoleOptions());
        mockApi("get", "/api/v1/users/{id}/sign-in-links", []);
        renderPage(<UserEditorPage />, { path: "/admin/users/:id", url: `/admin/users/${ids.user}`, user: hr });

        await screen.findByRole("heading", { name: "Коваленко Марія Андріївна" });
        expect(screen.queryByText("Індивідуальні дозволи")).not.toBeInTheDocument();
        expect(permissions).toHaveLength(0);
    });

    it("blocks an account after confirmation", async () => {
        const status = mockApi("put", "/api/v1/users/{id}/status");
        const page = renderExisting();

        // The heaviest action stands after the others.
        const block = await screen.findByRole("button", { name: "Заблокувати" });
        const sessions = screen.getByRole("button", { name: "Завершити всі сеанси" });
        expect(sessions.compareDocumentPosition(block)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
        await page.user.click(block);
        expect(await answerConfirm(page.user, "Заблокувати")).toBe("Заблокувати обліковий запис?");

        await findToast("Обліковий запис заблоковано");
        expect(status[0]?.body).toEqual({ isActive: false });
    });

    it("unblocks a blocked account", async () => {
        const status = mockApi("put", "/api/v1/users/{id}/status");
        const page = renderExisting(makeUserDetails({ isActive: false }));

        expect(await screen.findByText("Заблоковано")).toBeInTheDocument();
        const unblock = screen.getByRole("button", { name: "Розблокувати" });
        const reset = screen.getByRole("button", { name: "Скинути пароль" });
        expect(unblock.compareDocumentPosition(reset)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
        await page.user.click(unblock);
        await answerConfirm(page.user, "Розблокувати");

        await findToast("Обліковий запис розблоковано");
        expect(status[0]?.body).toEqual({ isActive: true });
    });

    it("sends the invitation again to an account awaiting activation, which has no password to reset", async () => {
        const invitation = mockApi("post", "/api/v1/users/{id}/invitations");
        const page = renderExisting(makeUserDetails({ awaitsActivation: true, twoFactorEnabled: false }));

        expect(await screen.findByText("Очікує активації")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути пароль" })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Надіслати запрошення ще раз" }));

        await findToast("Запрошення надіслано на maria@odc.local");
        expect(invitation).toHaveLength(1);
    });

    it("tells when e-mail is not configured for the invitation", async () => {
        mockApi("post", "/api/v1/users/{id}/invitations", () => problem(503, "email_unavailable", "Надсилання листів не налаштовано."));
        const page = renderExisting(makeUserDetails({ awaitsActivation: true }));

        await page.user.click(await screen.findByRole("button", { name: "Надіслати запрошення ще раз" }));

        await findToast("Надсилання листів не налаштовано.");
    });

    it("resets the password, the authenticator and the sessions after confirmations", async () => {
        const reset = mockApi("post", "/api/v1/users/{id}/password-resets");
        const authenticator = mockApi("delete", "/api/v1/users/{id}/authenticator");
        const sessions = mockApi("delete", "/api/v1/users/{id}/sessions");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Скинути пароль" }));
        expect(await answerConfirm(page.user, "Скинути пароль")).toBe("Скинути пароль?");
        await findToast("Пароль скинуто. Користувач отримає лист з інструкцією.");

        await page.user.click(screen.getByRole("button", { name: "Скинути автентифікатор" }));
        await answerConfirm(page.user, "Скинути автентифікатор");
        await findToast("Автентифікатор скинуто");

        await page.user.click(screen.getByRole("button", { name: "Завершити всі сеанси" }));
        await answerConfirm(page.user, "Завершити всі сеанси");
        await findToast("Сеанси завершено");

        expect([reset.length, authenticator.length, sessions.length]).toEqual([1, 1, 1]);
    });

    it("sends one's own address, password and authenticator to the profile (audit AUTH-01)", async () => {
        const self = { ...userWith(...Object.values(Permissions)), id: ids.user };
        renderExisting(makeUserDetails({ id: ids.user }), self);

        expect(await screen.findByRole("link", { name: "Змінити свій пароль або автентифікатор" })).toHaveAttribute(
            "href",
            "/profile/security",
        );
        expect(screen.getByRole("textbox", { name: /Електронна пошта/ })).toHaveAttribute("readonly");
        expect(screen.queryByRole("button", { name: "Скинути пароль" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути автентифікатор" })).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Завершити всі сеанси" })).toBeInTheDocument();
    });

    it("does nothing when a security action is cancelled", async () => {
        const reset = mockApi("post", "/api/v1/users/{id}/password-resets");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Скинути пароль" }));
        await answerConfirm(page.user, "Скасувати");

        expect(reset).toHaveLength(0);
    });

    it("limits a shared account to the positions of the administrator's organizations", async () => {
        renderExisting(
            makeUserDetails({
                canEditAccount: false,
                canManageSecurity: false,
                positions: [
                    makePosition(),
                    makePosition({ unitId: ids.foreignUnit, unitName: "Ліцей", isManaged: false, isPrimary: false, title: "Вчитель" }),
                ],
            }),
        );

        expect(await screen.findByText("Обліковий запис кількох організацій")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Прізвище/ })).toBeDisabled();
        expect(screen.getByText("Цю посаду змінює адміністратор організації.")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Заблокувати" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути пароль" })).not.toBeInTheDocument();
    });

    it("warns that an account without a taxpayer number cannot sign and where it is entered", async () => {
        renderExisting(makeUserDetails({ hasTaxNumber: false }));

        expect(await screen.findByText("Не може підписувати документи")).toBeInTheDocument();
        expect(screen.getByText("Без РНОКПП")).toBeInTheDocument();
        expect(screen.getByText(/Внесіть номер у поле «РНОКПП» нижче/)).toBeInTheDocument();
    });

    it("tells who enters the taxpayer number when the viewer cannot change the whole account", async () => {
        renderExisting(makeUserDetails({ hasTaxNumber: false, canEditAccount: false, canManageSecurity: false }));

        expect(await screen.findByText(/Внести номер може адміністратор усіх організацій/)).toBeInTheDocument();
    });

    it("says nothing about the taxpayer number when the account has one, even if the viewer cannot see it", async () => {
        renderExisting(makeUserDetails({ taxNumber: null, hasTaxNumber: true }));

        expect(await screen.findByRole("textbox", { name: /Прізвище/ })).toBeInTheDocument();
        expect(screen.queryByText("Не може підписувати документи")).not.toBeInTheDocument();
        expect(screen.queryByText("Без РНОКПП")).not.toBeInTheDocument();
    });

    it("shows whether the owner bound the number, and nothing of other accounts to an organization's administrator (review R2-W03)", async () => {
        renderExisting(makeUserDetails({ taxNumber: "1234567899", taxNumberConfirmed: false }), hr);

        expect(await screen.findByText("Підтвердження РНОКПП")).toBeInTheDocument();
        expect(screen.getByText("Не підтверджено: власник ще не підписав заяву")).toBeInTheDocument();
        expect(screen.queryByText("Інші облікові записи з цим РНОКПП")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Показати підписані заяви" })).not.toBeInTheDocument();
    });

    it("shows a platform administrator the other holders and the signed statements only on request (review R2-V03)", async () => {
        const confirmedAt = "2026-12-01T09:00:00Z";
        const evidence = mockApi("get", "/api/v1/signing/tax-number-evidence/{userId}", [
            {
                id: "e-1",
                confirmedAt,
                certificateIssuer: "CN=Test CA",
                certificateSerialNumber: "0A1B",
                statement: "Я, власник ключа, підтверджую РНОКПП 1234567899.",
            },
        ]);
        const page = renderExisting(
            makeUserDetails({
                taxNumber: "1234567899",
                taxNumberConfirmed: true,
                taxNumberConfirmedAt: confirmedAt,
                canReadTaxNumberEvidence: true,
                taxNumberHolders: [
                    { id: "u-twin", email: "twin@odc.local", fullName: "Двійник Петро", confirmedAt: null, organizationCode: null },
                ],
            }),
        );

        expect(await screen.findByText(`Підтверджено підписом власника ${formatDateTime(confirmedAt)}`)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Двійник Петро" })).toHaveAttribute("href", "/admin/users/u-twin");
        expect(screen.getByText(/twin@odc.local · не підтверджено/)).toBeInTheDocument();
        // Every reading is audited: nothing is read until the administrator asks.
        expect(evidence).toHaveLength(0);

        await page.user.click(screen.getByRole("button", { name: "Показати підписані заяви" }));

        expect(await screen.findByText("Я, власник ключа, підтверджую РНОКПП 1234567899.")).toBeInTheDocument();
        expect(screen.getByText("CN=Test CA")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Завантажити підпис (.p7s)" })).toBeInTheDocument();
        expect(evidence).toHaveLength(1);
    });

    it("reads the signed statements anew whenever the administrator asks, and never by itself (review R6-Z08)", async () => {
        const bound = {
            taxNumber: "1234567899",
            taxNumberConfirmed: true,
            taxNumberConfirmedAt: "2026-12-01T09:00:00Z",
            canReadTaxNumberEvidence: true,
            taxNumberHolders: [],
        };
        let details = makeUserDetails(bound);
        let statement = "Перша заява.";
        const evidence = mockApi("get", "/api/v1/signing/tax-number-evidence/{userId}", () =>
            json([
                {
                    id: "e-1",
                    confirmedAt: bound.taxNumberConfirmedAt,
                    certificateIssuer: "CN=CA",
                    certificateSerialNumber: "0A",
                    statement,
                },
            ]),
        );
        const cards = mockApi("get", "/api/v1/users/{id}", () => json(details));
        mockChoices();
        const url = `/admin/users/${details.id}`;
        const page = renderPage(<UserEditorPage />, { path: "/admin/users/:id", url, user: userWith(...Object.values(Permissions)) });
        const button = { name: "Показати підписані заяви" };

        await page.user.click(await screen.findByRole("button", button));
        expect(await screen.findByText("Перша заява.")).toBeInTheDocument();

        // A save loads every administration query again; the statements, whose reading is audited, are not among them.
        await act(() => page.queryClient.invalidateQueries({ queryKey: ["admin"] }));
        expect(cards.length).toBeGreaterThan(1);
        expect(screen.getByText("Перша заява.")).toBeInTheDocument();
        expect(evidence).toHaveLength(1);

        // The binding on the card changed: the statements read before no longer tell the current state.
        statement = "Друга заява.";
        details = makeUserDetails({ ...bound, taxNumberConfirmedAt: "2026-12-02T10:00:00Z" });
        await act(() => page.queryClient.invalidateQueries({ queryKey: ["admin"] }));
        expect(await screen.findByRole("button", button)).toBeInTheDocument();
        expect(screen.queryByText("Перша заява.")).not.toBeInTheDocument();
        expect(evidence).toHaveLength(1);
        await page.user.click(screen.getByRole("button", button));
        expect(await screen.findByText("Друга заява.")).toBeInTheDocument();
        expect(evidence).toHaveLength(2);

        // The card opened again shows nothing read before, and reads only when asked.
        await act(() => page.router.navigate("/admin/users"));
        statement = "Третя заява.";
        await act(() => page.router.navigate(url));
        await screen.findByRole("button", button);
        expect(screen.queryByText("Друга заява.")).not.toBeInTheDocument();
        expect(evidence).toHaveLength(2);
        await page.user.click(screen.getByRole("button", button));
        expect(await screen.findByText("Третя заява.")).toBeInTheDocument();
        expect(evidence).toHaveLength(3);
    });

    it("offers to read the signed statements again after a failed reading", async () => {
        let fails = true;
        const evidence = mockApi("get", "/api/v1/signing/tax-number-evidence/{userId}", () =>
            fails ? problem(500, "error", "Заяви не прочитано.") : json([]),
        );
        const page = renderExisting(makeUserDetails({ taxNumberConfirmed: false, taxNumberHolders: [], canReadTaxNumberEvidence: true }));

        await page.user.click(await screen.findByRole("button", { name: "Показати підписані заяви" }));
        await findToast("Заяви не прочитано.");
        fails = false;
        await page.user.click(await screen.findByRole("button", { name: "Показати підписані заяви" }));

        expect(await screen.findByText("Підписаних заяв немає.")).toBeInTheDocument();
        expect(evidence).toHaveLength(2);
    });

    it("hides the security actions from someone without the security permission", async () => {
        renderExisting(makeUserDetails(), userWith(Permissions.usersView, Permissions.usersManage));

        expect(await screen.findByRole("button", { name: "Заблокувати" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути пароль" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Завершити всі сеанси" })).not.toBeInTheDocument();
    });

    it("reports a refused save", async () => {
        mockApi("put", "/api/v1/users/{id}", () => problem(409, "conflict", "Адреса вже використовується."));
        const page = renderExisting();

        await page.user.clear(await screen.findByRole("textbox", { name: /Електронна пошта/ }));
        await page.user.type(screen.getByRole("textbox", { name: /Електронна пошта/ }), "busy@odc.local");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Адреса вже використовується.");
    });

    it("shows the provider an account is linked with and detaches it after a confirmation", async () => {
        const calls = mockApi("delete", "/api/v1/users/{id}/sign-in-links/{provider}");
        const { user } = renderExisting(makeUserDetails(), hr);
        const links = [{ provider: "p-1", name: "Компанія" }];
        mockApi("get", "/api/v1/users/{id}/sign-in-links", () => json(calls.length === 0 ? links : []));

        expect(await screen.findByText("Вхід через: Компанія")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Від'єднати" }));
        expect(await answerConfirm(user, "Від'єднати")).toBe("Від'єднати вхід через «Компанія»?");

        await waitFor(() => expect(screen.queryByText("Вхід через: Компанія")).not.toBeInTheDocument());
        expect(calls[0]?.path).toBe(`/api/v1/users/${ids.user}/sign-in-links/p-1`);
    });

    it("says that an account that does not exist or is out of reach is not found", async () => {
        mockApi("get", "/api/v1/users/{id}", () => problem(404, "not_found", "Користувача не знайдено."));
        mockChoices();
        renderPage(<UserEditorPage />, { path: "/admin/users/:id", url: "/admin/users/missing" });

        expect(await screen.findByText("Користувача не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До користувачів" })).toHaveAttribute("href", "/admin/users");
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
        expect(screen.getByRole("heading", { level: 1, name: "Обліковий запис" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Користувачі" })).toHaveAttribute("href", "/admin/users");
        expect(screen.queryByRole("button", { name: "Зберегти" })).not.toBeInTheDocument();
    });
});

/**
 * Fills the personal data a new account needs.
 * @param user The simulated user.
 */
async function fillPerson(user: ReturnType<typeof renderNew>["user"]): Promise<void> {
    await user.type(await screen.findByRole("textbox", { name: /Прізвище/ }), "Бондар");
    await user.type(screen.getByRole("textbox", { name: /Ім'я/ }), "Олег");
    await user.type(screen.getByRole("textbox", { name: /Електронна пошта/ }), "oleg@odc.local");
}

describe("UserEditorPage — positions of a new account", () => {
    it("starts with one position, which needs no choice of the main one, and takes it back", async () => {
        const page = renderNew();

        expect(await screen.findByRole("combobox", { name: "Підрозділ" })).toBeInTheDocument();
        expect(screen.queryByText("Посад не призначено")).not.toBeInTheDocument();
        expect(screen.queryByRole("radio", { name: "Основна" })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Прибрати посаду" }));

        expect(screen.getByText("Посад не призначено")).toBeInTheDocument();
        expect(screen.getByText("Без посади користувач не матиме доступу до розділів кабінету.")).toBeInTheDocument();
    });

    it("passes the main position on when it is taken away", async () => {
        const created = mockApi("post", "/api/v1/users", { id: "u-new" });
        const page = renderNew();

        await fillPerson(page.user);
        await page.user.click(screen.getByRole("button", { name: "Додати посаду" }));
        expect(screen.getAllByRole("radio", { name: "Основна" })).toHaveLength(2);
        await page.user.click(screen.getAllByRole("button", { name: "Прибрати посаду" })[0] as HTMLElement);
        await choose(page.user, screen.getByRole("combobox", { name: "Підрозділ" }), /Кафедра права/);
        await choose(page.user, screen.getByRole("combobox", { name: "Роль" }), "Працівник");
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        await findToast(/Обліковий запис створено/);
        expect(created[0]?.body).toMatchObject({ positions: [{ unitId: ids.department, roleId: ids.role, isPrimary: true }] });
    });

    it("makes the first position the main one and lets another take over", async () => {
        const created = mockApi("post", "/api/v1/users", { id: "u-new" });
        const page = renderNew();

        await fillPerson(page.user);
        await page.user.type(screen.getByRole("textbox", { name: /По батькові/ }), "Іванович");
        await page.user.type(screen.getByRole("textbox", { name: "Телефон" }), "+380671112233");
        await page.user.click(screen.getByRole("button", { name: "Додати посаду" }));
        const [firstUnit, secondUnit] = screen.getAllByRole("combobox", { name: "Підрозділ" });
        const [firstRole, secondRole] = screen.getAllByRole("combobox", { name: "Роль" });
        await choose(page.user, firstUnit as HTMLElement, /Кафедра права/);
        await choose(page.user, firstRole as HTMLElement, "Працівник");
        await choose(page.user, secondUnit as HTMLElement, /Ліцей/);
        await choose(page.user, secondRole as HTMLElement, "Керівник");
        const [firstPrimary, secondPrimary] = screen.getAllByRole("radio", { name: "Основна" });
        expect(firstPrimary).toBeChecked();
        expect(secondPrimary).not.toBeChecked();
        await page.user.click(secondPrimary as HTMLElement);
        expect(secondPrimary).toBeChecked();
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        await findToast(/Обліковий запис створено/);
        expect(created[0]?.body).toMatchObject({
            middleName: "Іванович",
            phoneNumber: "+380671112233",
            positions: [
                { unitId: ids.department, roleId: ids.role, title: null, isPrimary: false },
                { unitId: ids.otherOrganization, roleId: ids.otherRole, title: null, isPrimary: true },
            ],
        });
    });

    it("says in general words when creating fails without a message", async () => {
        mockApi("post", "/api/v1/users", () => problem(500, "error", ""));
        const page = renderNew();

        await fillPerson(page.user);
        await page.user.click(screen.getByRole("button", { name: "Прибрати посаду" }));
        await page.user.click(screen.getByRole("button", { name: "Створити обліковий запис" }));

        expect(await toastTone("Не вдалося виконати дію. Спробуйте ще раз.")).toBe("error");
        expect(screen.getByRole("button", { name: "Створити обліковий запис" })).toBeEnabled();
    });
});

describe("UserEditorPage — what the viewer may change", () => {
    it("marks an account without a photo or an authenticator", async () => {
        renderExisting(makeUserDetails({ photoId: null, twoFactorEnabled: false }));

        expect(await screen.findByText("Без фото")).toBeInTheDocument();
        expect(screen.getByText("2FA не налаштовано")).toBeInTheDocument();
        expect(screen.queryByText("Вхід обмежено")).not.toBeInTheDocument();
        expect(screen.queryByText("Вхід обмежено після невдалих спроб")).not.toBeInTheDocument();
    });

    it("shows until when wrong passwords and codes lock the sign-in", async () => {
        renderExisting(
            makeUserDetails({
                lockedOutUntil: "2026-12-08T10:15:00Z",
                newDevicesLockedUntil: "2026-12-08T11:30:00Z",
                secondFactorFailures: 7,
            }),
        );

        expect(await screen.findByText("Вхід обмежено")).toBeInTheDocument();
        expect(screen.getByText("Вхід обмежено після невдалих спроб")).toBeInTheDocument();
        expect(screen.getByText("Вхід заблоковано до")).toBeInTheDocument();
        expect(screen.getByText(formatDateTime("2026-12-08T10:15:00Z"))).toBeInTheDocument();
        expect(screen.getByText("Вхід з нових пристроїв заблоковано до")).toBeInTheDocument();
        expect(screen.getByText(formatDateTime("2026-12-08T11:30:00Z"))).toBeInTheDocument();
        expect(screen.getByText("Неправильних кодів поспіль")).toBeInTheDocument();
        expect(screen.getByText("7")).toBeInTheDocument();
        expect(screen.queryByText("Активацію призупинено до")).not.toBeInTheDocument();
    });

    it("lifts the lock of the sign-in on its own, only while there is one", async () => {
        const unlocked = mockApi("delete", "/api/v1/users/{id}/lockout");
        const sessions = mockApi("delete", "/api/v1/users/{id}/sessions");
        const page = renderExisting(makeUserDetails({ lockedOutUntil: "2026-12-08T10:15:00Z" }));

        await page.user.click(await screen.findByRole("button", { name: "Зняти блокування входу" }));
        expect(await answerConfirm(page.user, "Зняти блокування входу")).toBe("Зняти блокування входу?");
        await findToast("Блокування входу знято");

        expect([unlocked.length, sessions.length]).toEqual([1, 0]);
    });

    it("offers no unlock for an account nothing locks", async () => {
        renderExisting();

        expect(await screen.findByRole("button", { name: "Завершити всі сеанси" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Зняти блокування входу" })).not.toBeInTheDocument();
    });

    it("shows a paused activation and one blocked until a new invitation", async () => {
        renderExisting(makeUserDetails({ awaitsActivation: true, activationPausedUntil: "2026-12-08T12:00:00Z" }));

        expect(await screen.findByText("Активацію призупинено до")).toBeInTheDocument();
        expect(screen.getByText(formatDateTime("2026-12-08T12:00:00Z"))).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Надіслати запрошення ще раз" })).toBeInTheDocument();
    });

    it("says that an account that reached the ceiling is sent only long codes", async () => {
        renderExisting(makeUserDetails({ awaitsActivation: true, longActivationCodes: true }));

        expect(await screen.findByText("Лише довгі коди: забагато неправильних спроб")).toBeInTheDocument();
        expect(screen.getByText("Вхід обмежено")).toBeInTheDocument();
    });

    it("says that the owner has not confirmed a changed address", async () => {
        renderExisting(makeUserDetails({ emailConfirmed: false }));

        expect(await screen.findByText("Не підтверджено власником")).toBeInTheDocument();
    });

    it("says nothing of the address of an account that waits for its activation", async () => {
        renderExisting(makeUserDetails({ emailConfirmed: false, awaitsActivation: true }));

        expect(await screen.findByText("Останній вхід")).toBeInTheDocument();
        expect(screen.queryByText("Не підтверджено власником")).not.toBeInTheDocument();
    });

    it("marks the permissions that are in force now", async () => {
        renderExisting(makeUserDetails({ effectivePermissions: ["documents.view"] }));

        expect(await screen.findAllByText("Зараз діє")).toHaveLength(1);
    });

    it("shows a card to read, not a form, when neither the account nor the positions may be edited", async () => {
        renderExisting(
            makeUserDetails({
                canEditAccount: false,
                canEditPositions: false,
                canManageSecurity: false,
                phoneNumber: "+380 67 111 22 33",
                taxNumber: null,
                hasTaxNumber: true,
            }),
            userWith(Permissions.usersView),
        );

        expect(await screen.findByRole("link", { name: "+380 67 111 22 33" })).toHaveAttribute("href", "tel:+380671112233");
        expect(screen.getByRole("link", { name: "maria@odc.local" })).toHaveAttribute("href", "mailto:maria@odc.local");
        expect(screen.getByText("Прізвище").nextElementSibling).toHaveTextContent("Коваленко");
        expect(screen.getByText("РНОКПП").nextElementSibling).toHaveTextContent("Внесено, приховано");
        expect(screen.getByText("Доцент")).toBeInTheDocument();
        expect(screen.getByText("Основна")).toBeInTheDocument();
        expect(screen.queryByText("Цю посаду змінює адміністратор організації.")).not.toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Обліковий запис" })).toBeInTheDocument();
        expect(screen.queryByText("Безпека облікового запису")).not.toBeInTheDocument();
        expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Зберегти зміни" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Додати посаду" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Прибрати посаду" })).not.toBeInTheDocument();
        expect(screen.queryByText("Індивідуальні дозволи")).not.toBeInTheDocument();
        expect(screen.queryByText("Обліковий запис кількох організацій")).not.toBeInTheDocument();
        expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    });

    it("tells a reader that no taxpayer number is entered by the badge and the card, not by an advice for others", async () => {
        renderExisting(
            makeUserDetails({
                canEditAccount: false,
                canEditPositions: false,
                canManageSecurity: false,
                taxNumber: null,
                hasTaxNumber: false,
            }),
            userWith(Permissions.usersView),
        );

        expect(await screen.findByText("Без РНОКПП")).toBeInTheDocument();
        expect(screen.getByText("РНОКПП").nextElementSibling).toHaveTextContent("Не внесено");
        expect(screen.queryByText("Не може підписувати документи")).not.toBeInTheDocument();
    });

    it("lets an administrator of some organizations change the positions only and save", async () => {
        const updated = mockApi("put", "/api/v1/users/{id}");
        const page = renderExisting(makeUserDetails({ canEditAccount: false }));

        await page.user.clear(await screen.findByRole("textbox", { name: "Назва посади" }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Зміни збережено");
        expect(screen.queryByText("Індивідуальні дозволи")).not.toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({ positions: [{ unitId: ids.department, roleId: ids.role, title: null, isPrimary: true }] });
    });

    it("saves an account without the position that was taken away", async () => {
        const updated = mockApi("put", "/api/v1/users/{id}");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Прибрати посаду" }));
        expect(screen.getByText("Посад не призначено")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Зміни збережено");
        expect(updated[0]?.body).toMatchObject({ positions: [], revision: "1" });
        expect(updated[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("keeps the main position of another organization and does not let it be replaced", async () => {
        renderExisting(
            makeUserDetails({
                canEditAccount: false,
                positions: [
                    makePosition({ unitId: ids.foreignUnit, unitName: "Ліцей", isManaged: false, isPrimary: true, title: null }),
                    makePosition({ isPrimary: false }),
                ],
            }),
        );

        expect(await screen.findByText("Цю посаду змінює адміністратор організації.")).toBeInTheDocument();
        expect(screen.getByText("—")).toBeInTheDocument();
        expect(screen.getAllByText("Основна")).toHaveLength(2);
        expect(screen.getByRole("radio", { name: "Основна" })).toBeDisabled();
    });
});

describe("UserEditorPage — unsaved changes", () => {
    it("asks before the typed data is lost and stays when told to", async () => {
        const page = renderExisting();

        await page.user.type(await screen.findByRole("textbox", { name: "Телефон" }), "1");
        leaveFor(page.router, "/admin/users");
        expect(await answerConfirm(page.user, "Скасувати")).toBe("Вийти без збереження?");

        await waitFor(() => expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument());
        expect(screen.getByRole("textbox", { name: "Телефон" })).toBeInTheDocument();

        leaveFor(page.router, "/admin/users");
        await answerConfirm(page.user, "Вийти без збереження");

        expect(await navigatedTo()).toBe("/admin/users");
    });

    it("asks about a changed position too, and nothing once it is saved", async () => {
        mockApi("put", "/api/v1/users/{id}");
        const page = renderExisting();

        await page.user.type(await screen.findByRole("textbox", { name: "Назва посади" }), " кафедри");
        leaveFor(page.router, "/admin/users");
        expect(await answerConfirm(page.user, "Скасувати")).toBe("Вийти без збереження?");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        await findToast("Зміни збережено");
        await waitFor(() => expect(screen.getByRole("button", { name: "Зберегти зміни" })).toBeEnabled());
        leaveFor(page.router, "/admin/users");

        expect(await navigatedTo()).toBe("/admin/users");
    });

    it("asks nothing when nothing was changed", async () => {
        const page = renderNew();

        await screen.findByRole("textbox", { name: /Прізвище/ });
        leaveFor(page.router, "/admin/users");

        expect(await navigatedTo()).toBe("/admin/users");
    });
});

describe("UserEditorPage — failures of the account actions", () => {
    it("does not block an account when the confirmation is cancelled", async () => {
        const status = mockApi("put", "/api/v1/users/{id}/status");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Заблокувати" }));
        await answerConfirm(page.user, "Скасувати");

        expect(status).toHaveLength(0);
    });

    it("shows the server's refusal to block an account", async () => {
        mockApi("put", "/api/v1/users/{id}/status", () => problem(409, "last_admin", "Не можна заблокувати останнього адміністратора."));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Заблокувати" }));
        await answerConfirm(page.user, "Заблокувати");

        expect(await toastTone("Не можна заблокувати останнього адміністратора.")).toBe("error");
        expect(screen.getByRole("button", { name: "Заблокувати" })).toBeEnabled();
    });

    it("says in general words when resetting the authenticator fails without a message", async () => {
        mockApi("delete", "/api/v1/users/{id}/authenticator", () => problem(500, "error", ""));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Скинути автентифікатор" }));
        await answerConfirm(page.user, "Скинути автентифікатор");

        expect(await toastTone("Не вдалося виконати дію. Спробуйте ще раз.")).toBe("error");
    });

    it("offers no invitation to a blocked account that awaits activation", async () => {
        renderExisting(makeUserDetails({ awaitsActivation: true, isActive: false }));

        expect(await screen.findByText("Заблоковано")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Надіслати запрошення ще раз" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути пароль" })).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Скинути автентифікатор" })).toBeInTheDocument();
    });

    it("keeps the frame of the page when the permission catalog cannot be loaded", async () => {
        mockApi("get", "/api/v1/users/{id}", makeUserDetails());
        mockChoices();
        mockApi("get", "/api/v1/permissions", () => problem(500, "error", "Каталог дозволів недоступний."));
        renderPage(<UserEditorPage />, { path: "/admin/users/:id", url: `/admin/users/${ids.user}` });

        await findToast("Каталог дозволів недоступний.");
        expect(screen.getByRole("heading", { level: 1, name: "Обліковий запис" })).toBeInTheDocument();
        expect(screen.queryByText("Користувача не знайдено")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Зберегти зміни" })).not.toBeInTheDocument();
    });
});
