import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/**
 * The search, order and paging of a unit's staff (from the address).
 */
export interface StaffFilters {
    /** The text searched for. */
    readonly search?: string | undefined;
    /** The 1-based page. */
    readonly page: number;
    /** The page size. */
    readonly pageSize: number;
    /** The column the staff is sorted by; the leaders come first without one. */
    readonly sortBy?: string | undefined;
    /** Whether the order is descending. */
    readonly descending?: boolean | undefined;
}

/**
 * The keys of the structure queries.
 */
export const structureKeys = {
    all: ["structure"] as const,
    tree: ["structure", "tree"] as const,
    unit: (id: string) => ["structure", "unit", id] as const,
    staff: (id: string, filters: StaffFilters) => ["structure", "staff", id, filters] as const,
};

/**
 * Every organization with its active units.
 */
export const unitTreeQuery = queryOptions({
    queryKey: structureKeys.tree,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/organization-units", { signal, params: { query: { includeInactive: false } } })),
});

/**
 * A unit: its path, organization and child units.
 * @param id The unit.
 * @returns The query.
 */
export function unitQuery(id: string) {
    return queryOptions({
        queryKey: structureKeys.unit(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/organization-units/{id}", { signal, params: { path: { id } } })),
    });
}

/**
 * A page of a unit's staff.
 * @param id The unit.
 * @param filters The search, order and paging.
 * @returns The query.
 */
export function unitStaffQuery(id: string, filters: StaffFilters) {
    return queryOptions({
        queryKey: structureKeys.staff(id, filters),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/organization-units/{id}/staff", {
                    signal,
                    params: {
                        path: { id },
                        query: {
                            Search: filters.search,
                            Page: filters.page,
                            PageSize: filters.pageSize,
                            SortBy: filters.sortBy,
                            Descending: filters.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}
