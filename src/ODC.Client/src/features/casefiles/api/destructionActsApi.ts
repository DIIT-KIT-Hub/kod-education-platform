import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { DestructionApprover } from "@/shared/api/schema";
import { refreshCaseFiles } from "./caseFilesApi";

/** How often the page of an act being executed looks how far it went, in milliseconds. */
const executionInterval = 3_000;

/**
 * The keys of the queries of the acts.
 */
export const destructionActKeys = {
    all: ["destruction-acts"] as const,
    list: (awaitingMe: boolean, page: number, pageSize: number) => ["destruction-acts", "list", awaitingMe, page, pageSize] as const,
    details: (id: string) => ["destruction-acts", "details", id] as const,
};

/**
 * A page of the acts of destruction, the newest first.
 * @param awaitingMe Whether only those that wait for the person's approval.
 * @param page The page, from 1.
 * @param pageSize How many rows it has.
 * @returns The query.
 */
export function destructionActsQuery(awaitingMe: boolean, page: number, pageSize: number) {
    return queryOptions({
        queryKey: destructionActKeys.list(awaitingMe, page, pageSize),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/destruction-acts", {
                    signal,
                    params: { query: { AwaitingMe: awaitingMe || undefined, Page: page, PageSize: pageSize } },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * An act with its cases; while it is being executed it is read again and again.
 * @param id The act.
 * @returns The query.
 */
export function destructionActQuery(id: string) {
    return queryOptions({
        queryKey: destructionActKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/destruction-acts/{id}", { signal, params: { path: { id } } })),
        refetchInterval: (query) => (query.state.data?.state === "Executing" ? executionInterval : false),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * Reads the acts and their cases again after a change.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshDestructionActs(queryClient: QueryClient): Promise<void> {
    await Promise.all([queryClient.invalidateQueries({ queryKey: destructionActKeys.all }), refreshCaseFiles(queryClient)]);
}

/**
 * The changes of the acts.
 */
export const destructionActsApi = {
    prepare: async (caseFileIds: readonly string[], note: string): Promise<string> =>
        (await unwrap(api.POST("/api/v1/destruction-acts", { body: { caseFileIds: [...caseFileIds], note: note || null } }))).id,
    approve: (id: string, approver: DestructionApprover) =>
        unwrap(api.POST("/api/v1/destruction-acts/{id}/approvals", { params: { path: { id } }, body: { as: approver } })),
    refuse: (id: string, reason: string) =>
        unwrap(api.POST("/api/v1/destruction-acts/{id}/refusal", { params: { path: { id } }, body: { reason } })),
    cancel: (id: string) => unwrap(api.POST("/api/v1/destruction-acts/{id}/cancellation", { params: { path: { id } } })),
    execute: (id: string, number: string) =>
        unwrap(api.POST("/api/v1/destruction-acts/{id}/execution", { params: { path: { id } }, body: { number } })),
};
