import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { BackupRunDto } from "@/shared/api/schema";

/** The value of the filter that shows only the backups of the platform. */
export const platformTarget = "platform";

/** How often the page asks again while a backup waits or is being made (ms). */
const backupProgressInterval = 5000;

/**
 * The filters and the paging of the list of backups.
 */
export interface BackupFilters {
    /** An organization's identifier, {@link platformTarget}, or nothing for every backup. */
    readonly target?: string | undefined;
    /** The 1-based page. */
    readonly page: number;
    /** The page size. */
    readonly pageSize: number;
    /** The column the list is sorted by; the newest first without one. */
    readonly sortBy?: string | undefined;
    /** Whether the order is descending. */
    readonly descending?: boolean | undefined;
}

/**
 * The query keys of the backups.
 */
export const backupKeys = {
    all: ["admin", "backups"] as const,
    list: (filters: BackupFilters) => ["admin", "backups", "list", filters] as const,
    status: ["admin", "backups", "status"] as const,
};

/**
 * Whether a backup waits for a server or is being made.
 * @param run The backup, if there is one.
 * @returns True until it ends.
 */
export function isUnderWay(run: BackupRunDto | null | undefined): boolean {
    return run?.outcome === "Queued" || run?.outcome === "Running";
}

/**
 * A page of the backups, newest first unless sorted by a column; asked again while one of them is under way.
 * @param filters The filter and the paging.
 * @returns The query.
 */
export function backupsQuery(filters: BackupFilters) {
    const platform = filters.target === platformTarget;
    return queryOptions({
        queryKey: backupKeys.list(filters),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/backups", {
                    signal,
                    params: {
                        query: {
                            Page: filters.page,
                            PageSize: filters.pageSize,
                            SortBy: filters.sortBy,
                            Descending: filters.descending,
                            Platform: platform || undefined,
                            OrganizationId: platform ? undefined : filters.target,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
        refetchInterval: (query) => (query.state.data?.items.some(isUnderWay) ? backupProgressInterval : false),
    });
}

/**
 * The newest backups of the platform and of every organization; asked again while one of them is under way.
 */
export const backupStatusQuery = queryOptions({
    queryKey: backupKeys.status,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/backups/status", { signal })),
    refetchInterval: (query) => (query.state.data?.targets.some((target) => isUnderWay(target.newest)) ? backupProgressInterval : false),
});

/**
 * Asks for a backup, which a server makes in the background.
 * @param organizationId The organization, or null for the platform.
 * @returns The answer.
 */
export function requestBackup(organizationId: string | null) {
    return unwrap(api.POST("/api/v1/backups", { body: { organizationId } }));
}
