import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makePage, makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { makeCaseRow } from "@/features/casefiles/testing/helpers";
import { CaseFilesPage } from "./CaseFilesPage";

/**
 * Renders the list.
 * @param url The address with the view.
 * @param permissions The permissions of the user (every one by default).
 * @returns The rendered page.
 */
function renderList(url = "/case-files", permissions?: string[]) {
    return renderPage(<CaseFilesPage />, { path: "/case-files", url, ...(permissions ? { user: makeUser({ permissions }) } : {}) });
}

beforeEach(() => {
    mockApi("get", "/api/v1/case-files/years", [2026, 2025]);
});

describe("CaseFilesPage", () => {
    it("shows the nomenclature of the latest year and of a chosen one", async () => {
        const calls = mockApi("get", "/api/v1/case-files", makePage([makeCaseRow({ isHeld: true })]));
        const { user } = renderList();

        const row = (await screen.findByRole("link", { name: "Накази з кадрових питань" })).closest("tr") as HTMLElement;
        expect(within(row).getByText("5 років")).toBeInTheDocument();
        expect(within(row).getByText("Знищення заборонено")).toBeInTheDocument();
        expect(calls).toHaveLength(1);
        expect(calls[0]?.query.get("Year")).toBe("2026");

        await user.click(screen.getByRole("combobox", { name: "Рік номенклатури" }));
        await user.click(await screen.findByRole("option", { name: "2025" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("Year")).toBe("2025"));
    });

    it("opens a case by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/case-files", makePage([makeCaseRow()]));
        const { user } = renderList();

        await user.click(await screen.findByText("5 років"));
        expect(await navigatedTo()).toBe("/case-files/case-1");
    });

    it("copies the open cases into the next year after a confirmation", async () => {
        mockApi("get", "/api/v1/case-files", makePage([makeCaseRow()]));
        const copies = mockApi("post", "/api/v1/case-files/roll-over", { year: 2027, copied: 4, skipped: 0 });
        const { user } = renderList();

        await user.click(await screen.findByRole("button", { name: "Скопіювати на наступний рік" }));
        expect(copies).toHaveLength(0);
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Створити номенклатуру" }));

        expect(await screen.findByText("Скопійовано справ: 4")).toBeInTheDocument();
        expect(copies[0]?.body).toEqual({ fromYear: 2026 });
    });

    it("lists the cases whose period is over, of every year, and offers an act", async () => {
        const calls = mockApi(
            "get",
            "/api/v1/case-files",
            makePage([makeCaseRow({ year: 2019, state: "Closed", retainUntil: "2024-12-31" })]),
        );
        renderList("/case-files?view=expired");

        await screen.findByRole("link", { name: "Накази з кадрових питань" });
        expect(calls[0]?.query.get("Expired")).toBe("true");
        expect(calls[0]?.query.has("Year")).toBe(false);
        expect(screen.getByRole("link", { name: "Скласти акт про знищення" })).toHaveAttribute("href", "/case-files/acts/new");
    });

    it("takes the year of the expired cases off when nothing is found", async () => {
        const calls = mockApi("get", "/api/v1/case-files", makePage([]));
        const { user } = renderList("/case-files?view=expired&year=2025");

        const empty = (await screen.findByText("Справ не знайдено")).parentElement as HTMLElement;
        expect(calls[0]?.query.get("Year")).toBe("2025");
        await user.click(within(empty).getByRole("button", { name: "Скинути фільтри" }));

        await waitFor(() => expect(calls.at(-1)?.query.has("Year")).toBe(false));
        expect(await screen.findByText("Немає справ, строк зберігання яких минув")).toBeInTheDocument();
    });

    it("tells how many cases the filters left and takes them all off", async () => {
        const calls = mockApi("get", "/api/v1/case-files", makePage([makeCaseRow({ state: "Closed" })]));
        const { user } = renderList("/case-files?year=all&state=Closed&search=накази");

        expect(await screen.findByText("Знайдено: 1")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Скинути все" }));

        await waitFor(() => expect(calls.at(-1)?.query.has("State")).toBe(false));
        expect(calls.at(-1)?.query.has("Search")).toBe(false);
        expect(screen.queryByText("Знайдено: 1")).not.toBeInTheDocument();
    });

    it("sorts by every column, the greatest first on the second press", async () => {
        const calls = mockApi("get", "/api/v1/case-files", makePage([makeCaseRow()]));
        const { user } = renderList("/case-files?year=all");
        await screen.findByRole("link", { name: "Накази з кадрових питань" });
        expect(calls[0]?.query.has("SortBy")).toBe(false);
        expect(calls[0]?.query.get("PageSize")).toBe("10");

        const keys = [
            ["Справа", "title"],
            ["Індекс", "index"],
            ["Рік", "year"],
            ["Строк зберігання", "retention"],
            ["Документів", "documents"],
            ["Статус", "state"],
        ] as const;
        for (const [title, key] of keys) {
            await user.click(screen.getByRole("button", { name: title }));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
        }

        await user.click(screen.getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("Descending")).toBe("true"));
    });

    it("sorts the expired cases by the end of their retention", async () => {
        const calls = mockApi("get", "/api/v1/case-files", makePage([makeCaseRow({ state: "Closed", retainUntil: "2024-12-31" })]));
        const { user } = renderList("/case-files?view=expired");
        await screen.findByRole("link", { name: "Накази з кадрових питань" });

        await user.click(screen.getByRole("button", { name: "Зберігали до" }));

        await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe("until"));
        expect(calls.at(-1)?.query.get("Expired")).toBe("true");
    });

    it("offers a reader no change and no other section", async () => {
        mockApi("get", "/api/v1/case-files", makePage([makeCaseRow({ canKeep: false })]));
        renderList("/case-files", [Permissions.documentsView]);

        await screen.findByRole("link", { name: "Накази з кадрових питань" });
        expect(screen.queryByRole("link", { name: "Нова справа" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скопіювати на наступний рік" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Акти про знищення" })).not.toBeInTheDocument();
    });

    it("says what to do about an empty nomenclature", async () => {
        mockApi("get", "/api/v1/case-files", makePage([]));
        const { user } = renderList();

        expect(await screen.findByText("Номенклатура порожня")).toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Нова справа" }));
        expect(await navigatedTo()).toBe("/case-files/new");
    });

    it("keeps the nomenclature when the copy is refused", async () => {
        mockApi("get", "/api/v1/case-files", makePage([makeCaseRow()]));
        mockApi("post", "/api/v1/case-files/roll-over", () => problem(400, "validation", "Немає відкритих справ."));
        const { user } = renderList();

        await user.click(await screen.findByRole("button", { name: "Скопіювати на наступний рік" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Створити номенклатуру" }));

        expect(await screen.findByText("Немає відкритих справ.")).toBeInTheDocument();
    });
});
