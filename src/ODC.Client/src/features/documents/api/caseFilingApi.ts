import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { documentKeys, refreshDocuments } from "./documentsApi";

/** How many cases the search of a case shows. */
const shownCases = 10;

/**
 * Finds cases of the nomenclature by a part of the index or of the title, the latest year first.
 * @param term The words; none lists the first cases.
 * @param filing Whether a document is being put into one: only the open cases the person keeps are found then.
 * @param enabled Whether to look at all.
 * @returns The query.
 */
export function caseOptionsQuery(term: string, filing: boolean, enabled: boolean) {
    return queryOptions({
        queryKey: ["case-files", "options", term, filing],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/case-files", {
                    signal,
                    params: {
                        query: {
                            Search: term || undefined,
                            Kept: filing || undefined,
                            State: filing ? "Open" : undefined,
                            Page: 1,
                            PageSize: shownCases,
                        },
                    },
                }),
            ),
        enabled,
        placeholderData: (previous) => previous,
    });
}

/**
 * The case a filter of the register names (its name is not in the view state).
 * @param id The case, if the filter is on.
 * @returns The query.
 */
export function filterCaseQuery(id: string | undefined) {
    return queryOptions({
        queryKey: ["case-files", "filter", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/case-files/{id}", { signal, params: { path: { id: id ?? "" } } })),
        enabled: id !== undefined,
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The case a document lies in and what forbids its destruction.
 * @param id The document.
 * @returns The query.
 */
export function documentCaseQuery(id: string) {
    return queryOptions({
        queryKey: [...documentKeys.all, "case-file", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/case-file", { signal, params: { path: { id } } })),
    });
}

/**
 * Whether a row of the register is a completed document that may be put into a case. An annex goes with its main document.
 * @param item The row.
 * @returns Whether it may be chosen.
 */
export function isFileable(item: DocumentListItemDto): boolean {
    const status = item.archivedFrom ?? item.status;
    return item.packageId === null && (status === "Signed" || status === "Approved" || status === "Annulled");
}

/**
 * Reads the documents and the cases again after a change.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshFiling(queryClient: QueryClient): Promise<void> {
    await Promise.all([refreshDocuments(queryClient), queryClient.invalidateQueries({ queryKey: ["case-files"] })]);
}

/**
 * The changes of the case of a document.
 */
export const caseFilingApi = {
    file: (id: string, caseFileId: string) =>
        unwrap(api.PUT("/api/v1/documents/{id}/case-file", { params: { path: { id } }, body: { caseFileId } })),
    hold: (id: string, reason: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/legal-holds", { params: { path: { id } }, body: { reason } })),
    liftHold: (holdId: string) => unwrap(api.DELETE("/api/v1/legal-holds/{id}", { params: { path: { id: holdId } } })),
};
