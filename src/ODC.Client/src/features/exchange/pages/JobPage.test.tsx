import { screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { makeImport, makeJob, makeOutcome, serveJob } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { JobPage } from "./JobPage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * Renders the page of a job.
 * @returns The rendered page.
 */
function renderJob() {
    return renderPage(<JobPage />, { path: "/exchange/:id", url: "/exchange/job-1" });
}

describe("JobPage", () => {
    it("follows an export to its file", async () => {
        const job = serveJob(
            makeJob({
                state: "Running",
                canDownload: false,
                canCancel: true,
                fileName: null,
                fileSize: null,
                finishedAt: null,
                expiresAt: null,
            }),
        );
        renderJob();

        expect(await screen.findByRole("heading", { name: "Документи" })).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Файл готується" })).toBeInTheDocument();
        job.become({
            state: "Succeeded",
            canDownload: true,
            canCancel: false,
            fileName: "documents.xlsx",
            fileSize: 2_048,
            expiresAt: "2026-11-12T10:02:00Z",
        });

        expect(await screen.findByRole("button", { name: "Завантажити" })).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "documents.xlsx" })).toBeInTheDocument();
        expect(screen.getByText("Експорт: Документи")).toBeInTheDocument();
        expect(screen.getByText("Excel")).toBeInTheDocument();
        expect(job.looks.length).toBeGreaterThan(1);
    });

    it("lets an import left in a closed tab be finished here", async () => {
        const job = serveJob(makeImport());
        const confirmed = mockApi("post", "/api/v1/jobs/{id}/confirmation", { ...makeImport({ state: "Running", canConfirm: false }) });
        const { user } = renderJob();

        await user.click(await screen.findByRole("button", { name: "Імпортувати 8 записів" }));
        expect(await screen.findByRole("heading", { name: "Кабінет зберігає записи" })).toBeInTheDocument();
        expect(confirmed).toHaveLength(1);
        job.become({ state: "Succeeded", canCancel: false, canConfirm: false, report: makeOutcome({ applied: true }) });

        expect(await screen.findByRole("heading", { name: "Імпорт виконано" })).toBeInTheDocument();
        const crumbs = within(screen.getByRole("navigation", { name: "Навігаційний ланцюжок" }));
        expect(crumbs.getByRole("link", { name: "Файли та імпорт" })).toHaveAttribute("href", "/exchange");
    });

    it("reads the lists of the imported data again once the import is saved", async () => {
        const job = serveJob(makeImport({ state: "Running", canConfirm: false }));
        const { queryClient } = renderJob();
        queryClient.setQueryData(["admin", "users"], "stale");
        await screen.findByRole("heading", { name: "Кабінет зберігає записи" });
        expect(queryClient.getQueryState(["admin", "users"])?.isInvalidated).toBe(false);

        job.become({ state: "Succeeded", report: makeOutcome({ applied: true }) });

        await screen.findByRole("heading", { name: "Імпорт виконано" });
        expect(queryClient.getQueryState(["admin", "users"])?.isInvalidated).toBe(true);
    });

    it("says that a job is gone and leads back", async () => {
        mockApi("get", "/api/v1/jobs/{id}", () => problem(404, "not_found"));
        renderJob();

        expect(await screen.findByText("Запис не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До файлів та імпорту" })).toHaveAttribute("href", "/exchange");
    });
});
