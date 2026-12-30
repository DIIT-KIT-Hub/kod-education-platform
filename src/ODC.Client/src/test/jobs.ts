import { screen } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import { emitLive } from "@/shared/realtime/fakeLive";
import type { Schemas } from "@/test/factories";
import { json, mockApi, type RecordedRequest } from "@/test/server";

/**
 * A job as the server returns it: by default an export of the documents whose file is ready.
 * @param changes What differs.
 * @returns The job.
 */
export function makeJob(changes: Partial<Schemas["JobDto"]> = {}): Schemas["JobDto"] {
    return {
        id: "job-1",
        direction: "Export",
        kind: "documents.register",
        state: "Succeeded",
        format: "Xlsx",
        fileName: "documents-20261109-1200.xlsx",
        fileSize: 2_048,
        canDownload: true,
        canCancel: false,
        canConfirm: false,
        report: null,
        error: null,
        createdAt: "2026-11-09T10:00:00Z",
        finishedAt: "2026-11-09T10:02:00Z",
        expiresAt: "2026-11-12T10:02:00Z",
        isNew: false,
        ...changes,
    };
}

/**
 * The report of an import: by default of a file without errors that is not imported yet.
 * @param changes What differs.
 * @returns The report.
 */
export function makeOutcome(changes: Partial<Schemas["ImportOutcome"]> = {}): Schemas["ImportOutcome"] {
    return { rows: 12, applied: false, created: 3, updated: 5, unchanged: 4, problems: [], ...changes };
}

/**
 * An import as the server returns it: by default a file of users that was checked and waits for the confirmation.
 * @param changes What differs.
 * @returns The job.
 */
export function makeImport(changes: Partial<Schemas["JobDto"]> = {}): Schemas["JobDto"] {
    return makeJob({
        direction: "Import",
        kind: "people.users",
        state: "AwaitingConfirmation",
        format: null,
        fileName: "users.csv",
        canDownload: false,
        canCancel: true,
        canConfirm: true,
        report: makeOutcome(),
        finishedAt: null,
        expiresAt: "2026-11-10T10:00:00Z",
        ...changes,
    });
}

/**
 * Exports through the one control of every list: «Експорт», then the format.
 * @param user The user.
 * @param format The name of the format in the menu.
 */
export async function exportAs(user: UserEvent, format: "Excel" | "PDF" | "CSV"): Promise<void> {
    await user.click(await screen.findByRole("button", { name: "Експорт" }));
    await user.click(await screen.findByRole("menuitem", { name: new RegExp(`^${format}`) }));
}

/** What the page says once a file is ordered. */
export const orderedText = "Файл готується. Завантажити його можна буде у «Файли та імпорт».";

/**
 * The answer to every order of a file: the job that will make it.
 * @returns The answer, for `mockApi`.
 */
export function makeOrdered(): Response {
    return json(makeJob({ state: "Queued", fileName: null, fileSize: null, canDownload: false, canCancel: true, finishedAt: null }), 202);
}

/**
 * A job the server works on: the page reads it as it is at the moment, and hears of each change like in the cabinet.
 */
export interface ServedJob {
    /** The looks of the page at the job. */
    readonly looks: RecordedRequest[];
    /** Changes the job and tells the page (which listens through the fake live connection). */
    readonly become: (changes: Partial<Schemas["JobDto"]>) => void;
}

/**
 * Serves a job at its address. The test must stand the fake in for the live connection
 * (`vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"))`).
 * @param job The job at the beginning.
 * @returns The looks at it and the way to change it.
 */
export function serveJob(job: Schemas["JobDto"]): ServedJob {
    let current = job;
    return {
        looks: mockApi("get", "/api/v1/jobs/{id}", () => json(current)),
        become: (changes) => {
            current = { ...current, ...changes };
            emitLive("JobChanged", current.id);
        },
    };
}
