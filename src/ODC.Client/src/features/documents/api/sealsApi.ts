import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { ReportFormat } from "@/shared/api/schema";
import { inBackground, receiveExport, type ExportOutcome } from "@/shared/exchange/jobsApi";
import type { GridView } from "@/shared/lib/gridView";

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
 * A page of the uses of the organization's electronic seal, the newest first unless another order is asked for.
 * @param filters The filters.
 * @param view The page, its size and the order.
 * @returns The query.
 */
export function sealUsesQuery(filters: SealUseFilters, { page, pageSize, sortBy, descending }: GridView) {
    return queryOptions({
        queryKey: ["documents", "seal-uses", filters, page, pageSize, sortBy, descending] as const,
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/documents/seal-uses", {
                    signal,
                    params: {
                        query: {
                            From: filters.from,
                            To: filters.to,
                            UserId: filters.userId,
                            Page: page,
                            PageSize: pageSize,
                            ...(sortBy === null ? {} : { SortBy: sortBy, Descending: descending }),
                        },
                    },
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
 * @returns How the export ended.
 */
export function exportSealUses(filters: SealUseFilters, format: ReportFormat): Promise<ExportOutcome> {
    return receiveExport(
        api.POST("/api/v1/documents/seal-uses/exports", {
            body: { format, from: filters.from, to: filters.to, userId: filters.userId },
            headers: inBackground,
            parseAs: "blob",
        }),
        `seal-uses.${format.toLowerCase()}`,
    );
}
