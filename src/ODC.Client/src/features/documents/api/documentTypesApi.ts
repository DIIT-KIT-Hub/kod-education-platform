import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { DocumentLinkKind, DocumentTypeRequestDto, UpdateDocumentTypeRequestDto } from "@/shared/api/schema";
import { templatesKey } from "@/features/documents/api/documentTemplatesApi";
import { documentKeys, savedRoutesQuery } from "@/features/documents/api/documentsApi";

/**
 * The key of everything read about the types.
 */
const typesKey = ["document-types"] as const;

/**
 * The types of documents of the organization in the order of the lists, the inactive ones too: a document keeps its type.
 * A guest gets only the names of the types of the documents they see.
 */
export const documentTypesQuery = queryOptions({
    queryKey: [...typesKey, "options"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-types", { signal })),
    staleTime: 60_000,
});

/**
 * The types with everything their administrator sees: the numbers, the default route and how many documents have each.
 */
export const managedTypesQuery = queryOptions({
    queryKey: [...typesKey, "managed"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-types/all", { signal })),
});

/**
 * Reads the types again after a change of one, and the documents, which show the names. The templates, whose places are the
 * fields of a type, are read when they are shown next: the page of a deleted type would ask for templates that are gone.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshDocumentTypes(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: typesKey }),
        queryClient.invalidateQueries({ queryKey: documentKeys.all }),
        queryClient.invalidateQueries({ queryKey: savedRoutesQuery.queryKey }),
        queryClient.invalidateQueries({ queryKey: templatesKey, refetchType: "none" }),
    ]);
}

/**
 * The changes of the types.
 */
export const documentTypesApi = {
    create: (body: DocumentTypeRequestDto) => unwrap(api.POST("/api/v1/document-types", { body })),
    update: (id: string, body: UpdateDocumentTypeRequestDto) =>
        unwrap(api.PUT("/api/v1/document-types/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/document-types/{id}", { params: { path: { id } } })),
};

/**
 * The tags of the documents the user sees that begin with a text; without a text the ones used most.
 * @param term The beginning.
 * @returns The query.
 */
export function tagSuggestionsQuery(term: string) {
    return queryOptions({
        queryKey: [...documentKeys.all, "tags", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/tags", { signal, params: { query: { term: term || undefined } } })),
        placeholderData: (previous) => previous,
        staleTime: 60_000,
        // Only a help while typing: a tag is added without it.
        meta: { loadErrors: "quiet" },
    });
}

/**
 * The documents a document is linked to, in both directions; only those the user sees.
 * @param id The document.
 * @returns The query.
 */
export function documentLinksQuery(id: string) {
    return queryOptions({
        queryKey: [...documentKeys.all, "links", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/links", { signal, params: { path: { id } } })),
    });
}

/**
 * The changes of the links of a document.
 */
export const documentLinksApi = {
    add: (id: string, documentId: string, kind: DocumentLinkKind) =>
        unwrap(api.POST("/api/v1/documents/{id}/links", { params: { path: { id } }, body: { documentId, kind } })),
    remove: (id: string, linkId: string) =>
        unwrap(api.DELETE("/api/v1/documents/{id}/links/{linkId}", { params: { path: { id, linkId } } })),
};
