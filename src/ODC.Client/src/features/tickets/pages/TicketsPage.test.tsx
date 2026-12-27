import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem, type RecordedRequest } from "@/test/server";
import { TicketsAdminPage } from "./TicketsAdminPage";
import { TicketsPage } from "./TicketsPage";

/**
 * A row of a request list.
 * @param overrides Changed fields.
 * @returns The row.
 */
function makeRow(overrides: Partial<Schemas["TicketListItemDto"]> = {}): Schemas["TicketListItemDto"] {
    return {
        id: "ticket-1",
        number: 17,
        subject: "Не відкривається документ",
        category: "Bug",
        priority: "Critical",
        status: "New",
        author: makeUserRef({ id: "author-1", fullName: "Коваленко Марія" }),
        assignee: null,
        createdAt: "2026-11-02T08:00:00Z",
        lastActivityAt: "2026-11-02T09:00:00Z",
        commentCount: 1,
        awaitingAnswer: true,
        ...overrides,
    };
}

/**
 * The query of the last list request.
 * @param calls The recorded calls.
 * @returns The query values.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

/**
 * Chooses an option of the custom drop-down list.
 * @param page The rendered page.
 * @param name The list label.
 * @param option The option text.
 */
async function choose(page: ReturnType<typeof renderPage>, name: string, option: string) {
    const combobox = screen.getByRole("combobox", { name });
    await page.user.click(combobox);
    const listbox = document.getElementById(combobox.getAttribute("aria-controls") ?? "");
    await page.user.click(within(listbox as HTMLElement).getByRole("option", { name: option }));
}

/**
 * Presses the headings of a list one after another and checks what the server is asked for.
 * @param page The rendered page.
 * @param calls The recorded calls of the list.
 * @param columns The headings with their sort keys.
 */
async function sortByEach(
    page: ReturnType<typeof renderPage>,
    calls: RecordedRequest[],
    columns: readonly (readonly [heading: string, sortBy: string])[],
) {
    for (const [heading, sortBy] of columns) {
        await page.user.click(screen.getByRole("button", { name: heading }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: sortBy, Descending: "false" }));
    }
}

describe("TicketsPage", () => {
    it("sorts by every column on the server and goes on to the next page in that order", async () => {
        const calls = mockApi("get", "/api/v1/tickets/mine", makePage([makeRow()], { pageSize: 10, totalCount: 11 }));
        const page = renderPage(<TicketsPage />, { path: "/requests" });
        await screen.findByRole("table");

        await sortByEach(page, calls, [
            ["Звернення", "number"],
            ["Категорія", "category"],
            ["Статус", "status"],
            ["Оновлено", "updated"],
        ]);
        await page.user.click(screen.getByRole("button", { name: "Оновлено" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "updated", Descending: "true" }));

        await page.user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "updated", Page: "2", PageSize: "10" }));
    });

    it("lists the user's own requests with links to them", async () => {
        const calls = mockApi("get", "/api/v1/tickets/mine", makePage([makeRow()]));
        renderPage(<TicketsPage />, { path: "/requests" });

        const title = await screen.findByRole("link", { name: "Не відкривається документ" });
        expect(title).toHaveAttribute("href", "/requests/ticket-1");
        const row = title.closest("tr") as HTMLElement;
        expect(within(row).getByText("№ 17")).toBeInTheDocument();
        expect(within(row).getAllByRole("link")).toEqual([title]);
        expect(screen.getByRole("link", { name: "Нове звернення" })).toHaveAttribute("href", "/requests/new");
        expect(lastQuery(calls)).toMatchObject({ Page: "1", PageSize: "10", OpenOnly: "false", AssignedToMe: "false" });
    });

    it("opens a request by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/tickets/mine", makePage([makeRow()]));
        const { user } = renderPage(<TicketsPage />, { path: "/requests" });

        const row = (await screen.findByRole("link", { name: "Не відкривається документ" })).closest("tr") as HTMLElement;
        await user.click(within(row).getByText("№ 17"));

        expect(await navigatedTo()).toBe("/requests/ticket-1");
    });

    it("invites to create the first request when there are none", async () => {
        mockApi("get", "/api/v1/tickets/mine", makePage([]));
        renderPage(<TicketsPage />, { path: "/requests" });

        expect(await screen.findByText("Звернень ще немає")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
    });

    it("says when the search or the state matches nothing and clears both together", async () => {
        const calls = mockApi("get", "/api/v1/tickets/mine", makePage([]));
        const { user } = renderPage(<TicketsPage />, { path: "/requests", state: { view: "search=документ&status=Closed" } });

        expect(await screen.findByText("Звернень не знайдено")).toBeInTheDocument();
        expect(screen.getByText("Змініть запит або статус.")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Скинути фільтри" }));

        expect(await screen.findByText("Звернень ще немає")).toBeInTheDocument();
        expect(lastQuery(calls).Search).toBeUndefined();
        expect(lastQuery(calls).Status).toBeUndefined();
        expect(screen.getByRole("searchbox")).toHaveValue("");
    });

    it("filters by state and searches", async () => {
        const calls = mockApi("get", "/api/v1/tickets/mine", makePage([makeRow()]));
        const page = renderPage(<TicketsPage />, { path: "/requests" });
        await screen.findByRole("link", { name: /Не відкривається документ/ });

        await choose(page, "Статус", "Вирішено");
        await waitFor(() => expect(lastQuery(calls).Status).toBe("Resolved"));

        await page.user.type(screen.getByRole("searchbox"), "документ{Enter}");
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Search: "документ", Status: "Resolved", Page: "1" }));
    });

    it("ignores unknown states kept in the view", async () => {
        const calls = mockApi("get", "/api/v1/tickets/mine", makePage([]));
        renderPage(<TicketsPage />, { path: "/requests", state: { view: "status=constructor&category=toString&page=-3" } });

        await screen.findByText("Звернень ще немає");
        expect(lastQuery(calls).Status).toBeUndefined();
        expect(lastQuery(calls).Category).toBeUndefined();
        expect(lastQuery(calls).Page).toBe("1");
    });

    it("shows the server's message when the list fails", async () => {
        mockApi("get", "/api/v1/tickets/mine", () => problem(500, "error", "Сервер недоступний."));
        renderPage(<TicketsPage />, { path: "/requests" });

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
    });
});

describe("TicketsAdminPage", () => {
    it("sorts by every column on the server, ten requests a page", async () => {
        const calls = mockApi("get", "/api/v1/tickets", makePage([makeRow()]));
        const page = renderPage(<TicketsAdminPage />, { path: "/admin/requests" });
        await screen.findByRole("table");
        expect(lastQuery(calls)).toMatchObject({ Page: "1", PageSize: "10" });

        await sortByEach(page, calls, [
            ["Звернення", "number"],
            ["Автор", "author"],
            ["Пріоритет", "priority"],
            ["Статус", "status"],
            ["Виконавець", "assignee"],
            ["Оновлено", "updated"],
        ]);
    });

    it("shows every request with its author, priority, assignee and an awaiting-answer mark", async () => {
        mockApi(
            "get",
            "/api/v1/tickets",
            makePage([
                makeRow(),
                makeRow({
                    id: "ticket-2",
                    number: 18,
                    subject: "Немає доступу до звітів",
                    status: "Resolved",
                    awaitingAnswer: true,
                    assignee: makeUserRef({ fullName: "Бондар Олег" }),
                }),
            ]),
        );
        renderPage(<TicketsAdminPage />, { path: "/admin/requests" });

        const first = (await screen.findByRole("link", { name: "Не відкривається документ" })).closest("tr") as HTMLElement;
        expect(within(first).getByText("№ 17")).toBeInTheDocument();
        expect(within(first).getByText("Помилка")).toBeInTheDocument();
        expect(within(first).getByText("Очікує відповіді")).toBeInTheDocument();
        expect(within(first).getByText("Коваленко Марія")).toBeInTheDocument();
        expect(within(first).getByText("Критичний")).toBeInTheDocument();
        const second = screen.getByRole("link", { name: "Немає доступу до звітів" }).closest("tr") as HTMLElement;
        expect(within(second).queryByText("Очікує відповіді")).not.toBeInTheDocument();
        expect(within(second).getByText("Бондар Олег")).toBeInTheDocument();
    });

    it("opens a request by a press on its author: a row leads to one place", async () => {
        mockApi("get", "/api/v1/tickets", makePage([makeRow()]));
        const { user } = renderPage(<TicketsAdminPage />, { path: "/admin/requests" });

        const title = await screen.findByRole("link", { name: "Не відкривається документ" });
        const row = title.closest("tr") as HTMLElement;
        expect(within(row).getAllByRole("link")).toEqual([title]);
        await user.click(within(row).getByText("Коваленко Марія"));

        expect(await navigatedTo()).toBe("/requests/ticket-1");
    });

    it("starts with the open requests and switches to mine and to all, keeping the category", async () => {
        const calls = mockApi("get", "/api/v1/tickets", makePage([makeRow()]));
        const page = renderPage(<TicketsAdminPage />, { path: "/admin/requests" });
        await screen.findByRole("link", { name: "Не відкривається документ" });
        expect(lastQuery(calls)).toMatchObject({ AssignedToMe: "false", OpenOnly: "true" });
        expect(screen.getByRole("link", { name: "Відкриті" })).toHaveAttribute("aria-current", "page");

        await choose(page, "Категорія", "Пропозиція");
        await waitFor(() => expect(lastQuery(calls).Category).toBe("Suggestion"));
        await choose(page, "Статус", "У роботі");
        await waitFor(() => expect(lastQuery(calls).Status).toBe("InProgress"));

        await page.user.click(screen.getByRole("link", { name: "Призначені мені" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ AssignedToMe: "true", OpenOnly: "false", Category: "Suggestion" }));
        expect(lastQuery(calls).Status).toBeUndefined();

        await page.user.click(screen.getByRole("link", { name: "Усі" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ AssignedToMe: "false", OpenOnly: "false", Category: "Suggestion" }));
        expect(screen.getByRole("link", { name: "Усі" })).toHaveAttribute("aria-current", "page");
    });

    it("offers among the open requests only the statuses they may have, and ignores another one kept in the view", async () => {
        const calls = mockApi("get", "/api/v1/tickets", makePage([makeRow()]));
        const page = renderPage(<TicketsAdminPage />, { path: "/admin/requests", state: { view: "status=Closed" } });
        await screen.findByRole("link", { name: "Не відкривається документ" });
        expect(lastQuery(calls).Status).toBeUndefined();

        await page.user.click(screen.getByRole("combobox", { name: "Статус" }));
        expect(screen.getByRole("option", { name: "У роботі" })).toBeInTheDocument();
        expect(screen.queryByRole("option", { name: "Вирішено" })).not.toBeInTheDocument();
        expect(screen.queryByRole("option", { name: "Закрито" })).not.toBeInTheDocument();
        await page.user.keyboard("{Escape}");

        await page.user.click(screen.getByRole("link", { name: "Усі" }));
        await choose(page, "Статус", "Закрито");
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Status: "Closed", OpenOnly: "false" }));
    });

    it("offers to look among all requests for what is not among the open ones", async () => {
        const calls = mockApi("get", "/api/v1/tickets", ({ query }) =>
            Response.json(makePage(query.get("OpenOnly") === "true" ? [] : [makeRow({ status: "Closed" })])),
        );
        const page = renderPage(<TicketsAdminPage />, { path: "/admin/requests", state: { view: "search=документ" } });

        await page.user.click(await screen.findByRole("link", { name: "Шукати в усіх" }));

        expect(await screen.findByRole("link", { name: "Не відкривається документ" })).toBeInTheDocument();
        expect(lastQuery(calls)).toMatchObject({ OpenOnly: "false", Search: "документ" });
    });

    it("clears the search and the filters of a list where nothing was found, staying in it", async () => {
        const calls = mockApi("get", "/api/v1/tickets", ({ query }) =>
            Response.json(makePage(query.get("Search") || query.get("Category") ? [] : [makeRow()])),
        );
        const page = renderPage(<TicketsAdminPage />, {
            path: "/admin/requests",
            state: { view: "scope=all&search=документ&category=Bug" },
        });

        await page.user.click(await screen.findByRole("button", { name: "Скинути фільтри" }));

        expect(await screen.findByRole("link", { name: "Не відкривається документ" })).toBeInTheDocument();
        expect(lastQuery(calls)).toMatchObject({ OpenOnly: "false", AssignedToMe: "false" });
        expect(screen.getByRole("searchbox")).toHaveValue("");
    });

    it("says when nothing matches", async () => {
        mockApi("get", "/api/v1/tickets", makePage([]));
        renderPage(<TicketsAdminPage />, { path: "/admin/requests" });

        expect(await screen.findByText("Звернень не знайдено")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Шукати в усіх" })).not.toBeInTheDocument();
    });
});
