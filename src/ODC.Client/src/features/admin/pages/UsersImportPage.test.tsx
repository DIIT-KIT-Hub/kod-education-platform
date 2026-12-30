import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Permissions } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { exportAs, makeImport, makeOutcome, serveJob } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { file, json, mockApi } from "@/test/server";
import { clearToastsAfterEach, findToast, makeRoleOptions, userWith } from "@/features/admin/testing/helpers";
import { UsersImportPage } from "./UsersImportPage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

clearToastsAfterEach();

/** The import of the tests while the cabinet checks its file. */
const checking = makeImport({ state: "Queued", canConfirm: false, report: null });

/**
 * Renders the import page.
 * @param user The signed-in user.
 * @returns The rendered page.
 */
function renderImport(user = userWith(Permissions.usersImport, Permissions.usersExport)) {
    mockApi("get", "/api/v1/user-imports/roles", makeRoleOptions());
    return renderPage(<UsersImportPage />, { path: "/admin/users/import", user });
}

/**
 * Picks a file in the drop zone.
 * @param file The file.
 */
function pick(file: File) {
    fireEvent.change(document.querySelector('input[type="file"]') as HTMLInputElement, { target: { files: [file] } });
}

/**
 * A card of the page by its title.
 * @param title The title.
 * @returns The card.
 */
function card(title: string): HTMLElement {
    return screen.getByRole("heading", { name: title }).closest("section, article, div[class]") as HTMLElement;
}

/** A small import file. */
const sheet = new File(["email;lastName"], "users.csv", { type: "text/csv" });

describe("UsersImportPage", () => {
    it("checks the file first and imports only after the confirmation", async () => {
        const job = serveJob(checking);
        const given = mockApi("post", "/api/v1/imports/{kind}", () => json(checking, 202));
        const confirmed = mockApi("post", "/api/v1/jobs/{id}/confirmation", { ...makeImport({ state: "Running", canConfirm: false }) });
        const page = renderImport();

        expect(screen.getByRole("button", { name: "Перевірити" })).toBeDisabled();
        pick(sheet);
        expect(await screen.findByText("users.csv")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Перевірити" }));

        expect(await screen.findByRole("heading", { name: "Кабінет перевіряє файл" })).toBeInTheDocument();
        expect(given.map((call) => call.path)).toEqual(["/api/v1/imports/people.users"]);
        expect((given[0]?.body as FormData).get("file")).toBeInstanceOf(File);
        expect(confirmed).toHaveLength(0);

        job.become({ state: "AwaitingConfirmation", canConfirm: true, report: makeOutcome() });
        await page.user.click(await screen.findByRole("button", { name: "Імпортувати 8 записів" }));
        await findToast("Імпорт розпочато. Це може тривати кілька хвилин.");
        expect(confirmed.map((call) => call.path)).toEqual(["/api/v1/jobs/job-1/confirmation"]);

        job.become({ state: "Succeeded", canConfirm: false, canCancel: false, report: makeOutcome({ applied: true }) });
        expect(await screen.findByRole("heading", { name: "Імпорт виконано" })).toBeInTheDocument();
        expect(screen.getByText(/^Нові користувачі активують облікові записи самі/)).toBeInTheDocument();
        // Whoever may not see the users has nowhere to go from here.
        expect(screen.queryByRole("link", { name: "До користувачів" })).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Обрати інший файл" }));
        expect(await screen.findByRole("heading", { name: "Оберіть файл" })).toBeInTheDocument();
    });

    it("leads to the users after the import when they may be seen", async () => {
        serveJob(makeImport({ state: "Succeeded", canConfirm: false, canCancel: false, report: makeOutcome({ applied: true }) }));
        renderPage(<UsersImportPage />, {
            path: "/admin/users/import",
            user: userWith(Permissions.usersView, Permissions.usersImport),
            state: { view: "job=job-1" },
        });

        expect(await screen.findByRole("link", { name: "До користувачів" })).toHaveAttribute("href", "/admin/users");
    });

    it("links the users in the breadcrumbs only for whoever may see them", async () => {
        const without = renderImport();
        const crumb = await screen.findByText("Користувачі");
        expect(crumb.closest("a")).toBeNull();
        without.unmount();

        renderImport(userWith(Permissions.usersView, Permissions.usersImport));
        expect(await screen.findByRole("link", { name: "Користувачі" })).toHaveAttribute("href", "/admin/users");
    });

    it("lists the errors of the file and does not let it be imported", async () => {
        const problems = [
            { row: 4, subject: "bad@", message: "Некоректна адреса." },
            { row: 9, subject: "x@odc.local", message: "Невідома роль «boss»." },
        ];
        mockApi("post", "/api/v1/imports/{kind}", () => json(makeImport({ canConfirm: false, report: makeOutcome({ problems }) }), 202));
        const page = renderImport();

        pick(sheet);
        await page.user.click(await screen.findByRole("button", { name: "Перевірити" }));

        expect(await screen.findByText("Знайдено помилок: 2")).toBeInTheDocument();
        expect(screen.getByText("Некоректна адреса.")).toBeInTheDocument();
        expect(screen.getByText("Невідома роль «boss».")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Імпортувати/ })).not.toBeInTheDocument();
    });

    it("says that a file the server cannot read is not imported", async () => {
        mockApi("post", "/api/v1/imports/{kind}", () =>
            json(makeImport({ state: "Failed", canConfirm: false, canCancel: false, report: null, error: "Файл пошкоджено." }), 202),
        );
        const page = renderImport();

        pick(sheet);
        await page.user.click(await screen.findByRole("button", { name: "Перевірити" }));

        expect(await screen.findByText("Файл пошкоджено.")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Імпорт не виконано" })).toBeInTheDocument();
    });

    it("offers the templates, the role codes and the export", async () => {
        renderImport();

        expect(await screen.findByText("Коди ролей")).toBeInTheDocument();
        expect(screen.getByText("employee")).toBeInTheDocument();
        expect(
            within(card("Шаблон"))
                .getAllByRole("button")
                .map((button) => button.textContent),
        ).toEqual(["XLSX", "CSV"]);
        expect(
            within(card("Експорт"))
                .getAllByRole("button")
                .map((button) => button.textContent),
        ).toEqual(["Експорт"]);
    });

    it("downloads the template in the chosen format with toasts", async () => {
        const saved = captureDownloads();
        const templates = mockApi("get", "/api/v1/user-imports/template", () => file("users-import-template.csv"));
        const page = renderImport();

        await page.user.click(within(card("Шаблон")).getByRole("button", { name: "CSV" }));

        await findToast("Шаблон готується до завантаження.");
        await findToast("Шаблон users-import-template.csv завантажено.");
        expect(templates[0]?.query.get("format")).toBe("Csv");
        expect(saved.map(({ name }) => name)).toEqual(["users-import-template.csv"]);
    });

    it("says when the template cannot be downloaded", async () => {
        captureDownloads();
        mockApi("get", "/api/v1/user-imports/template", 500);
        const page = renderImport();

        await page.user.click(within(card("Шаблон")).getByRole("button", { name: "XLSX" }));

        await findToast("Не вдалося завантажити шаблон. Спробуйте ще раз.");
    });

    it("exports every user with toasts for the start and the end", async () => {
        const saved = captureDownloads();
        const exports = mockApi("get", "/api/v1/user-exports", () => file("users-20261109-1000.xlsx"));
        const page = renderImport();

        await exportAs(page.user, "Excel");

        await findToast("Експорт розпочато. Файл завантажиться, щойно буде готовий.");
        await findToast("Експорт завершено: файл users-20261109-1000.xlsx завантажено.");
        expect(Object.fromEntries(exports[0]?.query ?? [])).toEqual({ format: "Xlsx" });
        expect(saved.map(({ name }) => name)).toEqual(["users-20261109-1000.xlsx"]);
    });

    it("hides the export from someone without the export permission", async () => {
        renderImport(userWith(Permissions.usersImport));

        await waitFor(() => expect(screen.getByText("Коди ролей")).toBeInTheDocument());
        expect(screen.queryByRole("heading", { name: "Експорт" })).not.toBeInTheDocument();
    });
});
