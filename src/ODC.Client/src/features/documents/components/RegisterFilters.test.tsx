import { act, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { authContextQuery } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { makeAuthContext, makeOrganization, makePage } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";
import { makeCaseOption } from "@/features/documents/testing/helpers";
import { RegisterFilters } from "./RegisterFilters";

/** The filters of a section without any narrowing. */
const base: DocumentFilters = { scope: "Accessible", page: 1, pageSize: 10, descending: false };

/** The person the filters of the tests name. */
const person = { id: "u-7", fullName: "Бондар Богдан", position: "Інженер", photoId: null };

/**
 * Renders the filters.
 * @param filters The filters that are on.
 * @returns The rendered element and the changes it asked for.
 */
function renderFilters(filters: Partial<DocumentFilters> = {}) {
    const onFilter = vi.fn();
    const onTags = vi.fn();
    return { onFilter, onTags, ...renderPage(<RegisterFilters filters={{ ...base, ...filters }} onFilter={onFilter} onTags={onTags} />) };
}

beforeEach(() => {
    mockApi("get", "/api/v1/documents/filter-units", [
        { id: "unit-a", name: "Міністерство", code: "A", isOrganization: true, depth: 0 },
        { id: "unit-hr", name: "Відділ кадрів", code: "A-HR", isOrganization: false, depth: 1 },
    ]);
});

describe("RegisterFilters", () => {
    it("keeps the filters folded until they are asked for", async () => {
        const { user } = renderFilters();
        const toggle = screen.getByRole("button", { name: "Більше фільтрів" });
        expect(toggle).toHaveAttribute("aria-expanded", "false");
        expect(screen.queryByLabelText("Створено від")).not.toBeInTheDocument();

        await user.click(toggle);

        expect(toggle).toHaveAttribute("aria-expanded", "true");
        expect(screen.getByLabelText("Створено від")).toBeInTheDocument();
        expect(screen.getByLabelText("Створено до")).toBeInTheDocument();
    });

    it("filters by a unit", async () => {
        const { user, onFilter } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Більше фільтрів" }));

        await user.click(screen.getByRole("combobox", { name: "Підрозділ" }));
        await user.click(await screen.findByRole("option", { name: /Відділ кадрів/ }));

        expect(onFilter).toHaveBeenCalledWith("unit", "unit-hr");
    });

    it("finds an author by name and filters by them", async () => {
        const calls = mockApi("get", "/api/v1/documents/filter-people", [person]);
        const { user, onFilter } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Більше фільтрів" }));

        await user.type(screen.getByRole("searchbox", { name: "Автор: прізвище" }), "Бондар");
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

        await user.click(screen.getByRole("button", { name: "Більше фільтрів (1)" }));
        expect(options).toHaveLength(0);
        await user.type(screen.getByRole("searchbox", { name: "Справа: індекс або заголовок" }), "Лист");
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

        await user.click(screen.getByRole("button", { name: "Більше фільтрів (1)" }));
        await user.type(screen.getByRole("searchbox", { name: "Контрагент: назва або код ЄДРПОУ" }), "при");
        await user.click(await screen.findByRole("button", { name: /ТОВ «Приклад»/ }));

        expect(onFilter).toHaveBeenCalledWith("counterparty", "cp-1");
    });

    it("says when nobody is found", async () => {
        mockApi("get", "/api/v1/documents/filter-people", []);
        const { user } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Більше фільтрів" }));

        await user.type(screen.getByRole("searchbox", { name: "Людина в маршруті: прізвище" }), "Нема");

        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();
    });

    it("shows the filters that are on as chips and takes one off", async () => {
        const calls = mockApi("get", "/api/v1/documents/filter-people", [person]);
        const { user, onFilter } = renderFilters({ createdFrom: "2026-11-01", authorId: "u-7", unitId: "unit-hr" });

        const chips = within(screen.getByRole("list", { name: "Увімкнені фільтри" }));
        expect(chips.getAllByRole("button")).toHaveLength(3);
        expect(chips.getByText("Створено від 01.11.2026")).toBeInTheDocument();
        expect(await chips.findByText("Автор: Бондар Богдан")).toBeInTheDocument();
        expect(await chips.findByText("Підрозділ: Відділ кадрів")).toBeInTheDocument();
        expect(calls[0]?.query.get("personId")).toBe("u-7");
        expect(screen.getByRole("button", { name: "Більше фільтрів (3)" })).toBeInTheDocument();

        await user.click(chips.getByRole("button", { name: "Прибрати фільтр: Автор: Бондар Богдан" }));

        expect(onFilter).toHaveBeenCalledWith("author", "");
    });

    it("adds a tag offered by its beginning and takes one off", async () => {
        mockApi("get", "/api/v1/documents/tags", ["Закупівлі", "Закони"]);
        const { user, onTags } = renderFilters({ tags: ["кадри"] });
        await user.click(screen.getByRole("button", { name: "Більше фільтрів (1)" }));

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

    it("offers a guest the days alone and no export", async () => {
        const { user, queryClient } = renderFilters();
        act(() => {
            queryClient.setQueryData(authContextQuery.queryKey, {
                ...makeAuthContext(),
                organization: makeOrganization({ access: "Guest" }),
            });
        });

        await waitFor(() => expect(screen.queryByRole("button", { name: "Експорт CSV" })).not.toBeInTheDocument());
        await user.click(screen.getByRole("button", { name: "Більше фільтрів" }));

        expect(screen.getByLabelText("Створено від")).toBeInTheDocument();
        expect(screen.queryByRole("combobox", { name: "Підрозділ" })).not.toBeInTheDocument();
        expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
    });

    it("filters by where a document came from", async () => {
        const { user, onFilter } = renderFilters();
        await user.click(screen.getByRole("button", { name: "Більше фільтрів" }));

        await user.click(screen.getByRole("combobox", { name: "Походження" }));
        await user.click(await screen.findByRole("option", { name: "Імпортовані" }));

        expect(onFilter).toHaveBeenCalledWith("origin", "Imported");
    });
});
