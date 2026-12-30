import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Permissions } from "@/shared/session/session";
import { emitLive } from "@/shared/realtime/fakeLive";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { makeImport, makeJob } from "@/test/jobs";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi } from "@/test/server";
import { ExchangePage } from "./ExchangePage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * Renders the page.
 * @param jobs The jobs by their direction.
 * @param jobs.exports The exports.
 * @param jobs.imports The imports.
 * @param permissions What the person may do; everything by default.
 * @returns The rendered page and the requests for the list.
 */
function renderJobs(
    { exports = [], imports = [] }: { exports?: Schemas["JobDto"][]; imports?: Schemas["JobDto"][] },
    permissions?: string[],
) {
    const calls = mockApi("get", "/api/v1/jobs", ({ query }) => json(makePage(query.get("direction") === "Import" ? imports : exports)));
    const page = renderPage(<ExchangePage />, {
        path: "/exchange",
        user: permissions ? makeUser({ permissions }) : makeUser(),
    });
    return { ...page, calls };
}

describe("ExchangePage", () => {
    it("lists the exports with their state and term, and opens one", async () => {
        const { user, calls } = renderJobs({
            exports: [
                makeJob(),
                makeJob({ id: "job-2", kind: "people.users", state: "Running", fileName: null, canDownload: false, expiresAt: null }),
                makeJob({ id: "job-3", state: "Expired", fileName: "old.csv", canDownload: false }),
            ],
        });

        const table = within(await screen.findByRole("table", { name: "Експорт" }));
        const ready = table.getByRole("link", { name: "documents-20261109-1200.xlsx" }).closest("tr") as HTMLElement;
        expect(ready).toHaveTextContent("Документи");
        expect(ready).toHaveTextContent("Готово");
        expect(ready).toHaveTextContent(/12\.11\.2026/);

        // A file that is not made yet is called by its data.
        expect(table.getByRole("link", { name: "Користувачі" }).closest("tr")).toHaveTextContent("Готується");
        const gone = table.getByRole("link", { name: "old.csv" }).closest("tr") as HTMLElement;
        expect(gone).toHaveTextContent("Файл видалено");
        expect(gone).toHaveTextContent("—");
        expect(Object.fromEntries(calls[0]?.query ?? [])).toEqual({ direction: "Export", page: "1", pageSize: "10" });

        await user.click(within(ready).getByText("Готово"));
        expect(await navigatedTo()).toBe("/exchange/job-1");
    });

    it("has the imports on a tab of their own, the one that waits for the person among them", async () => {
        const { user, calls } = renderJobs({
            exports: [makeJob()],
            imports: [
                makeImport(),
                makeImport({
                    id: "job-2",
                    kind: "documents.counterparties",
                    fileName: "partners.xlsx",
                    canConfirm: false,
                }),
            ],
        });
        await screen.findByRole("link", { name: "documents-20261109-1200.xlsx" });

        await user.click(screen.getByRole("link", { name: "Імпорт" }));

        const table = within(await screen.findByRole("table", { name: "Імпорт" }));
        expect(table.getByRole("link", { name: "users.csv" }).closest("tr")).toHaveTextContent("Чекає на підтвердження");
        expect(table.getByRole("link", { name: "partners.xlsx" }).closest("tr")).toHaveTextContent("Є помилки");
        expect(calls.at(-1)?.query.get("direction")).toBe("Import");
        expect(screen.queryByRole("link", { name: "documents-20261109-1200.xlsx" })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Імпорт користувачів" })).toHaveAttribute("href", "/admin/users/import");
    });

    it("leads on from the empty lists", async () => {
        const { user } = renderJobs({});

        expect(await screen.findByText("Великих файлів ще не було")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До документів" })).toHaveAttribute("href", "/documents");
        await user.click(screen.getByRole("link", { name: "Імпорт" }));

        expect(await screen.findByText("Файлів на імпорт ще не було")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Імпорт користувачів" })).toHaveLength(1);
        expect(screen.getByRole("link", { name: "Імпорт контрагентів" })).toHaveAttribute("href", "/counterparties/import");
    });

    it("offers only the imports the person may run", async () => {
        const { user } = renderJobs({}, [Permissions.counterpartiesManage]);
        expect(await screen.findByText("Великих файлів ще не було")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "До документів" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Імпорт" }));

        expect(await screen.findByRole("link", { name: "Імпорт контрагентів" })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Імпорт користувачів" })).not.toBeInTheDocument();
    });

    it("reads the list again as soon as a job changes", async () => {
        const exports = [makeJob({ state: "Queued", canDownload: false })];
        renderJobs({ exports });
        expect(await screen.findByText("У черзі")).toBeInTheDocument();

        exports[0] = makeJob();
        emitLive("JobChanged", "job-1");

        await waitFor(() => expect(screen.getByText("Готово")).toBeInTheDocument());
    });
});
