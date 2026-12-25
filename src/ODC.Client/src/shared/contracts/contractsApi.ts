import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type {
    ContractCompletionRequestDto,
    ContractTerminationRequestDto,
    ContractTermsRequestDto,
    DisagreementNoteRequestDto,
} from "@/shared/api/schema";

/**
 * The card of a contract. Its key begins like every key of the documents, so a change of the document reads it again.
 * Somebody who may not read the terms gets a refusal: the section is left out then.
 * @param documentId The document.
 * @returns The query.
 */
export function contractQuery(documentId: string) {
    return queryOptions({
        queryKey: ["documents", "contract", documentId],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/contract", { signal, params: { path: { id: documentId } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * Finds who may be responsible for a contract.
 * @param term A part of the name or e-mail (at least two characters).
 * @returns The query.
 */
export function contractPeopleQuery(term: string) {
    return queryOptions({
        queryKey: ["contracts", "people", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/contracts/people", { signal, params: { query: { term } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * The units a contract may be kept by.
 */
export const contractUnitsQuery = queryOptions({
    queryKey: ["contracts", "units"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/contracts/units", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * Reads what shows a contract again after a change: the card, the register and the home page.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshContracts(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["documents"] }),
        queryClient.invalidateQueries({ queryKey: ["contracts"] }),
        queryClient.invalidateQueries({ queryKey: ["dashboard"] }),
    ]);
}

/**
 * The changes of a contract.
 */
export const contractsApi = {
    setTerms: (id: string, body: ContractTermsRequestDto) =>
        unwrap(api.PUT("/api/v1/documents/{id}/contract", { params: { path: { id } }, body })),
    noteDisagreements: (id: string, body: DisagreementNoteRequestDto) =>
        unwrap(api.PUT("/api/v1/documents/{id}/contract/disagreement-note", { params: { path: { id } }, body })),
    terminate: (id: string, body: ContractTerminationRequestDto) =>
        unwrap(api.POST("/api/v1/documents/{id}/contract/termination", { params: { path: { id } }, body })),
    complete: (id: string, body: ContractCompletionRequestDto) =>
        unwrap(api.POST("/api/v1/documents/{id}/contract/completion", { params: { path: { id } }, body })),
};
