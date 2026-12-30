import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Permissions } from "@/shared/session/session";
import { emitLive } from "@/shared/realtime/fakeLive";
import { captureDownloads } from "@/test/downloads";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { makeImport, makeJob } from "@/test/jobs";
import { navigatedTo, renderPage } from "@/test/render";
import { file, json, mockApi } from "@/test/server";
import { ExchangePage } from "./ExchangePage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * Renders the page.
 * @param jobs The jobs by their direction.
 * @param jobs.exports The exports.
 * @param jobs.imports The imports.
 * @param permissions What the person may do; everything by default.
 * @returns The rendered page, the requests for the list and what the page told of the jobs it showed.
 */
function renderJobs(
    { exports = [], imports = [] }: { exports?: Schemas["JobDto"][]; imports?: Schemas["JobDto"][] },
    permissions?: string[],
) {
    const calls = mockApi("get", "/api/v1/jobs", ({ query }) => json(makePage(query.get("Direction") === "Import" ? imports : exports)));
    const isNew = (jobs: Schemas["JobDto"][]) =>
        jobs.filter((job) => job.isNew && !seen.some(({ body }) => (body as Schemas["SeenJobsRequestDto"]).ids.includes(job.id)));
    const seen = mockApi("post", "/api/v1/jobs/seen", 204);
    mockApi("get", "/api/v1/jobs/unseen", () => json({ exports: isNew(exports).length, imports: isNew(imports).length }));
    const page = renderPage(<ExchangePage />, {
        path: "/exchange",
        user: permissions ? makeUser({ permissions }) : makeUser(),
    });
    return { ...page, calls, seen };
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
        expect(Object.fromEntries(calls[0]?.query ?? [])).toEqual({ Direction: "Export", Page: "1", PageSize: "10" });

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
        expect(calls.at(-1)?.query.get("Direction")).toBe("Import");
        expect(screen.queryByRole("link", { name: "documents-20261109-1200.xlsx" })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Імпорт користувачів" })).toHaveAttribute("href", "/admin/users/import");
    });

    it("leads on from the empty lists", async () => {
        const { user } = renderJobs({});

        expect(await screen.findByText("Експортів ще не було")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До документів" })).toHaveAttribute("href", "/documents");
        await user.click(screen.getByRole("link", { name: "Імпорт" }));

        expect(await screen.findByText("Файлів на імпорт ще не було")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Імпорт користувачів" })).toHaveLength(1);
        expect(screen.getByRole("link", { name: "Імпорт контрагентів" })).toHaveAttribute("href", "/counterparties/import");
    });

    it("offers only the imports the person may run", async () => {
        const { user } = renderJobs({}, [Permissions.counterpartiesManage]);
        expect(await screen.findByText("Експортів ще не було")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "До документів" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Імпорт" }));

        expect(await screen.findByRole("link", { name: "Імпорт контрагентів" })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Імпорт користувачів" })).not.toBeInTheDocument();
    });

    it("marks what ended since the last visit, takes it out of the count and gives its file on a press alone", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/jobs/{id}/file", () => file("documents-20261109-1200.xlsx"));
        const { user, seen } = renderJobs({
            exports: [
                makeJob({ isNew: true }),
                makeJob({ id: "job-2", fileName: "old.xlsx" }),
                makeJob({ id: "job-3", state: "Queued", fileName: null, canDownload: false }),
            ],
            imports: [makeImport({ id: "job-9", isNew: true })],
        });

        const table = within(await screen.findByRole("table", { name: "Експорт" }));
        const row = (name: string) => within(table.getByRole("link", { name }).closest("tr") as HTMLElement);
        expect(row("documents-20261109-1200.xlsx").getByText("Новий")).toBeInTheDocument();
        expect(row("old.xlsx").queryByText("Новий")).not.toBeInTheDocument();
        await waitFor(() => expect(seen.map(({ body }) => body)).toEqual([{ ids: ["job-1"] }]));
        // The mark stays for this visit; the import still waits on its tab.
        const tabs = within(screen.getByRole("navigation", { name: "Файли та імпорт" }));
        await waitFor(() => expect(tabs.getAllByLabelText("Нових: 1")).toHaveLength(1));
        expect(tabs.getByRole("link", { name: /Імпорт/ })).toContainElement(tabs.getByLabelText("Нових: 1"));
        expect(row("documents-20261109-1200.xlsx").getByText("Новий")).toBeInTheDocument();
        expect(saved).toEqual([]);

        expect(row("Документи").queryByRole("button", { name: "Завантажити" })).not.toBeInTheDocument();
        await user.click(row("documents-20261109-1200.xlsx").getByRole("button", { name: "Завантажити" }));
        expect(await screen.findByText("Файл documents-20261109-1200.xlsx завантажено.")).toBeInTheDocument();
        expect(saved).toHaveLength(1);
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
