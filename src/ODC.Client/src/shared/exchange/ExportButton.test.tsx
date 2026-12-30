import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { captureDownloads } from "@/test/downloads";
import type { Schemas } from "@/test/factories";
import { exportAs, makeJob, orderedText } from "@/test/jobs";
import { apiError, navigatedTo, renderPage } from "@/test/render";
import { ExportButton, type ExportButtonProps } from "./ExportButton";
import { jobKeys } from "./jobsApi";

/** An order the server accepted. */
const queued = makeJob({ state: "Queued", canDownload: false });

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
    ] as const)("orders %s, tells where the file will be and saves nothing", async (name, format) => {
        const saved = captureDownloads();
        const run = vi.fn<ExportButtonProps["run"]>().mockResolvedValue(queued);
        const { user } = renderExport(run);

        await exportAs(user, name);

        expect(run).toHaveBeenCalledExactlyOnceWith(format);
        expect(await screen.findByText(orderedText)).toBeInTheDocument();
        expect(saved).toEqual([]);
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    });

    it("is busy while the order is sent and takes no second one meanwhile", async () => {
        let finish: (job: Schemas["JobDto"]) => void = () => undefined;
        const answer = new Promise<Schemas["JobDto"]>((resolve) => {
            finish = resolve;
        });
        const run = vi.fn<ExportButtonProps["run"]>().mockReturnValue(answer);
        const { user } = renderExport(run);

        await exportAs(user, "Excel");
        const button = screen.getByRole("button", { name: "Експорт" });
        await waitFor(() => expect(button).toHaveAttribute("aria-disabled", "true"));
        await user.click(button);
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();

        finish(queued);
        await waitFor(() => expect(button).not.toHaveAttribute("aria-disabled"));
        expect(run).toHaveBeenCalledOnce();
    });

    it("leads to the page of the files", async () => {
        const { user, queryClient } = renderExport(() => Promise.resolve(queued));

        await exportAs(user, "PDF");
        await user.click(await screen.findByRole("button", { name: "Показати" }));

        expect(await navigatedTo()).toBe("/exchange");
        expect(queryClient.getQueryData(jobKeys.details(queued.id))).toEqual(queued);
    });

    it("says why there is no file and can be used again", async () => {
        const run = vi
            .fn<ExportButtonProps["run"]>()
            .mockRejectedValueOnce(apiError(409, "job_limit", "У Вас уже готується кілька файлів."))
            .mockRejectedValueOnce(new TypeError("Failed to fetch"));
        const { user } = renderExport(run);

        await exportAs(user, "CSV");
        expect(await screen.findByText("У Вас уже готується кілька файлів.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Експорт" })).not.toHaveAttribute("aria-disabled"));

        await exportAs(user, "CSV");
        expect(await screen.findByText("Не вдалося замовити файл. Спробуйте ще раз.")).toBeInTheDocument();
    });

    it("is off while there is nothing to export", () => {
        renderExport(vi.fn(), true);

        expect(screen.getByRole("button", { name: "Експорт" })).toBeDisabled();
    });
});
