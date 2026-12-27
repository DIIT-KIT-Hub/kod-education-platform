import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem, type RecordedRequest } from "@/test/server";
import {
    answerConfirm,
    choose,
    clearToastsAfterEach,
    findToast,
    ids,
    leaveFor,
    makeAuditEntry,
    makeCatalog,
    makeRoleDetails,
    makeRoleListItem,
    openFilters,
} from "@/features/admin/testing/helpers";
import { AuditPage } from "./AuditPage";
import { RoleEditorPage } from "./RoleEditorPage";
import { RolesPage } from "./RolesPage";

clearToastsAfterEach();

/**
 * The query of the last list request.
 * @param calls The recorded calls.
 * @returns The query values.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

describe("AuditPage", () => {
    it("shows the events with their names, details, users and addresses", async () => {
        mockApi(
            "get",
            "/api/v1/audit-entries",
            makePage([
                makeAuditEntry({
                    person: { id: "u-1", fullName: "Коваленко Марія", photoId: "p-1", workplace: "Директор, Дирекція · Академія" },
                }),
                makeAuditEntry({ id: "e-2", action: "custom.unknown", userName: null, ipAddress: null, details: null }),
                makeAuditEntry({ id: "e-3", action: "custom.anonymous", userName: null, details: null }),
            ]),
        );
        renderPage(<AuditPage />, { path: "/admin/audit" });

        const signIn = (await screen.findByText("Вхід до кабінету")).closest("tr") as HTMLElement;
        expect(within(signIn).getByText("Chrome, Windows")).toBeInTheDocument();
        expect(within(signIn).getByText("Коваленко Марія Андріївна")).toBeInTheDocument();
        expect(within(signIn).getByText("10.0.0.7")).toBeInTheDocument();
        expect(within(signIn).getByText("Директор, Дирекція · Академія")).toBeInTheDocument();
        const unknown = screen.getByText("custom.unknown").closest("tr") as HTMLElement;
        expect(within(unknown).getByText("Система")).toBeInTheDocument();
        expect(within(unknown).getAllByText("—")).toHaveLength(1);
        const anonymous = screen.getByText("custom.anonymous").closest("tr") as HTMLElement;
        expect(within(anonymous).getAllByText("—")).toHaveLength(1);
    });

    it("never takes a code that matches an object member for an event name", async () => {
        mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry({ action: "constructor" })]));
        renderPage(<AuditPage />, { path: "/admin/audit" });

        expect(await screen.findByText("constructor")).toBeInTheDocument();
    });

    it("filters by category (the action prefix), dates and search", async () => {
        const calls = mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()]));
        const page = renderPage(<AuditPage />, { path: "/admin/audit", state: { view: "from=2026-11-01&to=2026-11-30" } });
        await screen.findByText("Вхід до кабінету");
        expect(lastQuery(calls)).toMatchObject({ From: "2026-11-01", To: "2026-11-30", PageSize: "10" });

        await choose(page.user, screen.getByRole("combobox", { name: "Категорія" }), "Документи");
        await waitFor(() => expect(lastQuery(calls).Action).toBe("documents."));

        await page.user.type(screen.getByRole("searchbox"), "10.0.0.7{Enter}");
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Search: "10.0.0.7", Action: "documents." }));
    });

    it("keeps the period in the panel of the filters and shows each date as a chip", async () => {
        const calls = mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()]));
        const page = renderPage(<AuditPage />, { path: "/admin/audit", state: { view: "from=2026-11-01&to=2026-11-30" } });
        await screen.findByText("Вхід до кабінету");
        expect(screen.queryByRole("group", { name: "Період" })).not.toBeInTheDocument();

        await openFilters(page.user);
        expect(screen.getByRole("group", { name: "Період" })).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Прибрати фільтр: З дати: 01.11.2026" }));

        await waitFor(() => expect(lastQuery(calls).From).toBeUndefined());
        expect(lastQuery(calls).To).toBe("2026-11-30");
        expect(screen.getByRole("button", { name: "Прибрати фільтр: По дату: 30.11.2026" })).toBeInTheDocument();
    });

    it("clears the category, the dates and the search of a log where nothing was found", async () => {
        const calls = mockApi("get", "/api/v1/audit-entries", ({ query }) =>
            Response.json(makePage(query.get("From") ? [] : [makeAuditEntry()])),
        );
        const page = renderPage(<AuditPage />, {
            path: "/admin/audit",
            state: { view: "search=ivan&from=2026-11-01&category=documents.&sortBy=occurred" },
        });

        const empty = (await screen.findByText("Подій не знайдено")).parentElement as HTMLElement;
        await page.user.click(within(empty).getByRole("button", { name: "Скинути фільтри" }));

        await waitFor(() => expect(lastQuery(calls).From).toBeUndefined());
        await waitFor(() => expect(screen.queryByText("Подій не знайдено")).not.toBeInTheDocument());
        expect(lastQuery(calls)).toMatchObject({ SortBy: "occurred", Page: "1" });
        expect(lastQuery(calls).Search).toBeUndefined();
        expect(lastQuery(calls).Action).toBeUndefined();
    });

    it("names what a change without a name of its own touched, not the command of the server", async () => {
        const change = { key: "k", state: "Modified", before: null, after: null, changed: null, person: null } as const;
        mockApi(
            "get",
            "/api/v1/audit-entries",
            makePage([
                makeAuditEntry({
                    action: "data.changed",
                    details: "SaveSomething",
                    changes: [
                        { ...change, entity: "UnitType" },
                        { ...change, entity: "UnitType", key: "k-2" },
                        { ...change, entity: "constructor" },
                        { ...change, entity: "…", state: "Truncated" },
                    ],
                }),
            ]),
        );
        const { user } = renderPage(<AuditPage />, { path: "/admin/audit" });

        expect(await screen.findByText("Тип підрозділу, constructor")).toBeInTheDocument();
        // The command stands only in the dialog with the changes, for whoever looks into them.
        expect(screen.queryByText(/SaveSomething/)).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /^Зміни/ }));
        expect((await screen.findByText(/SaveSomething/)).closest("dialog")).not.toBeNull();
    });

    it("ignores an unknown category kept in the view", async () => {
        const calls = mockApi("get", "/api/v1/audit-entries", makePage([]));
        renderPage(<AuditPage />, { path: "/admin/audit", state: { view: "category=evil." } });

        expect(await screen.findByText("Подій не знайдено")).toBeInTheDocument();
        expect(lastQuery(calls).Action).toBeUndefined();
    });

    it("sends the total of the first page with the next pages of the same filters, so the server counts once", async () => {
        // Review R5-12: the total belongs to the filters, not to the page; another filter is counted anew.
        const calls = mockApi("get", "/api/v1/audit-entries", ({ query }) =>
            json(
                makePage([makeAuditEntry({ id: `e-${query.get("Page") ?? "1"}` })], {
                    page: Number(query.get("Page") ?? "1"),
                    pageSize: 50,
                    totalCount: query.get("Action") ? 75 : 120,
                }),
            ),
        );
        const page = renderPage(<AuditPage />, { path: "/admin/audit" });
        await screen.findByText("Вхід до кабінету");
        expect(lastQuery(calls).KnownTotal).toBeUndefined();

        await page.user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Page: "2", KnownTotal: "120" }));

        await choose(page.user, screen.getByRole("combobox", { name: "Категорія" }), "Документи");
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Page: "1", Action: "documents." }));
        expect(lastQuery(calls).KnownTotal).toBeUndefined();
        await screen.findByText("1–50 з 75");

        await page.user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Page: "2", Action: "documents.", KnownTotal: "75" }));
    });

    it("sorts by the moment, the event and the trail, never by a person or an address", async () => {
        const calls = mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()]));
        const page = renderPage(<AuditPage />, {
            path: "/admin/audit",
            user: makeUser({ permissions: ["audit.view", "administration.all"] }),
        });

        for (const [title, key] of [
            ["Час", "occurred"],
            ["Подія", "event"],
            ["Журнал", "trail"],
        ] as const) {
            await page.user.click(await screen.findByRole("button", { name: title }));
            await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: key, Descending: "false" }));
        }

        expect(screen.getByRole("columnheader", { name: "Користувач" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Користувач" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "IP" })).not.toBeInTheDocument();
    });

    it("pages the changes of an entry and the fields of an entity by ten and sorts the fields", async () => {
        const fields = Object.fromEntries(Array.from({ length: 12 }, (_, index) => [`F${String(index + 1).padStart(2, "0")}`, "x"]));
        const change = { state: "Added", before: null, changed: null, person: null } as const;
        const changes = Array.from({ length: 11 }, (_, index) => ({
            ...change,
            entity: "UnitType",
            key: `k-${index + 1}`,
            after: index === 0 ? fields : { F01: "x" },
        }));
        mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry({ action: "custom.changed", changes })]));
        const page = renderPage(<AuditPage />, { path: "/admin/audit" });
        await page.user.click(await screen.findByRole("button", { name: "Зміни (11)" }));

        const dialog = (await screen.findByRole("heading", { name: "Зміни: custom.changed" })).closest("dialog") as HTMLElement;
        const first = within(dialog).getByRole("region", { name: "Тип підрозділу k-1" });
        expect(within(first).queryByRole("cell", { name: "F11" })).not.toBeInTheDocument();
        await page.user.click(within(first).getByRole("button", { name: "Поле" }));
        await page.user.click(within(first).getByRole("button", { name: "Поле" }));
        expect(within(first).getByRole("cell", { name: "F12" })).toBeInTheDocument();
        expect(within(first).queryByRole("cell", { name: "F01" })).not.toBeInTheDocument();

        expect(within(dialog).queryByRole("region", { name: "Тип підрозділу k-11" })).not.toBeInTheDocument();
        await page.user.click(within(dialog).getAllByRole("button", { name: "Наступна сторінка" }).at(-1) as HTMLElement);
        expect(within(dialog).getByRole("region", { name: "Тип підрозділу k-11" })).toBeInTheDocument();
    });

    it("lets the server count a later page opened without a total of its filters", async () => {
        const calls = mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()], { page: 3, pageSize: 50, totalCount: 120 }));
        renderPage(<AuditPage />, { path: "/admin/audit", state: { view: "page=3" } });

        await screen.findByText("Вхід до кабінету");
        expect(lastQuery(calls)).toMatchObject({ Page: "3" });
        expect(lastQuery(calls).KnownTotal).toBeUndefined();
    });

    it("lets only a platform administrator choose the trail", async () => {
        mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()]));
        const page = renderPage(<AuditPage />, { path: "/admin/audit", user: makeUser({ permissions: ["audit.view"] }) });

        await screen.findByText("Вхід до кабінету");
        await openFilters(page.user);
        expect(screen.queryByRole("combobox", { name: "Журнал" })).not.toBeInTheDocument();
        expect(screen.queryByRole("columnheader", { name: "Журнал" })).not.toBeInTheDocument();
    });

    it("offers an organization's auditor only the categories its trail holds", async () => {
        mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()]));
        const page = renderPage(<AuditPage />, { path: "/admin/audit", user: makeUser({ permissions: ["audit.view"] }) });

        await screen.findByText("Вхід до кабінету");
        await page.user.click(screen.getByRole("combobox", { name: "Категорія" }));
        expect(screen.getByRole("option", { name: "Документи" })).toBeInTheDocument();
        expect(screen.queryByRole("option", { name: "Автентифікація" })).not.toBeInTheDocument();
        expect(screen.queryByRole("option", { name: "Черга листів" })).not.toBeInTheDocument();
        // The news belong to the cabinet: their events are only in the platform's trail.
        expect(screen.queryByRole("option", { name: "Новини" })).not.toBeInTheDocument();
    });

    it("shows what an action changed: each entity before and after, the changed properties marked", async () => {
        mockApi(
            "get",
            "/api/v1/audit-entries",
            makePage([
                makeAuditEntry({
                    action: "custom.changed",
                    changes: [
                        {
                            entity: "UnitType",
                            key: "u-1",
                            state: "Modified",
                            before: { Name: "Відділ", Code: "DEPT", Description: null },
                            after: { Name: "Управління", Code: "DEPT", Description: "Опис" },
                            changed: ["Description", "Name"],
                            person: null,
                        },
                        {
                            entity: "OrganizationUnit",
                            key: "o-1",
                            state: "Added",
                            before: null,
                            after: { Name: "Кадри" },
                            changed: null,
                            person: null,
                        },
                        {
                            entity: "User",
                            key: "u-1",
                            state: "Modified",
                            before: { "Certificate.SerialNumber": "1", UpdatedAt: "а", Unknown: "x" },
                            after: { "Certificate.SerialNumber": "1", UpdatedAt: "б", Unknown: "x" },
                            changed: ["UpdatedAt"],
                            person: { id: "u-1", fullName: "Адміністратор Системний", photoId: null, workplace: "Адміністратор, Дирекція" },
                        },
                        { entity: "…", key: null, state: "Truncated", before: null, after: null, changed: null, person: null },
                    ],
                }),
                makeAuditEntry({ id: "e-2" }),
            ]),
        );
        const page = renderPage(<AuditPage />, { path: "/admin/audit" });

        expect(await screen.findAllByText("Вхід до кабінету")).toHaveLength(1);
        expect(screen.getAllByRole("button", { name: /^Зміни/ })).toHaveLength(1);
        await page.user.click(screen.getByRole("button", { name: "Зміни (4)" }));

        const dialog = (await screen.findByRole("heading", { name: "Зміни: custom.changed" })).closest("dialog") as HTMLElement;
        const unitType = within(dialog).getByRole("region", { name: "Тип підрозділу u-1" });
        expect(within(unitType).getByText("Змінено")).toBeInTheDocument();
        const name = within(unitType)
            .getByRole("cell", { name: /^Назва/ })
            .closest("tr") as HTMLElement;
        expect(within(name).getByText("Відділ")).toBeInTheDocument();
        expect(within(name).getByText("Управління")).toBeInTheDocument();
        expect(within(name).getByText("(змінено)", { exact: false })).toBeInTheDocument();
        const code = within(unitType).getByRole("cell", { name: "Код" }).closest("tr") as HTMLElement;
        expect(within(code).queryByText("(змінено)", { exact: false })).not.toBeInTheDocument();
        const rows = within(unitType)
            .getAllByRole("cell")
            .filter((cell) => cell.dataset.primary)
            .map((cell) => cell.textContent);
        expect(rows[0]).toMatch(/^Назва/);
        expect(rows[1]).toMatch(/^Опис/);
        expect(within(unitType).getByText("null")).toBeInTheDocument();
        const added = within(dialog).getByRole("region", { name: "Підрозділ o-1" });
        expect(within(added).getByText("Додано")).toBeInTheDocument();
        expect(within(added).getByText("—")).toBeInTheDocument();

        // An account stands with its person, never as "User" and an identifier.
        const account = within(dialog).getByRole("region", { name: "Обліковий запис Адміністратор Системний" });
        expect(within(account).getByText("Адміністратор, Дирекція")).toBeInTheDocument();
        expect(within(account).queryByText("u-1")).not.toBeInTheDocument();
        expect(within(account).getByRole("cell", { name: /^Змінено/ })).toBeInTheDocument();
        expect(within(account).getByRole("cell", { name: "Сертифікат: Серійний номер" })).toBeInTheDocument();
        expect(within(account).getByRole("cell", { name: "Unknown" })).toBeInTheDocument();
        expect(within(dialog).getByText("Решту змін не записано: запис завеликий.")).toBeInTheDocument();
    });

    it("offers every trail to a platform administrator", async () => {
        mockApi("get", "/api/v1/audit-entries", makePage([makeAuditEntry()]));
        const page = renderPage(<AuditPage />, {
            path: "/admin/audit",
            user: makeUser({ permissions: ["audit.view", "administration.all"] }),
        });

        await screen.findByText("Вхід до кабінету");
        await openFilters(page.user);
        expect(screen.getByRole("combobox", { name: "Журнал" })).toBeInTheDocument();
    });

    it("shows the server's message when the log cannot be loaded", async () => {
        mockApi("get", "/api/v1/audit-entries", () =>
            problem(403, "forbidden", "У Вас немає дозволу на цю дію. Якщо вона потрібна для роботи, зверніться до адміністратора."),
        );
        renderPage(<AuditPage />, { path: "/admin/audit" });

        expect(
            await screen.findByText("У Вас немає дозволу на цю дію. Якщо вона потрібна для роботи, зверніться до адміністратора."),
        ).toBeInTheDocument();
    });
});

describe("RolesPage", () => {
    it("lists the roles with their kind, counts and settings links", async () => {
        mockApi(
            "get",
            "/api/v1/roles",
            makePage([
                makeRoleListItem(),
                makeRoleListItem({ id: "r-2", code: "administrator", name: "Адміністратор", isSystem: true, isLeadership: true }),
            ]),
        );
        renderPage(<RolesPage />, { path: "/admin/roles" });

        const own = (await screen.findByRole("link", { name: /^Працівник/ })).closest("tr") as HTMLElement;
        expect(within(own).getByText("Власна")).toBeInTheDocument();
        expect(within(own).getByText("12")).toBeInTheDocument();
        expect(within(own).getAllByRole("link")).toHaveLength(1);
        expect(within(own).getByRole("link")).toHaveAttribute("href", `/admin/roles/${ids.role}`);
        const system = screen.getByRole("link", { name: /^Адміністратор/ }).closest("tr") as HTMLElement;
        expect(within(system).getByText("Системна")).toBeInTheDocument();
        expect(within(system).getByText("Керівна")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Нова роль" })).toHaveAttribute("href", "/admin/roles/new");
    });

    it("opens a role by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/roles", makePage([makeRoleListItem()]));
        const page = renderPage(<RolesPage />, { path: "/admin/roles" });

        const own = (await screen.findByRole("link", { name: /^Працівник/ })).closest("tr") as HTMLElement;
        await page.user.click(within(own).getByText("Власна"));

        expect(await navigatedTo()).toBe(`/admin/roles/${ids.role}`);
    });

    it("sorts by every column", async () => {
        const calls = mockApi("get", "/api/v1/roles", makePage([makeRoleListItem()]));
        const page = renderPage(<RolesPage />, { path: "/admin/roles" });

        for (const [title, key] of [
            ["Роль", "name"],
            ["Тип", "kind"],
            ["Дозволи", "permissions"],
            ["Користувачі", "users"],
        ] as const) {
            await page.user.click(await screen.findByRole("button", { name: title }));
            await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: key, Descending: "false" }));
        }
    });

    it("says when no role matches and clears the search", async () => {
        mockApi("get", "/api/v1/roles", ({ query }) => json(makePage(query.get("Search") ? [] : [makeRoleListItem()])));
        const page = renderPage(<RolesPage />, { path: "/admin/roles", state: { view: "search=немає" } });

        expect(await screen.findByText("Ролей не знайдено")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Скинути фільтри" }));

        expect(await screen.findByRole("link", { name: /^Працівник/ })).toBeInTheDocument();
    });

    it("has no way back to the hub for whoever has only this section", async () => {
        mockApi("get", "/api/v1/roles", makePage([makeRoleListItem()]));
        renderPage(<RolesPage />, { path: "/admin/roles", user: makeUser({ permissions: ["roles.manage"] }) });

        await screen.findByRole("link", { name: /^Працівник/ });
        expect(screen.queryByRole("link", { name: "Адміністрування" })).not.toBeInTheDocument();
    });
});

describe("RoleEditorPage", () => {
    /**
     * Renders the editor of a new role.
     * @returns The rendered page.
     */
    function renderNew() {
        mockApi("get", "/api/v1/permissions", makeCatalog());
        return renderPage(<RoleEditorPage />, { path: "/admin/roles/new" });
    }

    /**
     * Renders the editor of an existing role.
     * @param role The role.
     * @returns The rendered page.
     */
    function renderExisting(role = makeRoleDetails()) {
        mockApi("get", "/api/v1/permissions", makeCatalog());
        mockApi("get", "/api/v1/roles/{id}", role);
        return renderPage(<RoleEditorPage />, { path: "/admin/roles/:id", url: `/admin/roles/${role.id}` });
    }

    it("creates a role with its code, name and the ticked permissions", async () => {
        const created = mockApi("post", "/api/v1/roles", { id: "r-new" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Код/ }), "project-manager");
        await page.user.type(screen.getByRole("textbox", { name: /Назва/ }), " Керівник проєкту ");
        await page.user.click(screen.getByRole("checkbox", { name: /Створення документів/ }));
        await page.user.click(screen.getByRole("checkbox", { name: /users\.manage/ }));
        await page.user.click(screen.getByRole("checkbox", { name: /Керівна посада/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await findToast("Роль збережено");
        expect(await navigatedTo()).toBe("/admin/roles");
        expect(created[0]?.body).toEqual({
            code: "project-manager",
            name: "Керівник проєкту",
            description: null,
            isLeadership: true,
            permissions: ["documents.create", "users.manage"],
        });
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("checks the code and the name", async () => {
        const created = mockApi("post", "/api/v1/roles", { id: "never" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Код/ }), "Менеджер Проєкту");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Лише малі латинські літери, цифри та «-».")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть назву ролі.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("edits a role with its permissions but without changing its code", async () => {
        const updated = mockApi("put", "/api/v1/roles/{id}");
        const page = renderExisting();

        expect(await screen.findByRole("checkbox", { name: /Перегляд документів/ })).toBeChecked();
        expect(screen.queryByRole("textbox", { name: /Код/ })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("checkbox", { name: /Перегляд документів/ }));
        await page.user.click(screen.getByRole("checkbox", { name: /Перегляд користувачів/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await navigatedTo()).toBe("/admin/roles");
        expect(updated[0]?.body).toMatchObject({ name: "Працівник", description: "Звичайна посада", permissions: ["users.view"] });
    });

    it("asks before a ticked permission is lost, but not when it was put back", async () => {
        const page = renderExisting();

        const permission = await screen.findByRole("checkbox", { name: /Створення документів/ });
        await page.user.click(permission);
        leaveFor(page.router, "/admin/roles");
        expect(await answerConfirm(page.user, "Скасувати")).toBe("Вийти без збереження?");

        await page.user.click(permission);
        leaveFor(page.router, "/admin/roles");
        expect(await navigatedTo()).toBe("/admin/roles");
    });

    it("says that the administrator's role has every permission instead of a list nobody can change", async () => {
        renderExisting(makeRoleDetails({ isSystem: true, isAdministrator: true, name: "Адміністратор", permissions: [] }));

        expect(await screen.findByText("Системний адміністратор завжди має всі дозволи.")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Дозволи" })).not.toBeInTheDocument();
        expect(screen.queryByRole("checkbox", { name: /Перегляд документів/ })).not.toBeInTheDocument();
        expect(screen.getByRole("checkbox", { name: /Керівна посада/ })).toBeEnabled();
        expect(screen.queryByRole("button", { name: "Видалити роль" })).not.toBeInTheDocument();
    });

    it("does not delete a role that people hold", async () => {
        renderExisting(makeRoleDetails({ userCount: 3 }));

        expect(await screen.findByRole("button", { name: "Видалити роль" })).toBeDisabled();
        expect(screen.getByText("Роль можна видалити, коли її не має жоден користувач у жодній організації.")).toBeInTheDocument();
    });

    it("deletes an unused role after confirmation", async () => {
        const deleted = mockApi("delete", "/api/v1/roles/{id}");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Видалити роль" }));
        expect(await answerConfirm(page.user, "Видалити")).toBe("Видалити роль?");

        expect(await navigatedTo()).toBe("/admin/roles");
        expect(deleted).toHaveLength(1);
    });

    it("keeps the form and what was typed when a background refresh fails", async () => {
        const page = renderExisting();
        const name = await screen.findByRole("textbox", { name: /Назва/ });
        await page.user.clear(name);
        await page.user.type(name, "Нова назва");

        mockApi("get", "/api/v1/roles/{id}", () => problem(500, "error", "Сервер не відповів."));
        await page.queryClient.invalidateQueries();

        await findToast("Сервер не відповів.");
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Нова назва");
    });

    it("reports a refused save", async () => {
        mockApi("put", "/api/v1/roles/{id}", () => problem(409, "conflict", "Роль із такою назвою вже існує."));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Зберегти" }));

        await findToast("Роль із такою назвою вже існує.");
    });

    it("says that a role that does not exist is not found", async () => {
        mockApi("get", "/api/v1/permissions", makeCatalog());
        mockApi("get", "/api/v1/roles/{id}", () => problem(404, "not_found", "Роль не знайдено."));
        renderPage(<RoleEditorPage />, { path: "/admin/roles/:id", url: "/admin/roles/missing" });

        expect(await screen.findByText("Роль не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До ролей" })).toHaveAttribute("href", "/admin/roles");
    });
});
