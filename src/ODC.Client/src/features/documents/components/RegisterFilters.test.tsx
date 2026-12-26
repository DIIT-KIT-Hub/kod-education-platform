import { act, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { authContextQuery } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { makeAuthContext, makeOrganization, makePage } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";
import { makeCaseOption, makeTypeOptions } from "@/features/documents/testing/helpers";
import { RegisterFilters } from "./RegisterFilters";

/** The filters of a section without any narrowing. */
const base: DocumentFilters = { scope: "Accessible", page: 1, pageSize: 10, descending: false };

/** The person the filters of the tests name. */
const person = { id: "u-7", fullName: "Бондар Богдан", position: "Інженер", photoId: null };

/**
 * Renders the toolbar.
 * @param filters The filters that are on.
 * @param found How many documents were found.
 * @returns The rendered element and the changes it asked for.
 */
function renderFilters(filters: Partial<DocumentFilters> = {}, found?: number) {
    const onFilter = vi.fn();
    const onTags = vi.fn();
    const onReset = vi.fn();
    const page = renderPage(
        <RegisterFilters
            filters={{ ...base, ...filters }}
            inTexts={false}
            filtered={false}
            found={found}
            onFilter={onFilter}
            onTags={onTags}
            onReset={onReset}
        />,
    );
    return { onFilter, onTags, onReset, ...page };
}

/**
 * The names of the groups in the open panel, in their order (a range of dates is a group inside its own).
 * @returns The names.
 */
function groupNames(): (string | null | undefined)[] {
    return screen.getAllByRole("group").map((group) => group.querySelector("legend")?.textContent);
}

beforeEach(() => {
    mockApi("get", "/api/v1/document-types", makeTypeOptions());
    mockApi("get", "/api/v1/documents/filter-units", [
        { id: "unit-a", name: "Міністерство", code: "A", isOrganization: true, depth: 0 },
        { id: "unit-hr", name: "Відділ кадрів", code: "A-HR", isOrganization: false, depth: 1 },
    ]);
});

describe("RegisterFilters", () => {
    it("keeps the filters folded until they are asked for", async () => {
        const { user } = renderFilters();
        const toggle = screen.getByRole("button", { name: "Фільтри" });
        expect(toggle).toHaveAttribute("aria-expanded", "false");
        expect(screen.queryByLabelText("Створено від")).not.toBeInTheDocument();

        await user.click(toggle);

        expect(toggle).toHaveAttribute("aria-expanded", "true");
        expect(screen.getByLabelText("Створено від")).toBeInTheDocument();
        expect(screen.getByLabelText("Створено до")).toBeInTheDocument();
    });

    it("groups the further filters by what they are about", async () => {
        const { user } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        expect(groupNames()).toEqual(["Документ", "Дати", "Створено", "Люди й підрозділи", "Пов'язане"]);
        const ofDocument = within(screen.getByRole("group", { name: "Документ" }));
        expect(ofDocument.getByRole("combobox", { name: "Походження" })).toBeInTheDocument();
        expect(ofDocument.getByRole("textbox", { name: "Теги" })).toBeInTheDocument();
        expect(ofDocument.getAllByRole("checkbox")).toHaveLength(3);
        const people = within(screen.getByRole("group", { name: "Люди й підрозділи" }));
        expect(people.getByRole("combobox", { name: "Підрозділ" })).toBeInTheDocument();
        expect(people.getByRole("searchbox", { name: "Автор" })).toBeInTheDocument();
        expect(people.getByRole("searchbox", { name: "Людина в маршруті" })).toBeInTheDocument();
        const related = within(screen.getByRole("group", { name: "Пов'язане" }));
        expect(related.getByRole("searchbox", { name: "Контрагент" })).toBeInTheDocument();
        expect(related.getByRole("searchbox", { name: "Справа" })).toBeInTheDocument();
    });

    it.each([
        ["AwaitingMe", ["Вид документа"], true],
        ["Authored", ["Статус", "Вид документа"], false],
        ["Involved", ["Статус", "Вид документа"], false],
        ["SignedByMe", ["Вид документа", "Коли підписано"], false],
        ["Accessible", ["Статус", "Вид документа"], false],
        ["Archive", ["Вид документа"], false],
    ] as const)("keeps at most three quick filters in the row of the section %s", async (scope, selects, overdue) => {
        renderFilters({ scope });

        expect(await screen.findByRole("button", { name: "Шукати в тексті" })).toBeInTheDocument();
        expect(screen.getAllByRole("combobox").map((select) => select.getAttribute("aria-label"))).toEqual(selects);
        expect(screen.queryAllByRole("button", { name: "Прострочені" })).toHaveLength(overdue ? 1 : 0);
    });

    it("keeps in the panel what the row of a section has no room for", async () => {
        const { user, onFilter } = renderFilters({ scope: "SignedByMe", status: "Signed", overdue: true });

        const chips = within(screen.getByRole("list", { name: "Увімкнені фільтри" }));
        expect(chips.getAllByRole("button").map((chip) => chip.textContent)).toEqual(["Статус: Підписано", "Прострочені"]);
        await user.click(screen.getByRole("button", { name: "Фільтри (2)" }));
        expect(screen.getByRole("combobox", { name: "Статус" })).toHaveTextContent("Підписано");

        await user.click(screen.getByRole("checkbox", { name: "Прострочені" }));
        expect(onFilter).toHaveBeenLastCalledWith("overdue", "");
    });

    it("resets everything with one button and says how many documents were found", async () => {
        const { user, onReset } = renderFilters({ origin: "Imported" }, 12);
        expect(screen.getByText("Знайдено: 12")).toBeInTheDocument();
        expect(screen.getByText("Походження: імпортовані")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Скинути все" }));

        expect(onReset).toHaveBeenCalledOnce();
    });

    it("offers no reset while nothing narrows the list", () => {
        renderFilters({ status: undefined }, 12);

        expect(screen.queryByText(/^Знайдено/)).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути все" })).not.toBeInTheDocument();
    });

    it("filters by a unit", async () => {
        const { user, onFilter } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        await user.click(screen.getByRole("combobox", { name: "Підрозділ" }));
        await user.click(await screen.findByRole("option", { name: /Відділ кадрів/ }));

        expect(onFilter).toHaveBeenCalledWith("unit", "unit-hr");
    });

    it("finds an author by name and filters by them", async () => {
        const calls = mockApi("get", "/api/v1/documents/filter-people", [person]);
        const { user, onFilter } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        await user.type(screen.getByRole("searchbox", { name: "Автор" }), "Бондар");
        await user.click(await screen.findByRole("button", { name: /Бондар Богдан/ }));

        expect(calls.at(-1)?.query.get("term")).toBe("Бондар");
        expect(onFilter).toHaveBeenCalledWith("author", "u-7");
    });

    it("filters by a case and names it in the chip", async () => {
        const options = mockApi("get", "/api/v1/case-files", makePage([makeCaseOption()]));
        mockApi("get", "/api/v1/case-files/{id}", { id: "case-1", year: 2026, index: "01-05", title: "Накази" });
        const { user, onFilter } = renderFilters({ caseFileId: "case-1" });

        await user.click(await screen.findByRole("button", { name: "Прибрати фільтр: Справа: 01-05 (2026)" }));
        expect(onFilter).toHaveBeenCalledWith("case", "");

        await user.click(screen.getByRole("button", { name: "Фільтри (1)" }));
        expect(options).toHaveLength(0);
        await user.type(screen.getByRole("searchbox", { name: "Справа" }), "Лист");
        await user.click(await screen.findByRole("button", { name: /Листування з установами/ }));

        expect(options.at(-1)?.query.get("Search")).toBe("Лист");
        expect(options.at(-1)?.query.has("Kept")).toBe(false);
        expect(onFilter).toHaveBeenCalledWith("case", "case-7");
    });

    it("filters by a counterparty and names it in the chip", async () => {
        // The handlers are matched newest first: the fixed address is registered after the one with a parameter.
        mockApi("get", "/api/v1/counterparties/{id}", { id: "cp-2", name: "ФОП Коваль" });
        mockApi("get", "/api/v1/counterparties/options", [
            { id: "cp-1", kind: "LegalEntity", name: "ТОВ «Приклад»", shortName: null, code: "12345678" },
        ]);
        const { user, onFilter } = renderFilters({ counterpartyId: "cp-2" });
        await user.click(await screen.findByRole("button", { name: "Прибрати фільтр: Контрагент: ФОП Коваль" }));
        expect(onFilter).toHaveBeenCalledWith("counterparty", "");

        await user.click(screen.getByRole("button", { name: "Фільтри (1)" }));
        await user.type(screen.getByRole("searchbox", { name: "Контрагент" }), "при");
        await user.click(await screen.findByRole("button", { name: /ТОВ «Приклад»/ }));

        expect(onFilter).toHaveBeenCalledWith("counterparty", "cp-1");
    });

    it("says when nobody is found", async () => {
        mockApi("get", "/api/v1/documents/filter-people", []);
        const { user } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        await user.type(screen.getByRole("searchbox", { name: "Людина в маршруті" }), "Нема");

        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();
    });

    it("shows the filters that are on as chips and takes one off", async () => {
        const calls = mockApi("get", "/api/v1/documents/filter-people", [person]);
        const { user, onFilter } = renderFilters({ createdFrom: "2026-11-01", authorId: "u-7", unitId: "unit-hr" });

        const chips = within(screen.getByRole("list", { name: "Увімкнені фільтри" }));
        expect(chips.getAllByRole("button")).toHaveLength(3);
        expect(chips.getByText("Створено від: 01.11.2026")).toBeInTheDocument();
        expect(await chips.findByText("Автор: Бондар Богдан")).toBeInTheDocument();
        expect(await chips.findByText("Підрозділ: Відділ кадрів")).toBeInTheDocument();
        expect(calls[0]?.query.get("personId")).toBe("u-7");
        expect(screen.getByRole("button", { name: "Фільтри (3)" })).toBeInTheDocument();

        await user.click(chips.getByRole("button", { name: "Прибрати фільтр: Автор: Бондар Богдан" }));

        expect(onFilter).toHaveBeenCalledWith("author", "");
    });

    it("adds a tag offered by its beginning and takes one off", async () => {
        mockApi("get", "/api/v1/documents/tags", ["Закупівлі", "Закони"]);
        const { user, onTags } = renderFilters({ tags: ["кадри"] });
        await user.click(screen.getByRole("button", { name: "Фільтри (1)" }));

        await user.type(screen.getByRole("textbox", { name: "Теги" }), "зак");
        await user.click(await screen.findByRole("button", { name: "Закупівлі" }));
        expect(onTags).toHaveBeenLastCalledWith(["кадри", "Закупівлі"]);

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Тег: кадри" }));
        expect(onTags).toHaveBeenLastCalledWith([]);
    });

    it("exports what the filters find", async () => {
        const saved = captureDownloads();
        const calls = mockApi("post", "/api/v1/document-exports", () => file("documents-20261109-1200.csv"));
        const { user } = renderFilters({ createdTo: "2026-11-05", status: "Signed", search: "наказ" });

        await user.click(screen.getByRole("button", { name: "Експорт CSV" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.body).toEqual({
            format: "Csv",
            scope: "Accessible",
            status: "Signed",
            createdTo: "2026-11-05",
            search: "наказ",
            descending: false,
        });
        expect(await screen.findByText(/Експорт завершено/)).toBeInTheDocument();
        expect(saved.map((item) => item.name)).toEqual(["documents-20261109-1200.csv"]);
    });

    it("says why an export was refused and offers it again", async () => {
        mockApi("post", "/api/v1/document-exports", () => problem(400, "export_too_large", "Знайдено понад 10000 документів."));
        const { user } = renderFilters();

        await user.click(screen.getByRole("button", { name: "Експорт XLSX" }));

        expect(await screen.findByText("Знайдено понад 10000 документів.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Експорт XLSX" })).toBeEnabled());
    });

    it("offers a guest the document's own filters and the days alone, no search in the texts and no export", async () => {
        const { user, queryClient } = renderFilters();
        act(() => {
            queryClient.setQueryData(authContextQuery.queryKey, {
                ...makeAuthContext(),
                organization: makeOrganization({ access: "Guest" }),
            });
        });

        await waitFor(() => expect(screen.queryByRole("button", { name: "Експорт CSV" })).not.toBeInTheDocument());
        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        expect(screen.getByLabelText("Створено від")).toBeInTheDocument();
        expect(groupNames()).toEqual(["Документ", "Дати", "Створено"]);
        expect(screen.getByRole("combobox", { name: "Походження" })).toBeInTheDocument();
        expect(screen.queryByRole("combobox", { name: "Підрозділ" })).not.toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: "Теги" })).not.toBeInTheDocument();
        expect(screen.queryByRole("checkbox", { name: "З моїми дорученнями" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Шукати в тексті" })).not.toBeInTheDocument();
        // The search of the row is the only one left.
        expect(screen.getAllByRole("searchbox")).toHaveLength(1);
    });

    it("filters by where a document came from", async () => {
        const { user, onFilter } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        await user.click(screen.getByRole("combobox", { name: "Походження" }));
        await user.click(await screen.findByRole("option", { name: "Імпортовані" }));

        expect(onFilter).toHaveBeenCalledWith("origin", "Imported");
    });
});
