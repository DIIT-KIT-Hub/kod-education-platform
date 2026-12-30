import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { exportAs, makeJob } from "@/test/jobs";
import { apiError, navigatedTo, renderPage } from "@/test/render";
import { ExportButton, type ExportButtonProps } from "./ExportButton";
import { jobKeys, type ExportOutcome } from "./jobsApi";

/**
 * Renders the control.
 * @param run Asks for the file.
 * @param disabled Whether there is nothing to export.
 * @returns The rendered page.
 */
function renderExport(run: ExportButtonProps["run"], disabled = false) {
    return renderPage(<ExportButton run={run} disabled={disabled} />, { path: "/documents" });
}

describe("ExportButton", () => {
    it("says what each format is for", async () => {
        const { user } = renderExport(vi.fn());

        await user.click(screen.getByRole("button", { name: "Експорт" }));

        expect(screen.getByRole("menu", { name: "Формат файлу" })).toBeInTheDocument();
        expect(screen.getAllByRole("menuitem").map((item) => item.textContent)).toEqual([
            "ExcelДля роботи з даними",
            "PDFДля друку",
            "CSVДля інших програм",
        ]);
    });

    it.each([
        ["Excel", "Xlsx"],
        ["PDF", "Pdf"],
        ["CSV", "Csv"],
    ] as const)("asks for %s and tells of the start and the end", async (name, format) => {
        const run = vi.fn<ExportButtonProps["run"]>().mockResolvedValue({ fileName: `documents.${format.toLowerCase()}` });
        const { user } = renderExport(run);

        await exportAs(user, name);

        expect(run).toHaveBeenCalledExactlyOnceWith(format);
        expect(await screen.findByText("Експорт розпочато. Файл завантажиться, щойно буде готовий.")).toBeInTheDocument();
        expect(await screen.findByText(`Експорт завершено: файл documents.${format.toLowerCase()} завантажено.`)).toBeInTheDocument();
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    });

    it("waits busy for the file and offers no second export meanwhile", async () => {
        let finish: (outcome: ExportOutcome) => void = () => undefined;
        const answer = new Promise<ExportOutcome>((resolve) => {
            finish = resolve;
        });
        const run = vi.fn<ExportButtonProps["run"]>().mockReturnValue(answer);
        const { user } = renderExport(run);

        await exportAs(user, "Excel");
        const button = screen.getByRole("button", { name: "Експорт" });
        await waitFor(() => expect(button).toHaveAttribute("aria-disabled", "true"));
        await user.click(button);
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();

        finish({ fileName: "documents.xlsx" });
        await waitFor(() => expect(button).not.toHaveAttribute("aria-disabled"));
        expect(run).toHaveBeenCalledOnce();
    });

    it("leads to a file that is made in the background", async () => {
        const job = makeJob({ state: "Queued", canDownload: false });
        const { user, queryClient } = renderExport(() => Promise.resolve({ job }));

        await exportAs(user, "PDF");
        expect(
            await screen.findByText("Файл великий, тож кабінет готує його у фоні. Він з'явиться у «Файли та імпорт»."),
        ).toBeInTheDocument();
        expect(queryClient.getQueryData(jobKeys.details(job.id))).toEqual(job);
        await user.click(screen.getByRole("button", { name: "Показати" }));

        expect(await navigatedTo()).toBe("/exchange/job-1");
    });

    it("says why there is no file and can be used again", async () => {
        const run = vi
            .fn<ExportButtonProps["run"]>()
            .mockRejectedValueOnce(apiError(503, "report_busy", "Кабінет уже готує кілька файлів."))
            .mockRejectedValueOnce(new TypeError("Failed to fetch"));
        const { user } = renderExport(run);

        await exportAs(user, "CSV");
        expect(await screen.findByText("Кабінет уже готує кілька файлів.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Експорт" })).not.toHaveAttribute("aria-disabled"));

        await exportAs(user, "CSV");
        expect(await screen.findByText("Не вдалося експортувати дані. Спробуйте ще раз.")).toBeInTheDocument();
    });

    it("is off while there is nothing to export", () => {
        renderExport(vi.fn(), true);

        expect(screen.getByRole("button", { name: "Експорт" })).toBeDisabled();
    });
});
