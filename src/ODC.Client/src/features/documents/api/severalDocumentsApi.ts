import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/**
 * The cards of the documents reviewed before they are signed together. Kept apart from the other document queries: what
 * the person reviewed must not change under their eyes, so nothing but {@link reviewedKeys} reads them again, and they
 * are forgotten with the window.
 */
export const reviewedKeys = {
    all: ["documents-to-sign"] as const,
};

/**
 * The card of a document in the review; its failure is told in its row.
 * @param id The document.
 * @returns The query.
 */
export function reviewedDocumentQuery(id: string) {
    return queryOptions({
        queryKey: [...reviewedKeys.all, id] as const,
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}", { signal, params: { path: { id } } })),
        staleTime: Infinity,
        gcTime: 0,
        meta: { loadErrors: "quiet" },
    });
}
