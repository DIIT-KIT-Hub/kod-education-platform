import { queryOptions } from "@tanstack/react-query";
import { orders } from "@/shared/api/requestKey";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { JobDto, ReportFormat } from "@/shared/api/schema";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";

/**
 * The keys of the sections of a document's card. They begin like every other key of the documents, so a change of the
 * document (and a live notification about one) reads them again too.
 */
export const documentCardKeys = {
    history: (id: string) => ["documents", "history", id] as const,
    views: (id: string) => ["documents", "views", id] as const,
    comments: (id: string) => ["documents", "comments", id] as const,
    dealRooms: (id: string) => ["documents", "deal-rooms", id] as const,
    longTermCopies: (id: string) => ["documents", "long-term-copies", id] as const,
};

/**
 * What happened to a document, the newest first.
 * @param id The document.
 * @returns The query.
 */
export function documentHistoryQuery(id: string) {
    return queryOptions({
        queryKey: documentCardKeys.history(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/history", { signal, params: { path: { id } } })),
    });
}

/**
 * Who opened a document. The server refuses whoever neither wrote nor manages it: the section is not shown then.
 * @param id The document.
 * @returns The query.
 */
export function documentViewsQuery(id: string) {
    return queryOptions({
        queryKey: documentCardKeys.views(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/views", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The deals a document is in, those the reader may know of.
 * @param id The document.
 * @returns The query.
 */
export function documentDealsQuery(id: string) {
    return queryOptions({
        queryKey: documentCardKeys.dealRooms(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/deal-rooms", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The long-term copies of the signed files of a document, or why there is none.
 * @param id The document.
 * @returns The query.
 */
export function longTermCopiesQuery(id: string) {
    return queryOptions({
        queryKey: documentCardKeys.longTermCopies(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/long-term-copies", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * A page of the comments of a document, the newest first. There are no live updates of their own: a reader returning to
 * the tab sees what others wrote meanwhile.
 * @param id The document.
 * @param page The page.
 * @returns The query.
 */
export function documentCommentsQuery(id: string, page: number) {
    return queryOptions({
        queryKey: [...documentCardKeys.comments(id), page],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/comments", { signal, params: { path: { id }, query: { page } } })),
        placeholderData: (previous) => previous,
        staleTime: 0,
        refetchOnWindowFocus: true,
    });
}

/**
 * The authors and participants of the documents the user sees, by a part of the name.
 * @param term The text (at least two characters).
 * @returns The query.
 */
export function filterPeopleQuery(term: string) {
    return queryOptions({
        queryKey: ["documents", "filter-people", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/filter-people", { signal, params: { query: { term } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * The person a filter of the register names (their name is not in the view state).
 * @param personId The person, if the filter is on.
 * @returns The query.
 */
export function filterPersonQuery(personId: string | undefined) {
    return queryOptions({
        queryKey: ["documents", "filter-person", personId],
        queryFn: async ({ signal }) =>
            (await unwrap(api.GET("/api/v1/documents/filter-people", { signal, params: { query: { personId } } })))[0] ?? null,
        enabled: personId !== undefined,
        staleTime: 5 * 60_000,
    });
}

/**
 * The units the user's documents are filed under, with the units above them.
 */
export const filterUnitsQuery = queryOptions({
    queryKey: ["documents", "filter-units"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/filter-units", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * Exports what the register shows (every page of it) to a file.
 * @param filters The filters and the sorting.
 * @param format The format.
 * @returns The job that makes the file.
 */
export function exportDocuments(filters: DocumentFilters, format: ReportFormat): Promise<JobDto> {
    return unwrap(
        api.POST("/api/v1/document-exports", {
            headers: orders,
            body: {
                format,
                scope: filters.scope,
                status: filters.status,
                typeId: filters.typeId,
                tags: filters.tags && [...filters.tags],
                signedThisMonth: filters.signedThisMonth,
                createdFrom: filters.createdFrom,
                createdTo: filters.createdTo,
                authorId: filters.authorId,
                unitId: filters.unitId,
                participantId: filters.participantId,
                counterpartyId: filters.counterpartyId,
                caseFileId: filters.caseFileId,
                overdue: filters.overdue,
                withMyResolutions: filters.withMyResolutions,
                showAnnexes: filters.showAnnexes,
                origin: filters.origin,
                search: filters.search,
                content: filters.content,
                sortBy: filters.sortBy,
                descending: filters.descending,
            },
        }),
    );
}

/**
 * The changes of the card's sections.
 */
export const documentCardApi = {
    recordView: (id: string) => unwrap(api.POST("/api/v1/documents/{id}/views", { params: { path: { id } } })),
    comment: (id: string, body: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/comments", { params: { path: { id } }, body: { body } })),
    editComment: (id: string, commentId: string, body: string) =>
        unwrap(api.PUT("/api/v1/documents/{id}/comments/{commentId}", { params: { path: { id, commentId } }, body: { body } })),
    deleteComment: (id: string, commentId: string) =>
        unwrap(api.DELETE("/api/v1/documents/{id}/comments/{commentId}", { params: { path: { id, commentId } } })),
};
