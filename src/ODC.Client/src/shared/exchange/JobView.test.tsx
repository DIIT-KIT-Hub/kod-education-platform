import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Permissions } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { makeUser, type Schemas } from "@/test/factories";
import { makeImport, makeJob, makeOutcome } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { JobView } from "./JobView";

/** Two rows to correct and a problem of the whole file. */
const problems: Schemas["ImportProblem"][] = [
    { row: 4, subject: "bad@", message: "Некоректна адреса." },
    { row: 9, subject: null, message: "Невідома роль «boss»." },
    { row: null, subject: null, message: "Немає жодного адміністратора." },
];

/**
 * Shows a job.
 * @param job The job.
 * @param permissions What the person may do; everything by default.
 * @param onAnotherFile Begins an import with another file, on the import page.
 * @returns The rendered page.
 */
function show(job: Schemas["JobDto"], permissions?: string[], onAnotherFile?: () => void) {
    return renderPage(<JobView job={job} onAnotherFile={onAnotherFile} />, {
        path: "/exchange/:id",
        url: "/exchange/job-1",
        user: permissions ? makeUser({ permissions }) : makeUser(),
    });
}

/**
 * The step a stepper stands at.
 * @param name The name of the stepper.
 * @returns The title of the step.
 */
function currentStep(name: string): string | undefined {
    const steps = within(screen.getByRole("navigation", { name })).getAllByRole("listitem");
    return steps.find((step) => step.getAttribute("aria-current") === "step")?.textContent ?? undefined;
}

describe("an export", () => {
    it("shows its steps without a made-up share, says that the page may be closed, and can be given up", async () => {
        const cancelled = mockApi("delete", "/api/v1/jobs/{id}", 204);
        const { user } = show(makeJob({ state: "Running", canDownload: false, canCancel: true }));

        expect(currentStep("Хід експорту")).toContain("Підготовка файлу");
        expect(screen.getByRole("heading", { name: "Файл готується" })).toBeInTheDocument();
        expect(screen.getByText(/Сторінку можна закрити: готовий файл чекатиме тут/)).toBeInTheDocument();
        expect(screen.queryByText(/%/)).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(await screen.findByText("Експорт скасовано.")).toBeInTheDocument();
        expect(cancelled.map((call) => call.path)).toEqual(["/api/v1/jobs/job-1"]);
    });

    it("gives its file and says until when", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/jobs/{id}/file", () => file("documents-20261109-1200.xlsx"));
        const { user } = show(makeJob());

        expect(screen.getByText(/^Файл доступний до 12\.11\.2026/)).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Завантажити" }));

        expect(await screen.findByText("Файл documents-20261109-1200.xlsx завантажено.")).toBeInTheDocument();
        expect(saved).toHaveLength(1);
        expect(screen.queryByRole("button", { name: "Скасувати" })).not.toBeInTheDocument();
    });

    it("tells the server that an ended job was seen, and nothing of the others", async () => {
        const seen = mockApi("post", "/api/v1/jobs/seen", 204);
        show(makeJob({ id: "job-2" }));
        show(makeJob({ isNew: true }));

        await waitFor(() => expect(seen.map(({ body }) => body)).toEqual([{ ids: ["job-1"] }]));
    });

    it("says that the person's rights changed since the file was made", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/jobs/{id}/file", () => problem(409, "job_rights_changed", "Ваші права змінилися. Зробіть файл знову."));
        const { user } = show(makeJob());

        await user.click(screen.getByRole("button", { name: "Завантажити" }));

        expect(await screen.findByText("Ваші права змінилися. Зробіть файл знову.")).toBeInTheDocument();
        expect(saved).toHaveLength(0);
    });

    it("says why there is no file and leads to the list to ask again", () => {
        show(makeJob({ state: "Failed", canDownload: false, error: "Записів забагато для одного файлу." }));

        expect(screen.getByText("Записів забагато для одного файлу.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До документів" })).toHaveAttribute("href", "/documents");
        expect(screen.queryByRole("navigation", { name: "Хід експорту" })).not.toBeInTheDocument();
    });

    it("says that the reason is gone with the personal data (R16-10)", () => {
        const { unmount } = show(makeJob({ state: "Failed", canDownload: false, error: null }));
        expect(screen.getByText("Подробиці видалено разом із персональними даними.")).toBeInTheDocument();
        unmount();

        show(makeImport({ state: "Failed", canCancel: false, canConfirm: false, report: null, error: "" }));
        expect(screen.getByText("Подробиці видалено разом із персональними даними.")).toBeInTheDocument();
    });

    it.each([
        ["Cancelled", /^Експорт скасовано\. Щоб почати знову/],
        ["Expired", /^Файл більше не доступний/],
    ] as const)("tells what became of it: %s", (state, text) => {
        show(makeJob({ state, canDownload: false }));

        expect(screen.getByText(text)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Завантажити" })).not.toBeInTheDocument();
    });

    it("leads nowhere the person may not go", () => {
        show(makeJob({ kind: "people.users", state: "Failed", canDownload: false }), [Permissions.usersExport]);

        expect(screen.queryByRole("link", { name: "До користувачів" })).not.toBeInTheDocument();
    });
});

describe("an import", () => {
    it("tells whom the cabinet wrote to and what is left to the person (R12-F10)", () => {
        const outcome = {
            ...makeOutcome({ applied: true }),
            created: 2,
            notes: ["Запрошень активувати обліковий запис надіслано: 1 із 2."],
        };
        show(makeImport({ state: "Succeeded", canConfirm: false, report: outcome }));

        expect(screen.getByText("Запрошень активувати обліковий запис надіслано: 1 із 2.")).toBeInTheDocument();
        expect(screen.getByText(/паролі ніхто не передає/)).toBeInTheDocument();
    });

    it("is only a check until it is confirmed", () => {
        show(makeImport({ state: "Running", report: null, canConfirm: false }));

        expect(currentStep("Хід імпорту")).toContain("Перевірка");
        expect(screen.getByRole("heading", { name: "Кабінет перевіряє файл" })).toBeInTheDocument();
        expect(screen.getByText(/^Дані ще не змінюються/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Імпортувати/ })).not.toBeInTheDocument();
    });

    it("shows what would change and imports it once confirmed", async () => {
        const confirmed = mockApi("post", "/api/v1/jobs/{id}/confirmation", { ...makeImport({ state: "Queued", canConfirm: false }) });
        const { user } = show(makeImport());

        expect(currentStep("Хід імпорту")).toContain("Підтвердження");
        for (const [label, value] of [
            ["Нові", "3"],
            ["Змінені", "5"],
            ["Без змін", "4"],
            ["Помилки", "0"],
        ] as const) {
            expect(screen.getByText(label).parentElement).toHaveTextContent(value);
        }

        await user.click(screen.getByRole("button", { name: "Імпортувати 8 записів" }));
        expect(await screen.findByText("Імпорт розпочато. Це може тривати кілька хвилин.")).toBeInTheDocument();
        expect(confirmed).toHaveLength(1);
        expect(confirmed[0]?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
    });

    it("says why the import did not begin", async () => {
        mockApi("post", "/api/v1/jobs/{id}/confirmation", () =>
            problem(409, "job_outdated", "Дані кабінету змінилися. Перевірте файл знову."),
        );
        const { user } = show(makeImport());

        await user.click(screen.getByRole("button", { name: "Імпортувати 8 записів" }));

        expect(await screen.findByText("Дані кабінету змінилися. Перевірте файл знову.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Імпортувати 8 записів" })).toBeEnabled();
    });

    it("offers no import of a file that changes nothing", () => {
        show(makeImport({ report: makeOutcome({ created: 0, updated: 0, unchanged: 12 }) }));

        expect(screen.getByText(/змінювати нічого/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Імпортувати/ })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Обрати інший файл" })).toHaveAttribute("href", "/admin/users/import");
    });

    it("lists what to correct, gives it as a workbook and offers no import", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/jobs/{id}/problems.xlsx", () => file("users-errors.xlsx"));
        const { user } = show(makeImport({ canConfirm: false, report: makeOutcome({ problems }) }));

        expect(screen.getByText("Знайдено помилок: 3")).toBeInTheDocument();
        const table = within(screen.getByRole("table", { name: "Помилки імпорту" }));
        expect(table.getByText("Некоректна адреса.").closest("tr")).toHaveTextContent("4");
        expect(table.getByText("Немає жодного адміністратора.").closest("tr")).toHaveTextContent("Увесь файл");
        expect(screen.queryByRole("button", { name: /^Імпортувати/ })).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Завантажити помилки (Excel)" }));
        await waitFor(() => expect(saved.map(({ name }) => name)).toEqual(["users-errors.xlsx"]));
    });

    it("pages the problems by ten and sorts them all", async () => {
        const many = Array.from({ length: 11 }, (_, index) => ({
            row: index + 2,
            subject: `p${index}`,
            message: `Помилка номер ${index + 2}.`,
        }));
        const { user } = show(makeImport({ canConfirm: false, report: makeOutcome({ problems: many }) }));

        expect(screen.getByText("Помилка номер 2.")).toBeInTheDocument();
        expect(screen.queryByText("Помилка номер 12.")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Рядок" }));
        await user.click(screen.getByRole("button", { name: "Рядок" }));

        expect(await screen.findByText("Помилка номер 12.")).toBeInTheDocument();
        expect(screen.queryByText("Помилка номер 2.")).not.toBeInTheDocument();
    });

    it("begins again with another file on the import page itself", async () => {
        const onAnotherFile = vi.fn();
        const { user } = show(makeImport({ canConfirm: false, report: makeOutcome({ problems }) }), undefined, onAnotherFile);

        await user.click(screen.getByRole("button", { name: "Обрати інший файл" }));

        expect(onAnotherFile).toHaveBeenCalledOnce();
    });

    it("tells how it ended, what follows for the new users and where they are", () => {
        show(makeImport({ state: "Succeeded", canCancel: false, canConfirm: false, report: makeOutcome({ applied: true }) }));

        expect(screen.getByRole("heading", { name: "Імпорт виконано" })).toBeInTheDocument();
        expect(screen.getByText("Створено: 3, оновлено: 5.")).toBeInTheDocument();
        expect(screen.getByText(/^Нові користувачі активують облікові записи самі/)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До користувачів" })).toHaveAttribute("href", "/admin/users");
    });

    it("says nothing of an activation when nobody is new or no users were imported", () => {
        const done = { state: "Succeeded", canCancel: false, canConfirm: false } as const;
        const first = show(makeImport({ ...done, report: makeOutcome({ applied: true, created: 0 }) }));
        expect(screen.queryByText(/активують/)).not.toBeInTheDocument();
        first.unmount();

        show(makeImport({ ...done, kind: "documents.counterparties", report: makeOutcome({ applied: true }) }));
        expect(screen.queryByText(/активують/)).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До контрагентів" })).toHaveAttribute("href", "/counterparties");
    });

    it.each([
        ["Failed", "Файл надто складний."],
        ["Cancelled", "Імпорт скасовано, дані кабінету не змінено."],
        ["Expired", "Файл не підтвердили вчасно, тож кабінет його видалив. Дані не змінено."],
    ] as const)("says that nothing was imported: %s", (state, text) => {
        show(
            makeImport({
                state,
                canCancel: false,
                canConfirm: false,
                report: null,
                error: state === "Failed" ? "Файл надто складний." : null,
            }),
        );

        expect(screen.getByRole("heading", { name: "Імпорт не виконано" })).toBeInTheDocument();
        expect(screen.getByText(text)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Обрати інший файл" })).toBeInTheDocument();
    });
});

it("does not deny a saved import whose report is gone (R11-F02)", () => {
    show(makeImport({ state: "Succeeded", report: null, canCancel: false, canConfirm: false, expiresAt: null }));
    expect(screen.queryByText(/не змінено/)).not.toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Імпорт не виконано" })).not.toBeInTheDocument();
});
