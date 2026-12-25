import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { RegisterFormat } from "@/shared/api/schema";
import { downloadAnswer } from "@/shared/lib/download";

/**
 * The filters of the journal of the seal.
 */
export interface SealUseFilters {
    /** The first day (`yyyy-MM-dd`). */
    readonly from?: string | undefined;
    /** The last day (`yyyy-MM-dd`). */
    readonly to?: string | undefined;
    /** Only the uses of this person. */
    readonly userId?: string | undefined;
}

/**
 * A page of the uses of the organization's electronic seal, the newest first.
 * @param filters The filters.
 * @param page The page, from 1.
 * @param pageSize How many uses a page shows.
 * @returns The query.
 */
export function sealUsesQuery(filters: SealUseFilters, page: number, pageSize: number | undefined) {
    return queryOptions({
        queryKey: ["documents", "seal-uses", filters, page, pageSize] as const,
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/documents/seal-uses", {
                    signal,
                    params: { query: { From: filters.from, To: filters.to, UserId: filters.userId, Page: page, PageSize: pageSize } },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * Everybody who ever put the seal, for the filter of the journal.
 */
export const sealUsersQuery = queryOptions({
    queryKey: ["documents", "seal-users"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/seal-uses/people", { signal })),
    staleTime: 60_000,
});

/**
 * Exports the journal with its filters to a file and saves it.
 * @param filters The filters.
 * @param format The format.
 * @returns The name the file was saved under.
 */
export function exportSealUses(filters: SealUseFilters, format: RegisterFormat): Promise<string> {
    return downloadAnswer(
        api.POST("/api/v1/documents/seal-uses/exports", {
            body: { format, from: filters.from, to: filters.to, userId: filters.userId },
            parseAs: "blob",
        }),
        `seal-uses.${format.toLowerCase()}`,
    );
}
