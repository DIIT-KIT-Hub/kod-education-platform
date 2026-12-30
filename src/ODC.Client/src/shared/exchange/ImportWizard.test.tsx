import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { makeImport } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { ImportWizard } from "./ImportWizard";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * Renders an import of users.
 * @param view The view of the page: the job it shows.
 * @returns The rendered page.
 */
function renderWizard(view?: string) {
    return renderPage(
        <ImportWizard
            kind="people.users"
            accept=".xlsx,.csv"
            about="Про рядки"
            dropTitle="Перетягніть файл"
            hint="До 5 МБ"
            template={<p>Шаблон файлу</p>}
        />,
        { path: "/admin/users/import", state: view ? { view } : undefined },
    );
}

/**
 * Picks a file in the drop zone.
 * @param size Its size, when that matters.
 */
function pick(size?: number): void {
    const file = new File(["email;lastName"], "users.csv", { type: "text/csv" });
    if (size !== undefined) {
        Object.defineProperty(file, "size", { value: size });
    }

    fireEvent.change(document.querySelector('input[type="file"]') as HTMLInputElement, { target: { files: [file] } });
}

describe("ImportWizard", () => {
    it("begins with the file and says that the check changes nothing", () => {
        renderWizard();

        expect(screen.getByRole("heading", { name: "Оберіть файл" })).toBeInTheDocument();
        expect(screen.getByText(/^Спершу кабінет лише перевірить файл/)).toBeInTheDocument();
        expect(screen.getByText("Шаблон файлу")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити" })).toBeDisabled();
    });

    it("refuses a file over 5 MB before it is sent", async () => {
        renderWizard();
        pick(6 * 1024 * 1024);

        expect(await screen.findByText("Файл імпорту не може бути більшим за 5 МБ.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити" })).toBeDisabled();
    });

    it.each([
        ["job_limit", 409, "У Вас уже готується кілька файлів."],
        ["file_infected", 400, "Файл не прийнято."],
        ["scanner_unavailable", 503, "Перевірка файлів тимчасово недоступна."],
        ["storage_quota", 409, "Місце для файлів вичерпано."],
    ])("shows why the file was not taken and keeps it: %s", async (code, status, text) => {
        mockApi("post", "/api/v1/imports/{kind}", () => problem(status, code, text));
        const { user } = renderWizard();
        pick();

        await user.click(await screen.findByRole("button", { name: "Перевірити" }));

        expect(await screen.findByText(text)).toBeInTheDocument();
        expect(screen.getByText("users.csv")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити" })).toBeEnabled();
    });

    it("shows the job of the page again after a reload, and the first step after another file is asked for", async () => {
        const calls = mockApi("get", "/api/v1/jobs/{id}", makeImport({ state: "Cancelled", report: null }));
        const { user } = renderWizard("job=job-1");

        expect(await screen.findByRole("heading", { name: "Імпорт не виконано" })).toBeInTheDocument();
        expect(calls[0]?.path).toBe("/api/v1/jobs/job-1");
        expect(screen.queryByText("Шаблон файлу")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Обрати інший файл" }));

        expect(await screen.findByRole("heading", { name: "Оберіть файл" })).toBeInTheDocument();
    });

    it("begins again when the job is gone", async () => {
        mockApi("get", "/api/v1/jobs/{id}", () => problem(404, "not_found"));
        const { user } = renderWizard("job=job-1");

        expect(await screen.findByText("Імпорт не знайдено")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Обрати файл" }));

        expect(await screen.findByRole("button", { name: "Перевірити" })).toBeInTheDocument();
    });
});
