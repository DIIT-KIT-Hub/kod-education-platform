import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage, type RenderOptions } from "@/test/render";
import { captureDownloads } from "@/test/downloads";
import { file, mockApi, problem, type RecordedRequest } from "@/test/server";
import { formatDateTime } from "@/shared/i18n/format";
import { Permissions } from "@/shared/session/session";
import {
    choose,
    ids,
    makeRoleOptions,
    makeUnitOptions,
    makeUserListItem,
    openFilters,
    optionsOf,
    userWith,
    viewOf,
} from "@/features/admin/testing/helpers";
import { UsersPage } from "./UsersPage";

/**
 * Mocks the endpoints of the page.
 * @param page The page of users (or a status code / responder).
 * @returns The recorded requests of the list, the units and the roles.
 */
function mockUsers(page: Parameters<typeof mockApi>[2] = makePage([makeUserListItem()])) {
    return {
        users: mockApi("get", "/api/v1/users", page),
        units: mockApi("get", "/api/v1/users/units", makeUnitOptions()),
        roles: mockApi("get", "/api/v1/users/roles", makeRoleOptions()),
    };
}

/**
 * Renders the user list.
 * @param options The render options (user, history state, address).
 * @returns The rendered page.
 */
function renderUsers(options: RenderOptions = {}) {
    return renderPage(<UsersPage />, { path: "/admin/users", ...options });
}

/**
 * The query of the last list request.
 * @param calls The recorded list requests.
 * @returns The query values as an object.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

/**
 * The row of a user in the table.
 * @param name The full name.
 * @returns The row.
 */
function rowOf(name: string): HTMLElement {
    return screen.getByRole("link", { name }).closest("tr") as HTMLElement;
}

describe("UsersPage", () => {
    it("asks for the first page of all users and the filter choices", async () => {
        const calls = mockUsers();
        renderUsers();

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(lastQuery(calls.users)).toEqual({ Page: "1", PageSize: "10", Descending: "false", Status: "All" });
        expect(calls.units[0]?.query.get("manage")).toBe("false");
        expect(calls.roles).toHaveLength(1);
    });

    it("lets a platform administrator find the holders of a whole taxpayer number, kept out of every address (reviews R2-V03, R2-Z01)", async () => {
        const calls = mockUsers();
        const searches = mockApi("post", "/api/v1/users/searches", makePage([makeUserListItem({ fullName: "Власник Номера" })]));
        const page = renderUsers({
            user: userWith(Permissions.administrationAll, Permissions.usersView),
            state: { view: `search=ivan&status=Active&unit=${ids.department}&role=${ids.role}&sortBy=email&descending=true` },
        });

        await openFilters(page.user);
        const field = screen.getByRole("searchbox", { name: "РНОКПП" });
        await page.user.type(field, "12345{Enter}");
        expect(searches).toHaveLength(0);

        await page.user.type(field, "67899{Enter}");
        expect(await screen.findByRole("link", { name: "Власник Номера" })).toBeInTheDocument();
        expect(searches.at(-1)?.body).toEqual({
            taxNumber: "1234567899",
            search: "ivan",
            status: "Active",
            unitId: ids.department,
            roleId: ids.role,
            page: 1,
            pageSize: 10,
            sortBy: "email",
            descending: true,
        });
        expect(searches.at(-1)?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");

        // The number is in no address: not of the requests, not of the page or its history entry.
        expect([...searches, ...calls.users].every((call) => !call.query.toString().includes("1234567899"))).toBe(true);
        expect(JSON.stringify(page.router.state.location)).not.toContain("1234567899");
    });

    it("starts the list anew from its first page when the taxpayer number filter changes (review R6-Z02)", async () => {
        const calls = mockUsers(makePage([makeUserListItem()], { page: 2, totalCount: 45 }));
        const searches = mockApi("post", "/api/v1/users/searches", makePage([makeUserListItem({ fullName: "Власник Номера" })]));
        const page = renderUsers({
            user: userWith(Permissions.administrationAll, Permissions.usersView),
            state: { view: "page=2" },
        });
        await waitFor(() => expect(lastQuery(calls.users).Page).toBe("2"));

        // A part of a number filters nothing yet, so the page stays.
        await openFilters(page.user);
        const field = screen.getByRole("searchbox", { name: "РНОКПП" });
        await page.user.type(field, "12345{Enter}");
        expect(viewOf(page.router).get("page")).toBe("2");

        await page.user.type(field, "67899{Enter}");
        await waitFor(() => expect(searches.at(-1)?.body).toMatchObject({ taxNumber: "1234567899", page: 1 }));
        expect(viewOf(page.router).has("page")).toBe(false);
    });

    it("exports the holders of a taxpayer number with a POST, the number only in its body (review R2-Z01)", async () => {
        mockUsers();
        mockApi("post", "/api/v1/users/searches", makePage([makeUserListItem({ fullName: "Власник Номера" })]));
        const saved = captureDownloads();
        const byAddress = mockApi("get", "/api/v1/user-exports", () => file("users.csv"));
        const exports = mockApi("post", "/api/v1/user-exports", () => file("users-20261109-1000.csv"));
        const { user } = renderUsers({
            user: userWith(Permissions.administrationAll, Permissions.usersView, Permissions.usersExport),
            state: { view: "status=Blocked" },
        });

        await openFilters(user);
        await user.type(screen.getByRole("searchbox", { name: "РНОКПП" }), "1234567899{Enter}");
        await screen.findByRole("link", { name: "Власник Номера" });
        await user.click(screen.getByRole("button", { name: "Експорт CSV" }));

        expect(await screen.findByText("Експорт завершено: файл users-20261109-1000.csv завантажено.")).toBeInTheDocument();
        expect(exports.map(({ body }) => body)).toEqual([
            { taxNumber: "1234567899", format: "Csv", search: null, status: "Blocked", unitId: null, roleId: null },
        ]);
        expect(exports[0]?.query.size).toBe(0);
        expect(byAddress).toHaveLength(0);
        expect(saved.map(({ name }) => name)).toEqual(["users-20261109-1000.csv"]);
    });

    it("offers no taxpayer number filter to an organization's administrator", async () => {
        mockUsers();
        const { user } = renderUsers({ user: userWith(Permissions.usersView) });

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        await openFilters(user);
        expect(screen.getByRole("combobox", { name: "Підрозділ" })).toBeInTheDocument();
        expect(screen.queryByRole("searchbox", { name: "РНОКПП" })).not.toBeInTheDocument();
    });

    it("shows a user row with the name, e-mail, position, unit, last sign-in and links to the account", async () => {
        mockUsers();
        renderUsers();

        const link = await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(link).toHaveAttribute("href", `/admin/users/${ids.user}`);
        const row = rowOf("Коваленко Марія Андріївна");
        expect(within(row).getByText("maria@odc.local")).toBeInTheDocument();
        expect(within(row).getByText("Доцент")).toBeInTheDocument();
        expect(within(row).getByText("Кафедра права")).toBeInTheDocument();
        expect(within(row).getByText(formatDateTime("2026-11-01T08:30:00Z"))).toBeInTheDocument();
        expect(within(row).getByText("Активний")).toBeInTheDocument();
        expect(within(row).queryByText("Без 2FA")).not.toBeInTheDocument();
        // The name is the way in: no second link to the same place.
        expect(within(row).getAllByRole("link")).toEqual([link]);
    });

    it("opens a user by a press anywhere in the row", async () => {
        mockUsers();
        const { user } = renderUsers();

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        await user.click(within(rowOf("Коваленко Марія Андріївна")).getByText("Доцент"));

        expect(await navigatedTo()).toBe(`/admin/users/${ids.user}`);
    });

    it("shows a dash for a user without a position", async () => {
        mockUsers(makePage([makeUserListItem({ position: null, unit: null })]));
        renderUsers();

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(within(rowOf("Коваленко Марія Андріївна")).getByText("—")).toBeInTheDocument();
        expect(screen.queryByText("Кафедра права")).not.toBeInTheDocument();
    });

    it("marks blocked, locked out, awaiting and active accounts and the missing authenticator", async () => {
        const users: Schemas["UserListItemDto"][] = [
            makeUserListItem({ id: "a", fullName: "Заблокований", isActive: false, isLockedOut: true }),
            makeUserListItem({ id: "b", fullName: "Тимчасовий", isLockedOut: true }),
            makeUserListItem({ id: "c", fullName: "Новенький", awaitsActivation: true, twoFactorEnabled: false }),
            makeUserListItem({ id: "d", fullName: "Без автентифікатора", twoFactorEnabled: false }),
        ];
        mockUsers(makePage(users));
        renderUsers();

        await screen.findByRole("link", { name: "Заблокований" });
        expect(within(rowOf("Заблокований")).getByText("Заблоковано")).toBeInTheDocument();
        expect(within(rowOf("Заблокований")).queryByText("Тимчасово заблоковано")).not.toBeInTheDocument();
        expect(within(rowOf("Тимчасовий")).getByText("Тимчасово заблоковано")).toBeInTheDocument();
        const awaiting = within(rowOf("Новенький"));
        expect(awaiting.getByText("Очікує активації")).toBeInTheDocument();
        expect(awaiting.getByTitle("Користувач ще не підтвердив електронну пошту й не задав пароль")).toBeInTheDocument();
        expect(awaiting.queryByText("Без 2FA")).not.toBeInTheDocument();
        const noTwoFactor = within(rowOf("Без автентифікатора"));
        expect(noTwoFactor.getByText("Активний")).toBeInTheDocument();
        expect(noTwoFactor.getByText("Без 2FA")).toBeInTheDocument();
        expect(noTwoFactor.getByTitle("Автентифікатор ще не підключено")).toBeInTheDocument();
    });

    it("shows the empty state when nothing matches", async () => {
        mockUsers(makePage([]));
        renderUsers();

        expect(await screen.findByText("Користувачів не знайдено")).toBeInTheDocument();
        expect(screen.queryByRole("table")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
    });

    it("clears the search, the filters and the taxpayer number at once, keeping the order and the page size", async () => {
        const calls = mockUsers();
        mockApi("post", "/api/v1/users/searches", makePage([]));
        const { user, router } = renderUsers({
            user: userWith(Permissions.administrationAll, Permissions.usersView),
            state: { view: "search=ivan&status=Blocked&sortBy=name&descending=true&pageSize=20&page=2" },
        });

        await openFilters(user);
        const taxNumber = screen.getByRole("searchbox", { name: "РНОКПП" });
        await user.type(taxNumber, "1234567899{Enter}");
        const empty = (await screen.findByText("Користувачів не знайдено")).parentElement as HTMLElement;
        await user.click(within(empty).getByRole("button", { name: "Скинути фільтри" }));

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(lastQuery(calls.users)).toEqual({ Page: "1", PageSize: "20", SortBy: "name", Descending: "true", Status: "All" });
        expect(Object.fromEntries(viewOf(router))).toEqual({ sortBy: "name", descending: "true", pageSize: "20" });
        expect(taxNumber).toHaveValue("");
        expect(screen.getByRole("searchbox", { name: "Прізвище або пошта" })).toHaveValue("");
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
    });

    it("tells how many accounts a narrowed list found and clears the search and the filters above it", async () => {
        mockUsers();
        const { user, router } = renderUsers();

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(screen.queryByRole("button", { name: "Скинути все" })).not.toBeInTheDocument();
        expect(screen.queryByText(/^Знайдено/)).not.toBeInTheDocument();
        await user.type(screen.getByRole("searchbox", { name: "Прізвище або пошта" }), "ivan{Enter}");
        await choose(user, screen.getByRole("combobox", { name: "Статус" }), "Активні");
        expect(await screen.findByText("Знайдено: 1")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Скинути все" }));

        await waitFor(() => expect(viewOf(router).toString()).toBe(""));
    });

    it("shows a skeleton while the list loads", async () => {
        let release: () => void = () => undefined;
        const answered = new Promise<void>((resolve) => (release = resolve));
        mockUsers(async () => {
            await answered;
            return Response.json(makePage([makeUserListItem()]));
        });
        renderUsers();

        expect(await screen.findByRole("status", { name: "Завантаження" })).toBeInTheDocument();
        release();
        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(screen.queryByRole("status", { name: "Завантаження" })).not.toBeInTheDocument();
    });

    it("shows the server's message when the list cannot be loaded", async () => {
        mockUsers(() => problem(403, "forbidden", "Недостатньо прав для перегляду користувачів."));
        renderUsers();

        expect(await screen.findByRole("alert")).toHaveTextContent("Недостатньо прав для перегляду користувачів.");
    });

    it("shows a general message as a toast when the server cannot be reached and keeps the page", async () => {
        mockUsers(() => Response.error());
        renderUsers();

        expect(await screen.findByRole("alert")).toHaveTextContent(
            "Не вдалося зв'язатися з сервером. Перевірте з'єднання й спробуйте ще раз.",
        );
        expect(screen.getByRole("heading", { name: "Користувачі" })).toBeInTheDocument();
        expect(screen.getByRole("searchbox", { name: "Прізвище або пошта" })).toBeInTheDocument();
        expect(screen.queryByRole("table")).not.toBeInTheDocument();
    });

    it("shows the server's message as a toast when the list fails", async () => {
        mockUsers(() => problem(500, "server_error", "Сервер тимчасово недоступний."));
        renderUsers();

        expect(await screen.findByRole("alert")).toHaveTextContent("Сервер тимчасово недоступний.");
    });

    it("shows one toast when several loads fail for the same reason", async () => {
        mockApi("get", "/api/v1/users", () => Response.error());
        mockApi("get", "/api/v1/users/units", () => Response.error());
        mockApi("get", "/api/v1/users/roles", () => Response.error());
        renderUsers();

        await screen.findByRole("alert");
        await waitFor(() => expect(screen.getAllByRole("alert")).toHaveLength(1));
    });

    it("searches by name or e-mail and keeps the search in the history entry", async () => {
        const calls = mockUsers();
        const { user, router } = renderUsers({ state: { view: "page=3" } });

        const search = await screen.findByRole("searchbox", { name: "Прізвище або пошта" });
        await user.type(search, "  maria {Enter}");

        await waitFor(() => expect(lastQuery(calls.users).Search).toBe("maria"));
        expect(lastQuery(calls.users).Page).toBe("1");
        expect(viewOf(router).get("search")).toBe("maria");
        expect(viewOf(router).has("page")).toBe(false);
        expect(router.state.location.search).toBe("");
    });

    it("offers every account state and filters by the chosen one", async () => {
        const calls = mockUsers();
        const { user, router } = renderUsers();

        const status = await screen.findByRole("combobox", { name: "Статус" });
        expect(status).toHaveTextContent("Усі статуси");
        expect(await optionsOf(user, status)).toEqual(["Усі статуси", "Активні", "Заблоковані", "Очікують активації"]);

        await choose(user, status, "Очікують активації");
        await waitFor(() => expect(lastQuery(calls.users).Status).toBe("AwaitingActivation"));
        expect(viewOf(router).get("status")).toBe("AwaitingActivation");
        expect(status).toHaveTextContent("Очікують активації");

        await choose(user, status, "Заблоковані");
        await waitFor(() => expect(lastQuery(calls.users).Status).toBe("Blocked"));

        // Back to all accounts: the first page of the list is still in the cache, so no new request is needed.
        await choose(user, status, "Усі статуси");
        await waitFor(() => expect(viewOf(router).has("status")).toBe(false));
        expect(status).toHaveTextContent("Усі статуси");
        expect(calls.users[0]?.query.get("Status")).toBe("All");
    });

    it("filters by unit and by role and clears the filters again", async () => {
        const calls = mockUsers();
        const { user, router } = renderUsers({ state: { view: "page=2" } });

        await openFilters(user);
        const unit = screen.getByRole("combobox", { name: "Підрозділ" });
        await waitFor(async () => expect(await optionsOf(user, unit)).toEqual(["Усі підрозділи", "Університет", "Кафедра права", "Ліцей"]));
        await choose(user, unit, "Кафедра права");
        await waitFor(() => expect(lastQuery(calls.users).UnitId).toBe(ids.department));
        expect(lastQuery(calls.users).Page).toBe("1");
        expect(viewOf(router).get("unit")).toBe(ids.department);

        const role = screen.getByRole("combobox", { name: "Роль" });
        expect(await optionsOf(user, role)).toEqual(["Усі ролі", "Працівник", "Керівник"]);
        await choose(user, role, "Керівник");
        await waitFor(() => expect(lastQuery(calls.users).RoleId).toBe(ids.otherRole));
        expect(lastQuery(calls.users).UnitId).toBe(ids.department);

        await choose(user, unit, "Усі підрозділи");
        await waitFor(() => expect(lastQuery(calls.users).UnitId).toBeUndefined());
        await choose(user, role, "Усі ролі");
        await waitFor(() => expect(lastQuery(calls.users).RoleId).toBeUndefined());
        expect(viewOf(router).toString()).toBe("");
    });

    it("shows each filter of the panel that is on as a chip, which takes off only itself", async () => {
        const calls = mockUsers();
        const { user, router } = renderUsers({ state: { view: `status=Active&unit=${ids.department}&role=${ids.role}` } });

        expect(await screen.findByRole("button", { name: "Фільтри (2)" })).toHaveAttribute("aria-expanded", "false");
        expect(await screen.findByRole("button", { name: "Прибрати фільтр: Роль: Працівник" })).toBeInTheDocument();
        await user.click(await screen.findByRole("button", { name: "Прибрати фільтр: Підрозділ: Кафедра права" }));

        await waitFor(() => expect(lastQuery(calls.users).UnitId).toBeUndefined());
        expect(Object.fromEntries(viewOf(router))).toEqual({ status: "Active", role: ids.role });
    });

    it("restores the whole view from the history entry", async () => {
        const calls = mockUsers();
        const { user } = renderUsers({
            state: {
                view: `search=ivan&status=Blocked&unit=${ids.organization}&role=${ids.role}&page=2&pageSize=50&sortBy=name&descending=true`,
            },
        });

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(lastQuery(calls.users)).toEqual({
            Search: "ivan",
            Page: "2",
            PageSize: "50",
            SortBy: "name",
            Descending: "true",
            Status: "Blocked",
            UnitId: ids.organization,
            RoleId: ids.role,
        });
        expect(screen.getByRole("searchbox", { name: "Прізвище або пошта" })).toHaveValue("ivan");
        expect(screen.getByRole("combobox", { name: "Статус" })).toHaveTextContent("Заблоковані");
        await openFilters(user);
        await waitFor(() => expect(screen.getByRole("combobox", { name: "Підрозділ" })).toHaveTextContent("Університет"));
        expect(screen.getByRole("combobox", { name: "Роль" })).toHaveTextContent("Працівник");
    });

    it("ignores an unknown status and a page below one", async () => {
        const calls = mockUsers();
        renderUsers({ state: { view: "status=Deleted&page=-4&pageSize=abc" } });

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(lastQuery(calls.users)).toMatchObject({ Status: "All", Page: "1", PageSize: "10" });
    });

    it("moves a query string of the address into the history entry", async () => {
        const calls = mockUsers();
        const { router } = renderUsers({ url: "/admin/users?status=AwaitingActivation" });

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        expect(calls.users[0]?.query.get("Status")).toBe("AwaitingActivation");
        await waitFor(() => expect(router.state.location.search).toBe(""));
        expect(viewOf(router).get("status")).toBe("AwaitingActivation");
    });

    it("sorts by every column, ascending first", async () => {
        const calls = mockUsers();
        const { user, router } = renderUsers({ state: { view: "page=2" } });

        await user.click(await screen.findByRole("button", { name: "Користувач" }));
        await waitFor(() => expect(lastQuery(calls.users)).toMatchObject({ SortBy: "name", Descending: "false", Page: "1" }));
        expect(screen.getByRole("columnheader", { name: "Користувач" })).toHaveAttribute("aria-sort", "ascending");

        await user.click(screen.getByRole("button", { name: "Користувач" }));
        await waitFor(() => expect(lastQuery(calls.users)).toMatchObject({ SortBy: "name", Descending: "true" }));
        expect(screen.getByRole("columnheader", { name: "Користувач" })).toHaveAttribute("aria-sort", "descending");

        await user.click(screen.getByRole("button", { name: "Останній вхід" }));
        await waitFor(() => expect(lastQuery(calls.users)).toMatchObject({ SortBy: "lastSignIn", Descending: "false" }));
        expect(viewOf(router).get("sortBy")).toBe("lastSignIn");

        await user.click(screen.getByRole("button", { name: "Посада" }));
        await waitFor(() => expect(lastQuery(calls.users)).toMatchObject({ SortBy: "position", Descending: "false" }));
        await user.click(screen.getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(lastQuery(calls.users)).toMatchObject({ SortBy: "status", Descending: "false" }));
    });

    it("pages through the users and changes the page size", async () => {
        const calls = mockUsers((request) =>
            Response.json(
                makePage([makeUserListItem()], {
                    page: Number(request.query.get("Page")),
                    pageSize: Number(request.query.get("PageSize")),
                    totalCount: 45,
                }),
            ),
        );
        const { user, router } = renderUsers();

        const pages = await screen.findByRole("navigation", { name: "Сторінки" });
        expect(within(pages).getByText("1–10 з 45")).toBeInTheDocument();
        await user.click(within(pages).getByRole("link", { name: "2" }));
        await waitFor(() => expect(lastQuery(calls.users).Page).toBe("2"));
        expect(viewOf(router).get("page")).toBe("2");

        await user.click(within(screen.getByRole("navigation", { name: "Сторінки" })).getByRole("link", { name: "Наступна сторінка" }));
        await waitFor(() => expect(lastQuery(calls.users).Page).toBe("3"));

        await choose(user, screen.getByRole("combobox", { name: "На сторінці" }), "50");
        await waitFor(() => expect(lastQuery(calls.users)).toMatchObject({ PageSize: "50", Page: "1" }));
        expect(viewOf(router).has("page")).toBe(false);
    });

    it("exports with the current filters and reports the start and the end with toasts", async () => {
        mockUsers();
        const saved = captureDownloads();
        const exports = mockApi("get", "/api/v1/user-exports", () => file("users-20261109-1000.xlsx"));
        const { user } = renderUsers({ state: { view: `search=ivan&status=Blocked&unit=${ids.department}&role=${ids.role}&page=2` } });

        await user.click(await screen.findByRole("button", { name: "Експорт XLSX" }));

        expect(await screen.findByText("Експорт користувачів розпочато. Файл завантажиться, щойно буде готовий.")).toBeInTheDocument();
        expect(await screen.findByText("Експорт завершено: файл users-20261109-1000.xlsx завантажено.")).toBeInTheDocument();
        expect(Object.fromEntries(exports[0]?.query ?? [])).toEqual({
            format: "Xlsx",
            Status: "Blocked",
            Search: "ivan",
            UnitId: ids.department,
            RoleId: ids.role,
        });
        expect(saved).toEqual([{ name: "users-20261109-1000.xlsx", href: expect.stringMatching(/^blob:/) as unknown }]);
        expect(screen.getByRole("button", { name: "Експорт XLSX" })).toBeEnabled();
    });

    it("exports every user as CSV without filters", async () => {
        mockUsers();
        const saved = captureDownloads();
        const exports = mockApi("get", "/api/v1/user-exports", () => file("users-20261109-1000.csv"));
        const { user } = renderUsers();

        await user.click(await screen.findByRole("button", { name: "Експорт CSV" }));

        expect(await screen.findByText("Експорт завершено: файл users-20261109-1000.csv завантажено.")).toBeInTheDocument();
        expect(Object.fromEntries(exports[0]?.query ?? [])).toEqual({ format: "Csv", Status: "All" });
        expect(saved.map(({ name }) => name)).toEqual(["users-20261109-1000.csv"]);
    });

    it("exports the awaiting accounts when that filter is chosen", async () => {
        mockUsers();
        captureDownloads();
        const exports = mockApi("get", "/api/v1/user-exports", () => file("users.csv"));
        const { user } = renderUsers();

        await choose(user, await screen.findByRole("combobox", { name: "Статус" }), "Очікують активації");
        await user.click(screen.getByRole("button", { name: "Експорт CSV" }));

        await waitFor(() => expect(exports[0]?.query.get("Status")).toBe("AwaitingActivation"));
    });

    it("keeps the button busy while the export is prepared", async () => {
        mockUsers();
        captureDownloads();
        let finish: () => void = () => undefined;
        const ready = new Promise<void>((resolve) => {
            finish = resolve;
        });
        mockApi("get", "/api/v1/user-exports", async () => {
            await ready;
            return file("users.xlsx");
        });
        const { user } = renderUsers();

        await user.click(await screen.findByRole("button", { name: "Експорт XLSX" }));
        // A busy button keeps the focus: it is unavailable by aria-disabled, not by the attribute that would drop it.
        await waitFor(() => expect(screen.getByRole("button", { name: "Експорт XLSX" })).toHaveAttribute("aria-disabled", "true"));
        expect(screen.queryByText(/Експорт завершено/)).not.toBeInTheDocument();

        finish();
        expect(await screen.findByText("Експорт завершено: файл users.xlsx завантажено.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Експорт XLSX" })).not.toHaveAttribute("aria-disabled");
    });

    it("says why the export failed and saves nothing", async () => {
        mockUsers();
        const saved = captureDownloads();
        mockApi("get", "/api/v1/user-exports", () => problem(403, "forbidden", "Недостатньо прав для експорту."));
        const { user } = renderUsers();

        await user.click(await screen.findByRole("button", { name: "Експорт XLSX" }));

        expect(await screen.findByRole("alert")).toHaveTextContent("Недостатньо прав для експорту.");
        expect(screen.queryByText(/Експорт завершено/)).not.toBeInTheDocument();
        expect(saved).toEqual([]);
    });

    it("falls back to a general message when the export cannot be reached", async () => {
        mockUsers();
        captureDownloads();
        mockApi("get", "/api/v1/user-exports", () => Response.error());
        const { user } = renderUsers();

        await user.click(await screen.findByRole("button", { name: "Експорт CSV" }));

        expect(await screen.findByRole("alert")).toHaveTextContent("Не вдалося експортувати користувачів. Спробуйте ще раз.");
    });

    it("offers export, import and creation to a user with every permission", async () => {
        mockUsers();
        renderUsers();

        expect(await screen.findByRole("link", { name: "Імпорт" })).toHaveAttribute("href", "/admin/users/import");
        expect(screen.getByRole("link", { name: "Новий користувач" })).toHaveAttribute("href", "/admin/users/new");
        expect(screen.getByRole("button", { name: "Експорт XLSX" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Адміністрування" })).toHaveAttribute("href", "/admin");
    });

    it.each([
        [["users.view"], []],
        [
            ["users.view", "users.export"],
            ["Експорт XLSX", "Експорт CSV"],
        ],
        [["users.view", "users.import"], ["Імпорт"]],
        [["users.view", "users.manage"], ["Новий користувач"]],
        [["users.view", "users.security", "roles.manage"], []],
    ])("with %j offers only %j", async (permissions, expected) => {
        mockUsers();
        renderUsers({ user: userWith(...permissions) });

        await screen.findByRole("link", { name: "Коваленко Марія Андріївна" });
        for (const [name, role] of [
            ["Експорт XLSX", "button"],
            ["Експорт CSV", "button"],
            ["Імпорт", "link"],
            ["Новий користувач", "link"],
        ] as const) {
            if (expected.includes(name)) {
                expect(screen.getByRole(role, { name })).toBeInTheDocument();
            } else {
                expect(screen.queryByRole(role, { name })).not.toBeInTheDocument();
            }
        }
    });

    it("says whose accounts are listed", async () => {
        mockUsers();
        renderUsers({ user: userWith("users.view") });

        expect(await screen.findByText(/Облікові записи працівників і зовнішніх користувачів Вашої організації/)).toBeInTheDocument();
    });

    it("says that a cabinet-wide administrator sees every organization", async () => {
        mockUsers();
        renderUsers({ user: userWith("users.view", "administration.all") });

        expect(await screen.findByText(/зовнішніх користувачів усіх організацій кабінету/)).toBeInTheDocument();
    });
});
