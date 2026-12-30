import { keepPreviousData, queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { WebhookDeliveryDto } from "@/shared/api/schema";
import type { GridView } from "@/shared/lib/gridView";

/** How often the log of deliveries is read again while one waits for its next attempt. */
const waitingRefresh = 10_000;

/**
 * The keys of the queries (invalidated after changes).
 */
export const integrationKeys = {
    keys: ["integrations", "api-keys"] as const,
    webhooks: ["integrations", "webhooks"] as const,
};

/**
 * The person's own API keys, those of every organization of theirs.
 */
export const apiKeysQuery = queryOptions({
    queryKey: [...integrationKeys.keys, "own"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/integrations/api-keys", { signal })),
});

/**
 * The API keys of the organization's people (for whoever manages the accounts there).
 */
export const memberKeysQuery = queryOptions({
    queryKey: [...integrationKeys.keys, "members"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/integrations/api-keys/all", { signal })),
});

/**
 * What a new key may be given here.
 */
export const apiKeyOptionsQuery = queryOptions({
    queryKey: [...integrationKeys.keys, "options"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/integrations/api-keys/options", { signal })),
});

/**
 * The webhooks of the organization.
 */
export const webhooksQuery = queryOptions({
    queryKey: [...integrationKeys.webhooks, "list"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/integrations/webhooks", { signal })),
});

/**
 * A page of a webhook's deliveries, newest first until a column is chosen; it refreshes by itself while one of them waits.
 * @param id The webhook.
 * @param view The order and the page.
 * @returns The query.
 */
export function deliveriesQuery(id: string, view: GridView) {
    return queryOptions({
        queryKey: [...integrationKeys.webhooks, "deliveries", id, view],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/integrations/webhooks/{id}/deliveries", {
                    params: {
                        path: { id },
                        query: {
                            Page: view.page,
                            PageSize: view.pageSize,
                            SortBy: view.sortBy ?? undefined,
                            Descending: view.sortBy ? view.descending : undefined,
                        },
                    },
                    signal,
                }),
            ),
        placeholderData: keepPreviousData,
        refetchInterval: (query) =>
            query.state.data?.items.some((delivery: WebhookDeliveryDto) => delivery.status === "Pending") ? waitingRefresh : false,
    });
}

/**
 * A new API key as its form holds it.
 */
export interface ApiKeyForm {
    /** The name. */
    readonly name: string;
    /** The codes of the chosen permissions. */
    readonly scopes: readonly string[];
    /** The life in days. */
    readonly lifetimeDays: number;
}

/**
 * A webhook as its form holds it.
 */
export interface WebhookForm {
    /** The name. */
    readonly name: string;
    /** The address. */
    readonly url: string;
    /** The names of the events. */
    readonly events: readonly string[];
    /** Whether events are delivered. */
    readonly isActive: boolean;
}

/**
 * The body of a new or changed webhook.
 * @param form The form.
 * @returns The body.
 */
function webhookBody(form: WebhookForm) {
    return { ...form, events: [...form.events] };
}

/**
 * The changes of API keys and webhooks. A secret comes only with the answer that made it and is never kept in the cache.
 */
export const integrationsApi = {
    createKey: async (form: ApiKeyForm): Promise<string> =>
        (await unwrap(api.POST("/api/v1/integrations/api-keys", { body: { ...form, scopes: [...form.scopes] } }))).token,
    revokeKey: (id: string) => unwrap(api.DELETE("/api/v1/integrations/api-keys/{id}", { params: { path: { id } } })),
    revokeMemberKey: (id: string) => unwrap(api.DELETE("/api/v1/integrations/api-keys/all/{id}", { params: { path: { id } } })),
    createWebhook: async (form: WebhookForm): Promise<string> =>
        (await unwrap(api.POST("/api/v1/integrations/webhooks", { body: webhookBody(form) }))).secret,
    updateWebhook: (id: string, form: WebhookForm, revision: string | null) =>
        unwrap(api.PUT("/api/v1/integrations/webhooks/{id}", { params: { path: { id } }, body: { ...webhookBody(form), revision } })),
    removeWebhook: (id: string) => unwrap(api.DELETE("/api/v1/integrations/webhooks/{id}", { params: { path: { id } } })),
    replaceSecret: async (id: string): Promise<string> =>
        (await unwrap(api.POST("/api/v1/integrations/webhooks/{id}/secret", { params: { path: { id } } }))).secret,
    testWebhook: (id: string) => unwrap(api.POST("/api/v1/integrations/webhooks/{id}/test", { params: { path: { id } } })),
    retryDelivery: (id: string, deliveryId: string) =>
        unwrap(api.POST("/api/v1/integrations/webhooks/{id}/deliveries/{deliveryId}/retry", { params: { path: { id, deliveryId } } })),
};
