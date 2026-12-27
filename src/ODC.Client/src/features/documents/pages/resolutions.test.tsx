import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { makePage, makeUser, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { makeResolutionRow } from "@/features/documents/testing/resolutions";
import { ControlBoardPage } from "./ControlBoardPage";
import { ResolutionsPage } from "./ResolutionsPage";

/**
 * Renders the lists.
 * @param url The address.
 * @param permissions The user's permissions (all by default).
 * @returns The rendered page.
 */
function renderLists(url = "/documents/resolutions", permissions?: string[]) {
    return renderPage(<ResolutionsPage />, {
        path: "/documents/resolutions",
        url,
        user: permissions ? makeUser({ permissions }) : makeUser(),
    });
}

/**
 * The control board as the server returns it.
 * @param overrides What differs.
 * @returns The board.
 */
function makeBoard(overrides: Partial<Schemas["ControlBoardDto"]> = {}): Schemas["ControlBoardDto"] {
    return {
        days: 30,
        active: 14,
        overdue: 3,
        dueSoon: 5,
        reported: 2,
        inTime: 21,
        late: 4,
        units: [{ unitId: "unit-1", name: "Відділ розробки", active: 14, overdue: 3, inTime: 21, late: 4, notExecuted: 2 }],
        people: [
            {
                person: makeUserRef({ id: "user-2", fullName: "Бондар Олег" }),
                position: "Інженер · Відділ розробки",
                active: 6,
                overdue: 3,
                inTime: 8,
                late: 1,
                notExecuted: 2,
            },
        ],
        notExecuted: 6,
        takenOff: 1,
        ...overrides,
    };
}

/**
 * What was taken off control.
 * @param items The rows.
 * @returns The recorded calls.
 */
function mockRemovals(items: Schemas["ControlRemovalDto"][] = []) {
    return mockApi("get", "/api/v1/resolutions/control/removals", makePage(items));
}

describe("ResolutionsPage", () => {
    it("lists the user's resolutions and leads to each on its document", async () => {
        const calls = mockApi(
            "get",
            "/api/v1/resolutions",
            makePage([makeResolutionRow({ dueOn: "2020-01-12", dueAt: "2020-01-12T21:59:59Z", isOverdue: true })]),
        );
        renderLists();

        const table = within(await screen.findByRole("table", { name: "Мої доручення" }));
        expect(table.getByRole("link", { name: "Підготувати кошторис" })).toHaveAttribute("href", "/documents/doc-1#resolution-res-1");
        expect(table.getByText("№ 2027/0001 · Наказ про ремонт")).toBeInTheDocument();
        expect(table.getByText(/^Прострочено на/)).toBeInTheDocument();
        expect(calls[0]?.query.get("Scope")).toBe("Assigned");
    });

    it("tells the working days and what changed after the signature", async () => {
        mockApi(
            "get",
            "/api/v1/resolutions",
            makePage([
                makeResolutionRow({
                    dueOn: "2020-01-12",
                    dueAt: "2020-01-12T21:59:59Z",
                    isOverdue: true,
                    workingDays: 3,
                    isSigned: true,
                    isChangedAfterSigning: true,
                }),
            ]),
        );
        const { user } = renderLists();

        expect(await screen.findByText("3 робочі дні після строку")).toBeInTheDocument();
        expect(screen.getByText("Змінено після підпису")).toBeInTheDocument();

        // The whole row opens the resolution on its document.
        await user.click(screen.getByText("3 робочі дні після строку"));
        expect(await navigatedTo()).toBe("/documents/doc-1#resolution-res-1");
    });

    it("asks for ten resolutions and sorts by every column", async () => {
        const calls = mockApi("get", "/api/v1/resolutions", makePage([makeResolutionRow()]));
        const { user } = renderLists("/documents/resolutions?scope=Controlled");
        await screen.findByRole("table", { name: "На контролі" });
        expect(calls.at(-1)?.query.get("PageSize")).toBe("10");
        expect(calls.at(-1)?.query.get("SortBy")).toBeNull();

        for (const [heading, key] of [
            ["Доручення", "text"],
            ["Статус", "state"],
            ["Строк", "due"],
            ["Автор", "author"],
            ["Відповідальна людина", "responsible"],
        ] as const) {
            await user.click(within(await screen.findByRole("columnheader", { name: heading })).getByRole("button"));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
            expect(calls.at(-1)?.query.get("Descending")).toBe("false");
        }
    });

    it("filters by the state", async () => {
        const calls = mockApi("get", "/api/v1/resolutions", makePage([makeResolutionRow()]));
        const { user } = renderLists("/documents/resolutions?scope=Issued");
        await screen.findByRole("table", { name: "Видані мною" });

        await chooseOption(user, "Статус доручення", "Звіт на розгляді");

        await waitFor(() => expect(calls.at(-1)?.query.get("State")).toBe("Reported"));
        expect(calls.at(-1)?.query.get("Scope")).toBe("Issued");
    });

    it("takes the search and the state off and stays on the tab", async () => {
        const calls = mockApi("get", "/api/v1/resolutions", ({ query }) =>
            Response.json(makePage(query.get("State") ? [] : [makeResolutionRow()])),
        );
        const { user } = renderLists("/documents/resolutions?scope=Issued&state=Overdue&search=кошторис");

        expect(await screen.findByText("Доручень не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("searchbox", { name: "Текст, назва або номер" })).toHaveValue("кошторис");
        expect(screen.getByText("Знайдено: 0")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Скинути фільтри" }));

        expect(await screen.findByRole("table", { name: "Видані мною" })).toBeInTheDocument();
        expect(calls.at(-1)?.query.get("Scope")).toBe("Issued");
        expect(calls.at(-1)?.query.get("Search")).toBeNull();
    });

    it("keeps the resolutions under control from whoever does not control them", async () => {
        const calls = mockApi("get", "/api/v1/resolutions", makePage<Schemas["ResolutionListItemDto"]>([]));
        renderLists("/documents/resolutions?scope=Controlled", [Permissions.documentsView]);

        expect(await screen.findByText("Доручень ще немає")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "На контролі" })).not.toBeInTheDocument();
        expect(calls.every((call) => call.query.get("Scope") === "Assigned")).toBe(true);
    });

    it("exports the list with its filters, and tells why it could not", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/resolutions", makePage([makeResolutionRow()]));
        const exported = mockApi("post", "/api/v1/resolutions/exports", () => file("resolutions-2027.xlsx"));
        const { user } = renderLists("/documents/resolutions?scope=Controlled&state=Overdue");
        await screen.findByRole("table", { name: "На контролі" });

        await user.click(screen.getByRole("button", { name: "Експорт XLSX" }));
        await waitFor(() => expect(saved.map((item) => item.name)).toEqual(["resolutions-2027.xlsx"]));
        expect(exported[0]?.body).toEqual({ format: "Xlsx", scope: "Controlled", state: "Overdue" });

        mockApi("post", "/api/v1/resolutions/exports", () => problem(400, "export_too_large", "Доручень забагато для одного файлу."));
        await waitFor(() => expect(screen.getByRole("button", { name: "Експорт CSV" })).toBeEnabled());
        await user.click(screen.getByRole("button", { name: "Експорт CSV" }));
        expect(await screen.findByText("Доручень забагато для одного файлу.")).toBeInTheDocument();
    });
});

describe("ControlBoardPage", () => {
    it("shows the figures, the units and the people, and asks for another period", async () => {
        const calls = mockApi("get", "/api/v1/resolutions/control", makeBoard());
        const removals = mockRemovals([
            {
                id: "change-1",
                resolution: makeResolutionRow({ isControlled: false }),
                by: makeUserRef({ id: "user-1", fullName: "Коваленко Марія" }),
                removedAt: "2027-01-09T09:00:00Z",
                reason: "Питання вирішено",
            },
        ]);
        const { user } = renderPage(<ControlBoardPage />, { path: "/documents/control", url: "/documents/control" });

        const figures = within(await screen.findByRole("region", { name: "Показники" }));
        expect(figures.getByText("14")).toBeInTheDocument();
        expect(figures.getAllByRole("link")).toHaveLength(4);
        expect(within(screen.getByRole("table", { name: "Доручення за підрозділами" })).getByText("Відділ розробки")).toBeInTheDocument();
        expect(within(screen.getByRole("table", { name: "Доручення за людьми" })).getByText("Бондар Олег")).toBeInTheDocument();
        expect(calls[0]?.query.get("days")).toBe("30");

        await user.click(screen.getByRole("radio", { name: "90 днів" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("days")).toBe("90"));
        await waitFor(() => expect(removals.at(-1)?.query.get("Days")).toBe("90"));
        const taken = within(await screen.findByRole("table", { name: "Доручення, зняті з контролю" }));
        expect(taken.getByText("Питання вирішено")).toBeInTheDocument();
        expect(taken.getByText("Коваленко Марія")).toBeInTheDocument();
    });

    it("pages the units and the people by ten and sorts each list on its own, the removals by the server", async () => {
        const letters = "АБВГДЕЖЗІКЛМ";
        const [unit] = makeBoard().units;
        const [person] = makeBoard().people;
        mockApi(
            "get",
            "/api/v1/resolutions/control",
            makeBoard({
                units: Array.from({ length: 12 }, (_, index) => ({
                    ...(unit as Schemas["ControlBoardDto"]["units"][number]),
                    unitId: `unit-${index + 1}`,
                    name: `Відділ ${letters[index] ?? ""}`,
                    overdue: index,
                })),
                people: Array.from({ length: 11 }, (_, index) => ({
                    ...(person as Schemas["ControlBoardDto"]["people"][number]),
                    person: makeUserRef({ id: `user-${index + 1}`, fullName: `Працівник ${letters[index] ?? ""}` }),
                })),
            }),
        );
        const removals = mockRemovals([
            {
                id: "change-1",
                resolution: makeResolutionRow({ isControlled: false }),
                by: makeUserRef({ id: "user-1", fullName: "Коваленко Марія" }),
                removedAt: "2027-01-09T09:00:00Z",
                reason: "Питання вирішено",
            },
        ]);
        const { user } = renderPage(<ControlBoardPage />, { path: "/documents/control", url: "/documents/control" });

        const units = within(await screen.findByRole("table", { name: "Доручення за підрозділами" }));
        const people = within(screen.getByRole("table", { name: "Доручення за людьми" }));
        expect(units.getAllByRole("row")).toHaveLength(11);
        expect(people.getAllByRole("row")).toHaveLength(11);

        await user.click(units.getByRole("button", { name: "Прострочено" }));
        await user.click(units.getByRole("button", { name: "Прострочено" }));
        await waitFor(() => expect(units.getAllByRole("row")[1]).toHaveTextContent("Відділ М"));
        expect(people.getAllByRole("row")[1]).toHaveTextContent("Працівник А");

        const taken = within(await screen.findByRole("table", { name: "Доручення, зняті з контролю" }));
        await user.click(taken.getByRole("button", { name: "Причина" }));
        await waitFor(() => expect(removals.at(-1)?.query.get("SortBy")).toBe("reason"));
        expect(removals.at(-1)?.query.get("PageSize")).toBe("10");
        expect(units.getAllByRole("row")[1]).toHaveTextContent("Відділ М");
    });

    it("says so when nothing is under control", async () => {
        mockRemovals();
        mockApi(
            "get",
            "/api/v1/resolutions/control",
            makeBoard({ active: 0, overdue: 0, dueSoon: 0, reported: 0, inTime: 0, late: 0, units: [], people: [] }),
        );
        renderPage(<ControlBoardPage />, { path: "/documents/control", url: "/documents/control" });

        expect(await screen.findAllByText("Доручень на контролі немає")).toHaveLength(2);
    });
});
