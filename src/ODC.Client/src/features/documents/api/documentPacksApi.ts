import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { InstallDocumentPackRequestDto } from "@/shared/api/schema";
import { refreshDocumentTypes } from "@/features/documents/api/documentTypesApi";

/**
 * The key of everything read about the packs.
 */
const packsKey = ["document-packs"] as const;

/**
 * The ready-made packs of document types with their latest installation in the organization.
 */
export const documentPacksQuery = queryOptions({
    queryKey: [...packsKey, "list"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-packs", { signal })),
});

/**
 * What installing a pack would create now and what the organization has already.
 * @param id The pack.
 * @returns The query.
 */
export function documentPackQuery(id: string) {
    return queryOptions({
        queryKey: [...packsKey, "preview", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-packs/{id}", { signal, params: { path: { id } } })),
    });
}

/**
 * Creates the chosen types of a pack.
 * @param id The pack.
 * @param body What was chosen.
 * @returns What was created and what was left out.
 */
export function installDocumentPack(id: string, body: InstallDocumentPackRequestDto) {
    return unwrap(api.POST("/api/v1/document-packs/{id}/installation", { params: { path: { id } }, body }));
}

/**
 * Reads the packs and the types again: an installation changes both, and a refused one shows that they changed.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshDocumentPacks(queryClient: QueryClient): Promise<void> {
    await Promise.all([queryClient.invalidateQueries({ queryKey: packsKey }), refreshDocumentTypes(queryClient)]);
}
