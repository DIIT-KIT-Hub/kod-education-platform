import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/** The beginning of the keys of the queries of the check. */
export const integrityKey = ["document-integrity"] as const;

/**
 * A page of the report of long-term keeping.
 * @param months How many months ahead to look for signatures that can no longer be verified; none lists the damaged files.
 * @param page The page, from 1.
 * @param pageSize How many rows it has.
 * @returns The query.
 */
export function documentIntegrityQuery(months: number | undefined, page: number, pageSize: number) {
    return queryOptions({
        queryKey: [...integrityKey, months ?? null, page, pageSize],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/document-integrity", { signal, params: { query: { Months: months, Page: page, PageSize: pageSize } } }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * Records that the person knows of a damaged file.
 * @param documentId The document.
 * @returns Settles once it is recorded.
 */
export function acknowledgeIntegrityFailure(documentId: string) {
    return unwrap(api.POST("/api/v1/document-integrity/{id}/acknowledgement", { params: { path: { id: documentId } } }));
}
