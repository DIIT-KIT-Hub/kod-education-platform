import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { GridView } from "@/shared/lib/gridView";
import { refreshDocuments } from "@/features/documents/api/documentsApi";

/** The key of everything read for a replacement. */
const reassignmentKey = ["document-reassignments"] as const;

/** The most documents one replacement changes (matches ReassignDocumentsHandler). */
export const maxReassigned = 500;

/**
 * Finds a person for a replacement.
 * @param term A part of the name or e-mail (at least two characters).
 * @param awaited Whether to find those the documents wait for, not those who may take their place.
 * @returns The query.
 */
export function reassignmentPeopleQuery(term: string, awaited: boolean) {
    return queryOptions({
        queryKey: [...reassignmentKey, "people", term, awaited],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-reassignments/people", { signal, params: { query: { term, awaited } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * The documents that wait for a person, with what keeps another one from taking their place.
 * @param fromId Who is replaced.
 * @param toId Who takes their place.
 * @param view The page, its size and the order.
 * @returns The query.
 */
export function reassignmentPreviewQuery(fromId: string, toId: string, { page, pageSize, sortBy, descending }: GridView) {
    return queryOptions({
        queryKey: [...reassignmentKey, "preview", fromId, toId, page, pageSize, sortBy, descending] as const,
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/document-reassignments/preview", {
                    signal,
                    params: {
                        query: {
                            FromId: fromId,
                            ToId: toId,
                            Page: page,
                            PageSize: pageSize,
                            ...(sortBy === null ? {} : { SortBy: sortBy, Descending: descending }),
                        },
                    },
                }),
            ),
        enabled: fromId !== "" && toId !== "" && fromId !== toId,
        // Another page keeps the former one in sight, other people do not.
        placeholderData: (previous, query) => (query?.queryKey[2] === fromId && query.queryKey[3] === toId ? previous : undefined),
    });
}

/**
 * Puts one person in the place of another on every document that waits for them (the server asks for a fresh second factor).
 * @param fromId Who is replaced.
 * @param toId Who takes their place.
 * @returns How many documents were changed, left out and remain.
 */
export function reassignDocuments(fromId: string, toId: string) {
    return unwrap(api.POST("/api/v1/document-reassignments", { body: { fromId, toId } }));
}

/**
 * Reads the preview and the documents again after a replacement.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshReassignment(queryClient: QueryClient): Promise<void> {
    await Promise.all([queryClient.invalidateQueries({ queryKey: reassignmentKey }), refreshDocuments(queryClient)]);
}
