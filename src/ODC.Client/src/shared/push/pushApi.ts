import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { PushSubscriptionRequestDto } from "@/shared/api/schema";
import { readBrowserPush } from "./browserPush";

/**
 * The keys of the queries about the notifications of browsers.
 */
export const pushKeys = {
    all: ["push"] as const,
};

/**
 * The cabinet's public key and the browsers the person turned the notifications on in; read anew, since another device
 * may have changed the list.
 */
export const pushSettingsQuery = queryOptions({
    queryKey: [...pushKeys.all, "settings"] as const,
    queryFn: ({ signal }) => pushApi.settings(signal),
    staleTime: 0,
});

/**
 * What this browser says of its notifications; read again on every return to the tab, since the permission is changed
 * outside the page.
 */
export const browserPushQuery = queryOptions({
    queryKey: [...pushKeys.all, "browser"] as const,
    queryFn: readBrowserPush,
    staleTime: 0,
});

/**
 * The requests about the notifications of browsers.
 */
export const pushApi = {
    settings: (signal?: AbortSignal) => unwrap(api.GET("/api/v1/notifications/push", { signal })),
    subscribe: (body: PushSubscriptionRequestDto) => unwrap(api.POST("/api/v1/notifications/push", { body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/notifications/push/{id}", { params: { path: { id } } })),
    removeEndpoint: (endpoint: string, signal: AbortSignal) =>
        unwrap(api.POST("/api/v1/notifications/push/removals", { body: { endpoint }, signal })),
    test: () => unwrap(api.POST("/api/v1/notifications/push/test")),
};
