import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { orders } from "@/shared/api/requestKey";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { CaseFileRequestDto, CaseFileState, JobDto, RollOverResultDto, UpdateCaseFileRequestDto } from "@/shared/api/schema";
import type { GridView } from "@/shared/lib/gridView";

/**
 * What narrows the list of cases.
 */
export interface CaseFileFilters {
    /** The year of the nomenclature; none means every year. */
    readonly year?: number | undefined;
    /** The state of the cases. */
    readonly state?: CaseFileState | undefined;
    /** Only the closed cases whose retention period is over and that are in no act. */
    readonly expired?: boolean | undefined;
    /** Only the cases the person keeps. */
    readonly kept?: boolean | undefined;
    /** A part of the index or of the title. */
    readonly search?: string | undefined;
}

/**
 * A page of the cases.
 */
export interface CaseFilePageRequest extends CaseFileFilters {
    /** The page, from 1. */
    readonly page: number;
    /** How many rows it has. */
    readonly pageSize: number;
    /** The sort key; the latest year first without one. */
    readonly sortBy?: string | undefined;
    /** Whether the greatest comes first. */
    readonly descending?: boolean | undefined;
}

/**
 * The keys of the queries of the cases.
 */
export const caseFileKeys = {
    all: ["case-files"] as const,
    list: (request: CaseFilePageRequest) => ["case-files", "list", request] as const,
    years: ["case-files", "years"] as const,
    units: ["case-files", "units"] as const,
    details: (id: string) => ["case-files", "details", id] as const,
    inventory: (id: string, view: GridView) => ["case-files", "inventory", id, view] as const,
};

/**
 * A page of the cases of the nomenclature.
 * @param request The filters and the page.
 * @returns The query.
 */
export function caseFilesQuery(request: CaseFilePageRequest) {
    return queryOptions({
        queryKey: caseFileKeys.list(request),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/case-files", {
                    signal,
                    params: {
                        query: {
                            Year: request.year,
                            State: request.state,
                            Expired: request.expired,
                            Kept: request.kept,
                            Search: request.search,
                            Page: request.page,
                            PageSize: request.pageSize,
                            SortBy: request.sortBy,
                            Descending: request.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * The years that have a nomenclature, the latest first.
 */
export const caseFileYearsQuery = queryOptions({
    queryKey: caseFileKeys.years,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/case-files/years", { signal })),
});

/**
 * The units the person keeps the cases of.
 */
export const caseFileUnitsQuery = queryOptions({
    queryKey: caseFileKeys.units,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/case-files/units", { signal })),
});

/**
 * A case. One that does not exist is the page's own state, not a toast.
 * @param id The case.
 * @returns The query.
 */
export function caseFileQuery(id: string) {
    return queryOptions({
        queryKey: caseFileKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/case-files/{id}", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * A page of the inventory of a case: its documents, the destroyed ones too.
 * @param id The case.
 * @param view The page and the order; that of registration without a sort key.
 * @returns The query.
 */
export function caseInventoryQuery(id: string, view: GridView) {
    return queryOptions({
        queryKey: caseFileKeys.inventory(id, view),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/case-files/{id}/inventory", {
                    signal,
                    params: {
                        path: { id },
                        query: {
                            page: view.page,
                            pageSize: view.pageSize,
                            sortBy: view.sortBy ?? undefined,
                            descending: view.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * Reads the cases again after a change, with the documents, which name their case.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshCaseFiles(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: caseFileKeys.all }),
        queryClient.invalidateQueries({ queryKey: ["documents"] }),
    ]);
}

/**
 * Orders the archive package of a case.
 * @param id The case.
 * @returns The job that makes the file.
 */
export function orderCaseArchive(id: string): Promise<JobDto> {
    return unwrap(api.POST("/api/v1/case-files/{id}/archive", { headers: orders, params: { path: { id } } }));
}

/**
 * The changes of the cases.
 */
export const caseFilesApi = {
    create: async (body: CaseFileRequestDto): Promise<string> => (await unwrap(api.POST("/api/v1/case-files", { body }))).id,
    update: (id: string, body: UpdateCaseFileRequestDto) => unwrap(api.PUT("/api/v1/case-files/{id}", { params: { path: { id } }, body })),
    rollOver: (fromYear: number): Promise<RollOverResultDto> => unwrap(api.POST("/api/v1/case-files/roll-over", { body: { fromYear } })),
    close: (id: string) => unwrap(api.POST("/api/v1/case-files/{id}/closure", { params: { path: { id } } })),
    transfer: (id: string) => unwrap(api.POST("/api/v1/case-files/{id}/transfer", { params: { path: { id } } })),
    hold: (id: string, reason: string) => unwrap(api.POST("/api/v1/case-files/{id}/holds", { params: { path: { id } }, body: { reason } })),
    liftHold: (holdId: string) => unwrap(api.DELETE("/api/v1/legal-holds/{id}", { params: { path: { id: holdId } } })),
};
