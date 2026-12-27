import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { makeCaseOption, makeTypeOptions, typeIds } from "@/features/documents/testing/helpers";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem, type RecordedRequest } from "@/test/server";
import { DocumentsPage } from "./DocumentsPage";

/**
 * A row of the registry.
 * @param overrides Changed fields.
 * @returns The row.
 */
function makeItem(overrides: Partial<Schemas["DocumentListItemDto"]> = {}): Schemas["DocumentListItemDto"] {
    return {
        id: "doc-1",
        registrationNumber: "2026/0001",
        title: "Про затвердження графіка відпусток",
        type: { id: typeIds.order, name: "Наказ" },
        tags: [],
        status: "InSigning",
        authorName: "Коваленко Марія Андріївна",
        unitName: "Відділ кадрів",
        createdAt: "2026-11-01T09:30:00Z",
        signedCount: 1,
        signersCount: 3,
        awaitedRole: null,
        canAct: false,
        submittedAt: null,
        authorPhotoId: null,
        archivedFrom: null,
        dueAt: null,
        annexCount: 0,
        packageId: null,
        snippet: null,
        origin: "Created",
        ...overrides,
    };
}

/**
 * Mocks the registry with one page of rows.
 * @param items The rows.
 * @param paging The paging of the answer.
 * @returns The recorded calls.
 */
function mockList(
    items: Schemas["DocumentListItemDto"][] = [makeItem()],
    paging: { page?: number; pageSize?: number; totalCount?: number } = {},
) {
    return mockApi("get", "/api/v1/documents", makePage(items, paging));
}

/**
 * The documents waiting for the signature in an organization, as the home page's data names them.
 * @param organizationCode The organization.
 * @param awaitingMyDecision Their number.
 * @returns The organization's figures.
 */
function awaiting(organizationCode: string, awaitingMyDecision: number): Schemas["DashboardOrganizationDto"] {
    return {
        organizationId: `id-${organizationCode}`,
        organizationCode,
        awaitingMyDecision,
        myDrafts: 0,
        myInSigning: 0,
        signedThisMonth: 0,
        filesSignedThisMonth: 0,
        resolutionsToDo: 0,
        expiringContracts: 0,
    };
}

/**
 * Renders the registry.
 * @param options The user, the address, the history state and what each organization holds for the signature.
 * @returns The rendered page and the calls for the home page's data.
 */
function renderList(
    options: {
        user?: Schemas["CurrentUserResponseDto"];
        url?: string;
        state?: unknown;
        organizations?: Schemas["DashboardOrganizationDto"][];
    } = {},
) {
    const dashboard = mockApi("get", "/api/v1/dashboard", {
        awaitingMyDecision: 0,
        myDrafts: 0,
        myInSigning: 0,
        signedThisMonth: 0,
        filesSignedThisMonth: 0,
        resolutionsToDo: 0,
        expiringContracts: 0,
        awaiting: [],
        latestNews: [],
        organizations: options.organizations ?? [awaiting("ORG", 1)],
    } satisfies Schemas["DashboardSummaryDto"]);
    return {
        dashboard,
        ...renderPage(<DocumentsPage />, {
            path: "/documents",
            url: options.url ?? "/documents",
            user: options.user,
            state: options.state,
        }),
    };
}

/**
 * The query of the last registry request.
 * @param calls The recorded calls.
 * @returns The query values.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

beforeEach(() => {
    mockApi("get", "/api/v1/document-types", makeTypeOptions());
    mockApi("get", "/api/v1/documents/filter-units", []);
});

describe("DocumentsPage", () => {
    it("opens the documents awaiting my signature on the first page by default", async () => {
        const calls = mockList();
        renderList();

        expect(await screen.findByRole("link", { name: "Про затвердження графіка відпусток" })).toBeInTheDocument();
        expect(lastQuery(calls)).toEqual({ Scope: "AwaitingMe", Page: "1", PageSize: "10", Descending: "false" });
        expect(screen.getByRole("heading", { name: "Документи" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Очікують на мене/ })).toHaveAttribute("aria-current", "page");
    });

    it("searches the texts of the documents and marks the found words without reading them as markup", async () => {
        const calls = mockList([
            makeItem({
                snippet: {
                    text: "…про \uE000відпустку\uE001 <b>та</b>…",
                    annexId: "doc-7",
                    annexNumber: "2026/0001/1",
                    isRecognized: false,
                },
            }),
        ]);
        const { user } = renderList({ url: "/documents?scope=Accessible&search=відпуст" });
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls)).not.toHaveProperty("Content");

        await user.click(screen.getByRole("button", { name: "Шукати в тексті" }));

        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Search: "відпуст", Content: "true" }));
        expect(screen.getByRole("button", { name: "Шукати в тексті" })).toHaveAttribute("aria-pressed", "true");
        const found = screen.getByText("відпустку");
        expect(found.tagName).toBe("MARK");
        expect(found.parentElement).toHaveTextContent("У додатку № 2026/0001/1: …про відпустку <b>та</b>…");
        // The annex is named, not linked: the row opens its document.
        expect(screen.queryByRole("link", { name: "У додатку № 2026/0001/1" })).not.toBeInTheDocument();
    });

    it("never shows the documents of one section under another while they load", async () => {
        mockList();
        const { user } = renderList();
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        let answer: () => void = () => undefined;
        const asked = new Promise<void>((resolve) => {
            answer = resolve;
        });
        mockApi("get", "/api/v1/documents", async () => {
            await asked;
            return Response.json(makePage([makeItem({ id: "doc-2", title: "Кошторис" })]));
        });

        await user.click(screen.getByRole("link", { name: "Створені мною" }));

        await waitFor(() => expect(screen.queryByRole("link", { name: "Про затвердження графіка відпусток" })).not.toBeInTheDocument());
        answer();
        expect(await screen.findByRole("link", { name: "Кошторис" })).toBeInTheDocument();
    });

    it("says that scans are not searched when no text holds the words", async () => {
        mockList([]);
        renderList({ url: "/documents?scope=Involved&search=відпуст&content=true" });

        expect(await screen.findByText(/У сканах без текстового шару кабінет не шукає/)).toBeInTheDocument();
    });

    it("asks nothing of the texts while there are no words", async () => {
        const calls = mockList();
        renderList({ url: "/documents?content=true" });
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });

        expect(lastQuery(calls)).not.toHaveProperty("Content");
        expect(screen.getByRole("button", { name: "Шукати в тексті" })).toHaveAttribute("aria-pressed", "true");
    });

    it("shows the overdue documents alone and all of them again", async () => {
        const calls = mockList();
        const { user } = renderList();
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        const toggle = screen.getByRole("button", { name: "Прострочені" });
        expect(toggle).toHaveAttribute("aria-pressed", "false");

        await user.click(toggle);

        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Scope: "AwaitingMe", Overdue: "true" }));
        expect(screen.getByRole("button", { name: "Прострочені" })).toHaveAttribute("aria-pressed", "true");

        await user.click(screen.getByRole("button", { name: "Прострочені" }));
        // The whole section was read when the page opened, so it comes from the cache: the address and the button tell.
        await waitFor(() => expect(screen.getByRole("button", { name: "Прострочені" })).toHaveAttribute("aria-pressed", "false"));
    });

    it("has a column of the deadlines only where there are any, and sorts by it", async () => {
        const calls = mockList([makeItem(), makeItem({ id: "doc-2", title: "Договір", dueAt: "2020-01-12T21:59:59Z" })]);
        const { user } = renderList();

        const row = (await screen.findByRole("link", { name: "Договір" })).closest("tr") as HTMLElement;
        expect(within(row).getByText(/^Прострочено на/)).toBeInTheDocument();
        await user.click(within(screen.getByRole("columnheader", { name: "Строк" })).getByRole("button"));

        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "due", Descending: "false" }));
    });

    it("leaves the documents with the user's own open resolutions", async () => {
        const calls = mockList();
        const { user } = renderList({ url: "/documents?scope=Accessible" });
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });

        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        await user.click(screen.getByRole("checkbox", { name: "З моїми дорученнями" }));

        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Scope: "Accessible", WithMyResolutions: "true" }));
        expect(screen.getByRole("checkbox", { name: "З моїми дорученнями" })).toBeChecked();
        expect(screen.getByRole("button", { name: "Прибрати фільтр: З моїми дорученнями" })).toBeInTheDocument();
    });

    it("does not offer the overdue filter in the archive", async () => {
        mockList([makeItem()]);
        const { user } = renderList({ url: "/documents?scope=Archive&overdue=true" });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(screen.queryByRole("button", { name: /Прострочені/ })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        expect(screen.getByRole("checkbox", { name: "Показувати додатки окремо" })).toBeInTheDocument();
        expect(screen.queryByRole("checkbox", { name: "Прострочені" })).not.toBeInTheDocument();
        expect(screen.queryByRole("columnheader", { name: "Строк" })).not.toBeInTheDocument();
    });

    it("shows a skeleton while the registry loads", async () => {
        mockApi("get", "/api/v1/documents", () => new Promise(() => undefined));
        renderList();

        expect(await screen.findByRole("status", { name: "Завантаження" })).toBeInTheDocument();
    });

    it("renders every column of a row", async () => {
        mockList([makeItem()]);
        renderList();

        const link = await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(link).toHaveAttribute("href", "/documents/doc-1");
        const row = link.closest("tr");
        expect(row).not.toBeNull();
        const cells = within(row as HTMLElement);
        expect(cells.getByText("Наказ · Відділ кадрів")).toBeInTheDocument();
        expect(cells.getByText("2026/0001")).toBeInTheDocument();
        expect(cells.getByText("На розгляді")).toBeInTheDocument();
        expect(cells.getByText("1 / 3")).toBeInTheDocument();
        expect(cells.getByText("Коваленко Марія Андріївна")).toBeInTheDocument();
        // The day; the moment is in the tooltip.
        expect(cells.getByText("01.11.2026")).toHaveAttribute("title", "01.11.2026, 11:30");
        expect(cells.queryByText("Ваш підпис")).not.toBeInTheDocument();
        // The title is the one link of the row, and the row itself opens it: there is no column of buttons.
        expect(cells.getAllByRole("link")).toHaveLength(1);
        expect(screen.queryByRole("columnheader", { name: "Дії" })).not.toBeInTheDocument();
    });

    it("marks a document awaiting my signature, in the section of such documents too", async () => {
        mockList([makeItem({ awaitedRole: "Sign" }), makeItem({ id: "doc-2", title: "Договір оренди" })]);
        const { unmount } = renderList({ state: { view: "scope=Involved" } });

        const link = await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        const row = within(link.closest("tr") as HTMLElement);
        expect(row.getByText("Ваш підпис")).toBeInTheDocument();
        expect(row.getAllByRole("link")).toHaveLength(1);
        expect(screen.getAllByText("Ваш підпис")).toHaveLength(1);
        unmount();

        renderList();
        expect(await screen.findByText("Ваш підпис")).toBeInTheDocument();
    });

    it("opens a document by a press anywhere in its row, but not by its check box", async () => {
        mockList([makeItem({ awaitedRole: "Sign", canAct: true, tags: ["відпустки", "кадри"] })]);
        const { user } = renderList();

        const box = await screen.findByRole("checkbox", { name: /^Вибрати документ/ });
        await user.click(box);
        expect(box).toBeChecked();
        expect(screen.getByRole("heading", { name: "Документи" })).toBeInTheDocument();
        expect(screen.getByText("Теги: відпустки, кадри")).toBeInTheDocument();

        await user.click(screen.getByText("Коваленко Марія Андріївна"));
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it.each([
        ["Approve", "Ваше погодження"],
        ["Acknowledge", "Ваше ознайомлення"],
    ] as const)("names what a document asks of a person whose role is %s", async (awaitedRole, badge) => {
        mockList([makeItem({ awaitedRole })]);
        renderList({ state: { view: "scope=Involved" } });

        expect(await screen.findByText(badge)).toBeInTheDocument();
        expect(screen.queryByText("Ваш підпис")).not.toBeInTheDocument();
    });

    it("says what waits for the signature in the other organizations", async () => {
        mockList([]);
        renderList({ organizations: [awaiting("ORG", 2), awaiting("FUND", 3), awaiting("LAB", 0)] });

        expect(await screen.findByRole("link", { name: "Ще очікують на Вас в іншій організації: FUND (3)" })).toHaveAttribute(
            "href",
            "/o/FUND/documents?scope=AwaitingMe",
        );
        expect(screen.getAllByRole("link", { name: /Ще очікують на Вас/ })).toHaveLength(1);
    });

    it("asks about the other organizations only in the section of documents to sign", async () => {
        mockList();
        const { dashboard } = renderList({ state: { view: "scope=Authored" }, organizations: [awaiting("FUND", 3)] });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(dashboard).toHaveLength(0);
        expect(screen.queryByText(/Ще очікують на Вас/)).not.toBeInTheDocument();
    });

    it.each([
        ["Draft", "Чернетка"],
        ["Signed", "Підписано"],
        ["Approved", "Погоджено"],
        ["Rejected", "Відхилено"],
        // Among the documents signed this month.
        ["Archived", "В архіві"],
    ] as const)("names the state %s", async (status, text) => {
        mockList([makeItem({ status })]);
        renderList();

        const link = await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(within(link.closest("tr") as HTMLElement).getByText(text)).toBeInTheDocument();
    });

    it("offers a new document only to users who may create documents", async () => {
        mockList();
        renderList();

        expect(await screen.findByRole("link", { name: "Новий документ" })).toHaveAttribute("href", "/documents/new");
    });

    it("hides the new document action without documents.create", async () => {
        mockList();
        renderList({ user: makeUser({ permissions: ["documents.view"] }) });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(screen.queryByRole("link", { name: "Новий документ" })).not.toBeInTheDocument();
    });

    it.each([
        ["Створені мною", "Authored"],
        ["Я в маршруті", "Involved"],
        ["Підписані мною", "SignedByMe"],
        ["Усі доступні", "Accessible"],
        ["Архів", "Archive"],
        ["Очікують на мене", "AwaitingMe"],
    ] as const)("switches to the section «%s»", async (name, scope) => {
        const calls = mockList();
        const { user, router } = renderList({ state: { view: "scope=Involved&status=Draft&page=3" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("link", { name: new RegExp(name) }));

        await waitFor(() => expect(lastQuery(calls).Scope).toBe(scope));
        // A section starts over: filters and paging are dropped.
        expect(lastQuery(calls)).toEqual({ Scope: scope, Page: "1", PageSize: "10", Descending: "false" });
        expect(screen.getByRole("link", { name: new RegExp(name) })).toHaveAttribute("aria-current", "page");
        expect(router.state.location.pathname).toBe("/documents");
        expect(router.state.location.state).toMatchObject({ view: `scope=${scope}` });
    });

    it("restores the view from the history state", async () => {
        const calls = mockList();
        renderList({
            state: {
                view: `scope=Authored&status=Draft&type=${typeIds.memo}&search=графік&page=2&pageSize=50&sortBy=title&descending=true`,
            },
        });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls)).toEqual({
            Scope: "Authored",
            Status: "Draft",
            TypeId: typeIds.memo,
            Search: "графік",
            Page: "2",
            PageSize: "50",
            SortBy: "title",
            Descending: "true",
        });
        expect(screen.getByRole("searchbox", { name: "Назва або номер" })).toHaveValue("графік");
        expect(screen.getByRole("combobox", { name: "Статус" })).toHaveTextContent("Чернетка");
        expect(screen.getByRole("combobox", { name: "Вид документа" })).toHaveTextContent("Службова записка");
        expect(screen.getByRole("link", { name: /Створені мною/ })).toHaveAttribute("aria-current", "page");
    });

    it("moves a query string of the address into the history state", async () => {
        const calls = mockList();
        const { router } = renderList({ url: "/documents?scope=SignedByMe" });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await waitFor(() => expect(router.state.location.search).toBe(""));
        expect(router.state.location.state).toMatchObject({ view: "scope=SignedByMe" });
        expect(lastQuery(calls).Scope).toBe("SignedByMe");
    });

    it("lists the documents signed this month from the home page's card, and all of them again", async () => {
        const calls = mockList();
        const { user } = renderList({ url: "/documents?scope=SignedByMe&signed=month" });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls)).toMatchObject({ Scope: "SignedByMe", SignedThisMonth: "true" });
        const period = screen.getByRole("combobox", { name: "Коли підписано" });
        expect(period).toHaveTextContent("Цього місяця");
        await user.click(period);
        await user.click(screen.getByRole("option", { name: "За весь час" }));

        await waitFor(() => expect(lastQuery(calls).SignedThisMonth).toBeUndefined());
    });

    it("asks when a document was signed only in the section of signed ones", async () => {
        const calls = mockList();
        renderList({ state: { view: "scope=Authored&signed=month" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls).SignedThisMonth).toBeUndefined();
        expect(screen.queryByRole("combobox", { name: "Коли підписано" })).not.toBeInTheDocument();
    });

    it("shows in the archive the state a document had before, without a filter of states", async () => {
        const calls = mockList([makeItem({ status: "Archived", archivedFrom: "Rejected" })]);
        const { user } = renderList({ state: { view: "scope=Archive&status=Draft" } });

        const link = await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(within(link.closest("tr") as HTMLElement).getByText("Відхилено")).toBeInTheDocument();
        expect(screen.getByText("Статус до архіву")).toBeInTheDocument();
        expect(lastQuery(calls)).toEqual({ Scope: "Archive", Page: "1", PageSize: "10", Descending: "false" });
        expect(screen.queryByRole("combobox", { name: "Статус" })).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Статус до архіву" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Scope: "Archive", SortBy: "status", Descending: "false" }));
    });

    it("has no filter of states where every document has the same one", async () => {
        const calls = mockList();
        renderList({ state: { view: "status=Rejected" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls).Status).toBeUndefined();
        expect(screen.queryByRole("combobox", { name: "Статус" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути все" })).not.toBeInTheDocument();
    });

    it("says what an empty archive is for and reminds of it when a search finds nothing elsewhere", async () => {
        mockList([]);
        const { unmount } = renderList({ state: { view: "scope=Archive" } });
        expect(await screen.findByText("Архів порожній")).toBeInTheDocument();
        unmount();

        renderList({ state: { view: "scope=Authored&search=наказ" } });
        expect(await screen.findByText(/може бути на вкладці «Архів»/)).toBeInTheDocument();
    });

    it("ignores unknown or invalid values of the view", async () => {
        const calls = mockList();
        renderList({ state: { view: "scope=Everything&status=Lost&page=-2&pageSize=abc" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls)).toEqual({ Scope: "AwaitingMe", Page: "1", PageSize: "10", Descending: "false" });
    });

    it("searches on Enter and returns to the first page", async () => {
        const calls = mockList();
        const { user, router } = renderList({ state: { view: "scope=Accessible&page=4" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.type(screen.getByRole("searchbox", { name: "Назва або номер" }), "  2026/0001 {Enter}");

        await waitFor(() => expect(lastQuery(calls).Search).toBe("2026/0001"));
        expect(lastQuery(calls)).toMatchObject({ Scope: "Accessible", Page: "1" });
        expect(router.state.location.state).toMatchObject({ view: "scope=Accessible&search=2026%2F0001" });
    });

    it("searches a moment after the user stops typing", async () => {
        const calls = mockList();
        const { user } = renderList();

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.type(screen.getByRole("searchbox", { name: "Назва або номер" }), "відпусток");

        await waitFor(() => expect(lastQuery(calls).Search).toBe("відпусток"));
    });

    it("clears the search", async () => {
        const calls = mockList();
        const { user } = renderList({ state: { view: "search=графік" } });

        const search = await screen.findByRole("searchbox", { name: "Назва або номер" });
        await user.clear(search);
        await user.keyboard("{Enter}");

        await waitFor(() => expect(lastQuery(calls).Search).toBeUndefined());
    });

    it("filters by state and resets the page", async () => {
        const calls = mockList();
        const { user } = renderList({ state: { view: "scope=Authored&page=2" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("combobox", { name: "Статус" }));
        const options = screen.getAllByRole("option").map((option) => option.textContent);
        expect(options).toEqual(["Усі статуси", "Чернетка", "На розгляді", "Підписано", "Погоджено", "Відхилено", "Анульовано"]);
        await user.click(screen.getByRole("option", { name: "Підписано" }));

        await waitFor(() => expect(lastQuery(calls).Status).toBe("Signed"));
        expect(lastQuery(calls).Page).toBe("1");
    });

    it("removes the state filter with «Усі статуси»", async () => {
        const calls = mockList();
        const { user } = renderList({ state: { view: "scope=Authored&status=Rejected" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("combobox", { name: "Статус" }));
        await user.click(screen.getByRole("option", { name: "Усі статуси" }));

        await waitFor(() => expect(lastQuery(calls).Status).toBeUndefined());
    });

    it("resets the filters above the list with one button", async () => {
        const calls = mockList();
        const { user, router } = renderList({
            state: { view: `scope=Authored&status=Draft&type=${typeIds.memo}&tag=кадри&search=графік&content=true&annexes=true&page=2` },
        });

        await user.click(await screen.findByRole("button", { name: "Скинути все" }));

        await waitFor(() => expect(lastQuery(calls)).toEqual({ Scope: "Authored", Page: "1", PageSize: "10", Descending: "false" }));
        expect(router.state.location.state).toMatchObject({ view: "scope=Authored" });
        expect(screen.queryByRole("button", { name: "Скинути все" })).not.toBeInTheDocument();
    });

    it("keeps the section, the order and the page size when the filters are reset", async () => {
        const calls = mockList();
        const { user } = renderList({
            state: { view: "scope=Accessible&status=Signed&from=2026-11-01&pageSize=50&sortBy=title&descending=true&page=3" },
        });

        await user.click(await screen.findByRole("button", { name: "Скинути все" }));

        await waitFor(() =>
            expect(lastQuery(calls)).toEqual({
                Scope: "Accessible",
                Page: "1",
                PageSize: "50",
                SortBy: "title",
                Descending: "true",
            }),
        );
    });

    it("says how many documents were found only while something narrows the list", async () => {
        mockList([makeItem()], { totalCount: 7 });
        const { user } = renderList();
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(screen.queryByText(/^Знайдено:/)).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Прострочені" }));

        expect(await screen.findByText("Знайдено: 7")).toBeInTheDocument();
        // A filter of the row shows its state itself.
        expect(screen.queryByRole("list", { name: "Увімкнені фільтри" })).not.toBeInTheDocument();
    });

    it("filters by type", async () => {
        const calls = mockList();
        const { user } = renderList();

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("combobox", { name: "Вид документа" }));
        expect(await screen.findAllByRole("option")).toHaveLength(5);
        await user.click(screen.getByRole("option", { name: "Договір" }));

        await waitFor(() => expect(lastQuery(calls).TypeId).toBe(typeIds.contract));
    });

    it("sends the further filters to the server and resets them with the others", async () => {
        const calls = mockList();
        mockApi("get", "/api/v1/documents/filter-people", []);
        mockApi("get", "/api/v1/documents/filter-units", []);
        const { user } = renderList({
            state: { view: "scope=Accessible&from=2026-11-01&to=2026-11-05&author=u-1&unit=unit-1&participant=u-2&page=2" },
        });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls)).toEqual({
            Scope: "Accessible",
            CreatedFrom: "2026-11-01",
            CreatedTo: "2026-11-05",
            AuthorId: "u-1",
            UnitId: "unit-1",
            ParticipantId: "u-2",
            Page: "2",
            PageSize: "10",
            Descending: "false",
        });

        await user.click(screen.getByRole("button", { name: "Скинути все" }));

        await waitFor(() => expect(lastQuery(calls)).toEqual({ Scope: "Accessible", Page: "1", PageSize: "10", Descending: "false" }));
    });

    it("takes one of the further filters off and returns to the first page", async () => {
        const calls = mockList();
        const { user } = renderList({ state: { view: "from=2026-11-01&to=2026-11-05&page=3" } });

        await user.click(await screen.findByRole("button", { name: "Прибрати фільтр: Створено від: 01.11.2026" }));

        await waitFor(() => expect(lastQuery(calls).CreatedFrom).toBeUndefined());
        expect(lastQuery(calls)).toMatchObject({ CreatedTo: "2026-11-05", Page: "1" });
    });

    it("shows the tags of a document, asks for all the chosen ones and takes one off", async () => {
        const calls = mockList([makeItem({ tags: ["закупівлі"] })]);
        const { user } = renderList({ state: { view: "tag=кадри&tag=2026&page=3" } });

        expect(await screen.findByText("Теги: закупівлі")).toBeInTheDocument();
        expect(calls.at(-1)?.query.getAll("Tags")).toEqual(["кадри", "2026"]);

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Тег: кадри" }));

        await waitFor(() => expect(calls.at(-1)?.query.getAll("Tags")).toEqual(["2026"]));
        expect(lastQuery(calls).Page).toBe("1");
    });

    it("ignores a day that is no day", async () => {
        const calls = mockList();
        renderList({ state: { view: "from=yesterday" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(lastQuery(calls).CreatedFrom).toBeUndefined();
    });

    it("removes the type filter with «Усі види»", async () => {
        const calls = mockList();
        const { user } = renderList({ state: { view: `type=${typeIds.act}` } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("combobox", { name: "Вид документа" }));
        await user.click(screen.getByRole("option", { name: "Усі види" }));

        await waitFor(() => expect(lastQuery(calls).TypeId).toBeUndefined());
    });

    it("sorts by a column, ascending first, then descending", async () => {
        const calls = mockList();
        const { user } = renderList();

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("button", { name: "Номер" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "number", Descending: "false" }));

        await user.click(screen.getByRole("button", { name: "Номер" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "number", Descending: "true" }));
    });

    it("sorts by every column of values", async () => {
        const calls = mockList([makeItem({ dueAt: "2020-01-12T21:59:59Z" })]);
        const { user } = renderList({ state: { view: "scope=Accessible" } });
        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });

        for (const [heading, key] of [
            ["Документ", "title"],
            ["Номер", "number"],
            ["Статус", "status"],
            ["Виконано", "signatures"],
            ["Автор", "author"],
            ["Створено", "created"],
            ["Строк", "due"],
        ] as const) {
            await user.click(within(await screen.findByRole("columnheader", { name: heading })).getByRole("button"));
            await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: key, Descending: "false" }));
        }
    });

    it("pages through the registry and keeps the page in the history state", async () => {
        const calls = mockList([makeItem()], { page: 1, pageSize: 10, totalCount: 45 });
        const { user, router } = renderList({ state: { view: "scope=Accessible" } });

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        expect(screen.getByText("1–10 з 45")).toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));

        await waitFor(() => expect(lastQuery(calls).Page).toBe("2"));
        expect(router.state.location.state).toMatchObject({ view: "scope=Accessible&page=2" });
    });

    it("changes the page size", async () => {
        const calls = mockList([makeItem()], { totalCount: 45 });
        const { user } = renderList();

        await screen.findByRole("link", { name: "Про затвердження графіка відпусток" });
        await user.click(screen.getByRole("combobox", { name: "На сторінці" }));
        await user.click(screen.getByRole("option", { name: "50" }));

        await waitFor(() => expect(lastQuery(calls).PageSize).toBe("50"));
    });

    it("says nothing awaits my signature when the section is empty", async () => {
        mockList([]);
        renderList();

        expect(await screen.findByText("Немає документів, що очікують на Вас")).toBeInTheDocument();
        expect(screen.getByText("Коли надійде Ваша черга, документ з'явиться тут, а Ви отримаєте сповіщення.")).toBeInTheDocument();
    });

    it("suggests changing the filters when a search finds nothing", async () => {
        mockList([]);
        renderList({ state: { view: "search=немає" } });

        expect(await screen.findByText("Документів не знайдено")).toBeInTheDocument();
        expect(screen.getByText("Змініть пошук або фільтри. Документ також може бути на вкладці «Архів».")).toBeInTheDocument();
    });

    it("offers to search everywhere and to reset the filters when a search finds nothing", async () => {
        const calls = mockList([]);
        const { user } = renderList({ state: { view: "scope=Authored&status=Draft&search=наказ" } });

        await user.click(await screen.findByRole("link", { name: "Шукати в усіх доступних" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Scope: "Accessible", Search: "наказ" }));
        expect(lastQuery(calls).Status).toBeUndefined();
        await waitFor(() => expect(screen.queryByRole("link", { name: "Шукати в усіх доступних" })).not.toBeInTheDocument());

        await user.click(screen.getByRole("button", { name: "Скинути фільтри" }));
        await waitFor(() => expect(lastQuery(calls).Search).toBeUndefined());
        expect(lastQuery(calls).Scope).toBe("Accessible");
        expect(screen.getByRole("searchbox", { name: "Назва або номер" })).toHaveValue("");
    });

    it("says what another empty section is for", async () => {
        mockList([]);
        renderList({ state: { view: "scope=Authored" } });

        expect(await screen.findByText("Документів ще немає")).toBeInTheDocument();
        expect(screen.getByText("Тут будуть документи, які Ви створите.")).toBeInTheDocument();
        // One in the page's header, one where the list would be.
        expect(screen.getAllByRole("link", { name: "Новий документ" })).toHaveLength(2);
    });

    it("offers no new document in an empty section to someone who may not create one", async () => {
        mockList([]);
        renderList({ state: { view: "scope=Authored" }, user: makeUser({ permissions: ["documents.view"] }) });

        expect(await screen.findByText("Документів ще немає")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Новий документ" })).not.toBeInTheDocument();
    });

    it("shows the server's message when the registry fails to load", async () => {
        mockApi("get", "/api/v1/documents", () => problem(403, "forbidden", "Немає доступу до документів."));
        renderList();

        expect(await screen.findByText("Немає доступу до документів.")).toBeInTheDocument();
    });

    it("shows a general message when the server cannot be reached", async () => {
        mockApi("get", "/api/v1/documents", () => Response.error());
        renderList();

        expect(await screen.findByRole("alert")).toHaveTextContent(/Не вдалося зв'язатися з сервером|Не вдалося завантажити документи/);
    });

    it("opens a document from its row", async () => {
        mockList();
        const { user } = renderList();

        await user.click(await screen.findByRole("link", { name: "Про затвердження графіка відпусток" }));

        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("counts the annexes in the row of their document and shows them apart on request", async () => {
        const calls = mockList([makeItem({ annexCount: 3 })]);
        const { user } = renderList();

        expect(await screen.findByText("+3 додатки")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        await user.click(screen.getByRole("checkbox", { name: "Показувати додатки окремо" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("ShowAnnexes")).toBe("true"));
        expect(screen.getByRole("checkbox", { name: "Показувати додатки окремо" })).toBeChecked();
        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Додатки окремо" }));
        await waitFor(() => expect(screen.getByRole("checkbox", { name: "Показувати додатки окремо" })).not.toBeChecked());
    });

    it("marks an imported document and offers the import only with its permission", async () => {
        mockList([makeItem({ origin: "Imported", status: "Signed" })]);
        const { unmount } = renderList();

        expect(await screen.findByText("Імпортовано")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Імпорт" })).toHaveAttribute("href", "/documents/import");
        unmount();

        renderList({ user: makeUser({ permissions: ["documents.view", "documents.create"] }) });
        await screen.findByRole("link", { name: "Новий документ" });
        expect(screen.queryByRole("link", { name: "Імпорт" })).not.toBeInTheDocument();
    });

    it("puts several completed documents into a case, one after another", async () => {
        mockList([
            makeItem({ status: "Signed" }),
            makeItem({ id: "doc-2", title: "Другий наказ", status: "Approved" }),
            makeItem({ id: "doc-3", title: "Незавершений наказ" }),
        ]);
        mockApi("get", "/api/v1/case-files", makePage([makeCaseOption()]));
        const put = mockApi("put", "/api/v1/documents/{id}/case-file", 204);
        const { user } = renderList({ url: "/documents?scope=Accessible" });

        await user.click(await screen.findByRole("button", { name: "Розкласти по справах" }));
        expect(screen.queryByRole("checkbox", { name: "Вибрати документ «Незавершений наказ»" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("checkbox", { name: "Вибрати всі на сторінці" }));
        await user.click(screen.getByRole("button", { name: "Покласти вибрані до справи" }));
        const dialog = await screen.findByRole("dialog");
        await user.click(await within(dialog).findByRole("button", { name: /Листування з установами/ }));
        await user.click(within(dialog).getByRole("button", { name: "Покласти до справи" }));

        expect(await screen.findByText("Документи покладено до справи 02-01")).toBeInTheDocument();
        expect(put.map((call) => call.path)).toEqual(["/api/v1/documents/doc-1/case-file", "/api/v1/documents/doc-2/case-file"]);
    });

    it("offers the filing only to those who keep the cases", async () => {
        mockList([makeItem({ status: "Signed" })]);
        renderList({ url: "/documents?scope=Accessible", user: makeUser({ permissions: ["documents.view"] }) });

        await screen.findByText("Про затвердження графіка відпусток");
        expect(screen.queryByRole("button", { name: "Розкласти по справах" })).not.toBeInTheDocument();
    });
});
