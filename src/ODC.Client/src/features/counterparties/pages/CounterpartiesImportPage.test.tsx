import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { captureDownloads } from "@/test/downloads";
import { makeImport, makeOutcome, serveJob } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { file, json, mockApi } from "@/test/server";
import { CounterpartiesImportPage } from "./CounterpartiesImportPage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/** The import of the tests while the cabinet checks its file. */
const checking = makeImport({
    kind: "documents.counterparties",
    fileName: "partners.xlsx",
    state: "Queued",
    canConfirm: false,
    report: null,
});

/**
 * Picks a workbook in the drop zone.
 */
function pick(): void {
    fireEvent.change(document.querySelector('input[type="file"]') as HTMLInputElement, {
        target: { files: [new File(["PK"], "partners.xlsx")] },
    });
}

describe("CounterpartiesImportPage", () => {
    it("checks the file first and imports it after the confirmation", async () => {
        const job = serveJob(checking);
        const given = mockApi("post", "/api/v1/imports/{kind}", () => json(checking, 202));
        const confirmed = mockApi("post", "/api/v1/jobs/{id}/confirmation", {
            ...checking,
            state: "Running",
            report: makeOutcome(),
        });
        const { user } = renderPage(<CounterpartiesImportPage />, { path: "/counterparties/import" });
        expect(await screen.findByRole("button", { name: "Перевірити" })).toBeDisabled();

        pick();
        await user.click(screen.getByRole("button", { name: "Перевірити" }));
        expect(await screen.findByRole("heading", { name: "Кабінет перевіряє файл" })).toBeInTheDocument();
        expect(given.map((call) => call.path)).toEqual(["/api/v1/imports/documents.counterparties"]);
        expect((given[0]?.body as FormData).get("file")).toBeInstanceOf(File);

        job.become({ state: "AwaitingConfirmation", canConfirm: true, report: makeOutcome() });
        await user.click(await screen.findByRole("button", { name: "Імпортувати 8 записів" }));
        expect(confirmed).toHaveLength(1);
        job.become({ state: "Succeeded", canConfirm: false, canCancel: false, report: makeOutcome({ applied: true }) });

        expect(await screen.findByRole("heading", { name: "Імпорт виконано" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До контрагентів" })).toHaveAttribute("href", "/counterparties");
    });

    it("lists the errors by row and offers no import", async () => {
        const problems = [{ row: 4, subject: "ТОВ «Приклад»", message: "Неправильний код." }];
        mockApi("post", "/api/v1/imports/{kind}", () =>
            json({ ...checking, state: "AwaitingConfirmation", report: makeOutcome({ problems }) }, 202),
        );
        const { user } = renderPage(<CounterpartiesImportPage />, { path: "/counterparties/import" });
        await screen.findByRole("button", { name: "Перевірити" });

        pick();
        await user.click(screen.getByRole("button", { name: "Перевірити" }));

        expect((await screen.findByText("Неправильний код.")).closest("tr")).toHaveTextContent("ТОВ «Приклад»");
        expect(screen.queryByRole("button", { name: /^Імпортувати/ })).not.toBeInTheDocument();
    });

    it("gives the template", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/counterparties/import/template", () => file("counterparties-import-template.xlsx"));
        const { user } = renderPage(<CounterpartiesImportPage />, { path: "/counterparties/import" });

        await user.click(await screen.findByRole("button", { name: "Завантажити шаблон" }));

        expect(await screen.findByText("Файл counterparties-import-template.xlsx завантажено.")).toBeInTheDocument();
        expect(saved).toHaveLength(1);
    });
});
