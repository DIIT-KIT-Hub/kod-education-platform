import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/** The periods of the overview in days (the server takes no other). */
export const overviewPeriods = [30, 90, 365] as const;

/** A period of the overview. */
export type OverviewPeriod = (typeof overviewPeriods)[number];

/**
 * How the documents of the organizations the user manages documents in move along their routes. The key begins like every
 * other key of the documents, so a change of one reads it again.
 * @param days The period of the finished documents.
 * @returns The query.
 */
export function documentsOverviewQuery(days: OverviewPeriod) {
    return queryOptions({
        queryKey: ["documents", "overview", days],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/overview", { signal, params: { query: { days } } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * A new deadline of the stage a document waits on.
 */
export interface DeadlineForm {
    /** The new last day (`yyyy-MM-dd`). */
    readonly day: string;
    /** Why it is changed. */
    readonly reason: string;
}

/**
 * The changes of deadlines.
 */
export const deadlinesApi = {
    /**
     * Moves the deadline of the current stage.
     * @param id The document.
     * @param shown When the shown document was sent, and the stage shown as the current one: the server refuses when either
     * has changed.
     * @param form The new day and the reason.
     * @returns Settles once it is saved.
     */
    move: (id: string, shown: { readonly submittedAt: string | null; readonly stage: number }, form: DeadlineForm) =>
        unwrap(api.PUT("/api/v1/documents/{id}/deadline", { params: { path: { id } }, body: { ...form, ...shown } })),
};
