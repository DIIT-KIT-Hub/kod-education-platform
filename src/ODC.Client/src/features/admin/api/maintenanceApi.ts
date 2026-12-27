import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { components } from "@/shared/api/schema";
import type { ListParams } from "@/shared/lib/listParams";
import { maintenanceKeys } from "@/shared/maintenance";

/** A maintenance window as its administrators see it. */
export type MaintenanceWindowDto = components["schemas"]["MaintenanceWindowDto"];

/** What the server allows of a window. */
export type MaintenanceLimitsDto = components["schemas"]["MaintenanceLimitsDto"];

/** What a planned window consists of. */
export type MaintenanceRequestDto = components["schemas"]["MaintenanceRequestDto"];

/** How often the page reads an open window again (ms): somebody else or the operator may have changed it. */
const openWindowInterval = 60_000;

/**
 * A page of the maintenance windows: the open one first, then the newest, unless the list names another order.
 * @param list The page and the order.
 * @returns The query.
 */
export function maintenanceWindowsQuery(list: Pick<ListParams, "page" | "pageSize" | "sortBy" | "descending">) {
    const { page, pageSize, sortBy, descending } = list;
    return queryOptions({
        queryKey: [...maintenanceKeys.all, "windows", { page, pageSize, sortBy, descending }] as const,
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/maintenance/windows", {
                    signal,
                    params: { query: { Page: page, PageSize: pageSize, SortBy: sortBy, Descending: sortBy ? descending : undefined } },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * The first window of the list, which is the open one when there is any; read again while one is open.
 */
export const openMaintenanceQuery = queryOptions({
    queryKey: [...maintenanceKeys.all, "windows", "open"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/maintenance/windows", { signal, params: { query: { Page: 1, PageSize: 1 } } })),
    refetchInterval: (query) => (query.state.data?.items.some((item) => item.isOpen) ? openWindowInterval : false),
});

/**
 * How long a window may last and how far ahead it may be planned.
 */
export const maintenanceLimitsQuery = queryOptions({
    queryKey: [...maintenanceKeys.all, "limits"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/maintenance/limits", { signal })),
});

/**
 * Reads everything about the maintenance again.
 * @param queryClient The query client.
 * @returns A promise that ends when what the page shows has been read.
 */
export function refreshMaintenance(queryClient: QueryClient): Promise<void> {
    return queryClient.invalidateQueries({ queryKey: maintenanceKeys.all });
}

/**
 * The changes of the maintenance.
 */
export const maintenanceApi = {
    /**
     * Plans a window, or begins one now.
     * @param plan The plan.
     * @returns The answer.
     */
    schedule: (plan: MaintenanceRequestDto) => unwrap(api.POST("/api/v1/maintenance/windows", { body: plan })),

    /**
     * Changes the open window.
     * @param id The window.
     * @param revision The state of the window the change was made from.
     * @param plan The plan.
     * @returns The answer.
     */
    change: (id: string, revision: number, plan: MaintenanceRequestDto) =>
        unwrap(api.PUT("/api/v1/maintenance/windows/{id}", { params: { path: { id } }, body: { ...plan, revision } })),

    /**
     * Ends a window that has begun or cancels one that has not.
     * @param id The window.
     * @returns The answer.
     */
    end: (id: string) => unwrap(api.POST("/api/v1/maintenance/windows/{id}/end", { params: { path: { id } } })),

    /**
     * Lets this sign-in work while the cabinet is under maintenance.
     * @returns The answer.
     */
    beginBypass: () => unwrap(api.PUT("/api/v1/maintenance/bypass")),

    /**
     * Ends the bypass of this sign-in.
     * @returns The answer.
     */
    endBypass: () => unwrap(api.DELETE("/api/v1/maintenance/bypass")),
};
