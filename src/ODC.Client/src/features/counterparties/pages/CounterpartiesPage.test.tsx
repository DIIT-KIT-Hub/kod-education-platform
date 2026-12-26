import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { makePage, makeUser } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, mockApi } from "@/test/server";
import { makeCounterpartyRow } from "@/features/counterparties/testing/helpers";
import { CounterpartiesPage } from "./CounterpartiesPage";

/**
 * Renders the directory.
 * @param permissions The permissions of the user (every one by default).
 * @returns The rendered page.
 */
function renderList(permissions?: string[]) {
    return renderPage(<CounterpartiesPage />, {
        path: "/counterparties",
        ...(permissions ? { user: makeUser({ permissions }) } : {}),
    });
}

describe("CounterpartiesPage", () => {
    it("lists the active counterparties with links to their cards", async () => {
        const calls = mockApi("get", "/api/v1/counterparties", makePage([makeCounterpartyRow()]));
        renderList();

        expect(await screen.findByRole("link", { name: "ТОВ «Приклад»" })).toHaveAttribute("href", "/counterparties/cp-1");
        expect(screen.getByText("12345678")).toBeInTheDocument();
        expect(calls[0]?.query.get("IsActive")).toBe("true");
        expect(screen.getByRole("link", { name: "Новий контрагент" })).toHaveAttribute("href", "/counterparties/new");
        expect(screen.getByRole("link", { name: "Імпорт" })).toHaveAttribute("href", "/counterparties/import");
    });

    it("searches and shows the inactive ones", async () => {
        const calls = mockApi("get", "/api/v1/counterparties", makePage([makeCounterpartyRow()]));
        const { user } = renderList();
        await screen.findByRole("link", { name: "ТОВ «Приклад»" });

        await user.type(screen.getByRole("searchbox"), "прик");
        await waitFor(() => expect(calls.at(-1)?.query.get("Search")).toBe("прик"));

        const inactive = screen.getByRole("button", { name: "Неактивні" });
        await user.click(inactive);
        await waitFor(() => expect(calls.at(-1)?.query.get("IsActive")).toBe("false"));
        expect(inactive).toHaveAttribute("aria-pressed", "true");
    });

    it("lets an author read the directory and change nothing", async () => {
        mockApi("get", "/api/v1/counterparties", makePage([makeCounterpartyRow()]));
        renderList([Permissions.documentsView, Permissions.documentsCreate]);

        await screen.findByRole("link", { name: "ТОВ «Приклад»" });
        expect(screen.queryByRole("link", { name: "Новий контрагент" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Імпорт" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Експорт CSV" })).not.toBeInTheDocument();
    });

    it("offers to add or import the first counterparties", async () => {
        mockApi("get", "/api/v1/counterparties", makePage([]));
        renderList();

        expect(await screen.findByText("Контрагентів ще немає")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Імпорт" })).toHaveLength(1);
        expect(screen.getAllByRole("link", { name: "Новий контрагент" })).toHaveLength(1);
    });

    it("takes the filters off when nothing is found", async () => {
        const calls = mockApi("get", "/api/v1/counterparties", makePage([]));
        const { user } = renderList();
        await screen.findByText("Контрагентів ще немає");

        await user.type(screen.getByRole("searchbox"), "ніхто");
        await user.click(await screen.findByRole("button", { name: "Скинути фільтри" }));

        // The list without filters is still in the cache, so the page shows it without asking the server again.
        expect(calls.at(-1)?.query.get("Search")).toBe("ніхто");
        expect(await screen.findByText("Контрагентів ще немає")).toBeInTheDocument();
        expect(screen.getByRole("searchbox")).toHaveValue("");
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
    });

    it("tells how many inactive ones there are and leads back to the whole directory", async () => {
        const calls = mockApi("get", "/api/v1/counterparties", makePage([makeCounterpartyRow()]));
        const { user } = renderList();
        await screen.findByRole("link", { name: "ТОВ «Приклад»" });
        expect(screen.queryByText("Знайдено: 1")).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Неактивні" }));
        expect(await screen.findByText("Знайдено: 1")).toBeInTheDocument();
        await waitFor(() => expect(calls.at(-1)?.query.get("IsActive")).toBe("false"));

        await user.click(screen.getByRole("button", { name: "Скинути все" }));
        expect(screen.getByRole("button", { name: "Неактивні" })).toHaveAttribute("aria-pressed", "false");
    });

    it("exports what is shown", async () => {
        captureDownloads();
        mockApi("get", "/api/v1/counterparties", makePage([makeCounterpartyRow()]));
        const calls = mockApi("get", "/api/v1/counterparties/export", () => file("counterparties.csv"));
        const { user } = renderList();
        await screen.findByRole("link", { name: "ТОВ «Приклад»" });

        await user.click(screen.getByRole("button", { name: "Експорт CSV" }));

        expect(await screen.findByText(/counterparties\.csv/)).toBeInTheDocument();
        expect(calls[0]?.query.get("isActive")).toBe("true");
    });
});
