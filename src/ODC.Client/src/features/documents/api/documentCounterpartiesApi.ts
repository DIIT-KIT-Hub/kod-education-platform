import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/** The most counterparties of a document (the server allows no more). */
export const maxDocumentCounterparties = 10;

/** The shortest text the counterparties are looked for by. */
export const minCounterpartyTerm = 2;

/**
 * Finds active counterparties to name in a document or to filter the register by.
 * @param term A part of a name or of the ЄДРПОУ code.
 * @returns The query.
 */
export function counterpartyOptionsQuery(term: string) {
    return queryOptions({
        queryKey: ["counterparties", "options", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/counterparties/options", { signal, params: { query: { search: term } } })),
        enabled: term.length >= minCounterpartyTerm,
        staleTime: 60_000,
    });
}

/**
 * The counterparty a filter of the register names (its name is not in the view state).
 * @param id The counterparty, if the filter is on.
 * @returns The query.
 */
export function filterCounterpartyQuery(id: string | undefined) {
    return queryOptions({
        queryKey: ["counterparties", "filter", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/counterparties/{id}", { signal, params: { path: { id: id ?? "" } } })),
        enabled: id !== undefined,
        staleTime: 5 * 60_000,
        meta: { loadErrors: "refusal-is-content" },
    });
}
