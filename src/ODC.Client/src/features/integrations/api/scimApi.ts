import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { ScimTokenDto } from "@/shared/api/schema";

/**
 * The key of the queries (invalidated after changes).
 */
export const scimKey = ["integrations", "scim"] as const;

/**
 * The provisioning connections of the organization.
 */
export const scimConnectionsQuery = queryOptions({
    queryKey: [...scimKey, "list"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/integrations/scim-connections", { signal })),
});

/**
 * What a new connection may give here, and the address of SCIM.
 */
export const scimOptionsQuery = queryOptions({
    queryKey: [...scimKey, "options"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/integrations/scim-connections/options", { signal })),
});

/**
 * A new connection as its form holds it.
 */
export interface ScimConnectionForm {
    /** The name. */
    readonly name: string;
    /** The unit new people work in. */
    readonly unitId: string;
    /** Their role. */
    readonly roleId: string;
    /** The life of the token in days. */
    readonly lifetimeDays: number;
}

/**
 * The changes of the connections. A token comes only with the answer that made it and is never kept in the cache.
 */
export const scimApi = {
    create: (form: ScimConnectionForm): Promise<ScimTokenDto> =>
        unwrap(api.POST("/api/v1/integrations/scim-connections", { body: { ...form } })),
    renew: (id: string, lifetimeDays: number): Promise<ScimTokenDto> =>
        unwrap(api.POST("/api/v1/integrations/scim-connections/{id}/token", { params: { path: { id } }, body: { lifetimeDays } })),
    revoke: (id: string) => unwrap(api.DELETE("/api/v1/integrations/scim-connections/{id}", { params: { path: { id } } })),
};
