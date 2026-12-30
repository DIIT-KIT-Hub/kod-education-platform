import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { SignerGroupRequestDto, UpdateSignerGroupRequestDto } from "@/shared/api/schema";
import { savedRoutesQuery } from "@/features/documents/api/documentsApi";

/** The key of everything read about the groups. */
const groupsKey = ["signer-groups"] as const;

/** The key of the search for a position or a group. */
const addresseesKey = ["route-addressees"] as const;

/** The longest name of a group (matches SignerGroup.NameMaxLength). */
export const maxGroupNameLength = 100;

/** The most people in a group (matches SignerGroup.MaxMembers). */
export const maxGroupMembers = 50;

/**
 * The groups of the organization by name, each with its people.
 */
export const signerGroupsQuery = queryOptions({
    queryKey: [...groupsKey, "list"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/signer-groups", { signal })),
});

/**
 * Finds people for a group.
 * @param term A part of the name or e-mail (at least two characters).
 * @returns The query.
 */
export function groupPeopleQuery(term: string) {
    return queryOptions({
        queryKey: [...groupsKey, "people", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/signer-groups/people", { signal, params: { query: { term } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * Finds the positions and the groups a step may be addressed to.
 * @param term A part of the name (at least two characters).
 * @returns The query.
 */
export function routeAddresseesQuery(term: string) {
    return queryOptions({
        queryKey: [...addresseesKey, term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/route-addressees", { signal, params: { query: { term } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * Reads the groups again after a change of one, and the saved routes, which show their names.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshSignerGroups(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: groupsKey }),
        queryClient.invalidateQueries({ queryKey: addresseesKey }),
        queryClient.invalidateQueries({ queryKey: savedRoutesQuery.queryKey }),
    ]);
}

/**
 * The changes of the groups.
 */
export const signerGroupsApi = {
    create: (body: SignerGroupRequestDto) => unwrap(api.POST("/api/v1/signer-groups", { body })),
    update: (id: string, body: UpdateSignerGroupRequestDto) =>
        unwrap(api.PUT("/api/v1/signer-groups/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/signer-groups/{id}", { params: { path: { id } } })),
};
