import { keepPreviousData, queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { ContractDisagreementState, ContractState, ReportFormat } from "@/shared/api/schema";
import { inBackground, receiveExport, type ExportOutcome } from "@/shared/exchange/jobsApi";

/** The shortest text a counterparty is looked for by. */
export const minCounterpartyTerm = 2;

/**
 * The filters of the register with its sorting.
 */
export interface ContractFilters {
    /** The state. */
    readonly state?: ContractState | undefined;
    /** Whether the parties disagree on the contract. */
    readonly disagreements?: ContractDisagreementState | undefined;
    /** A counterparty of the document. */
    readonly counterpartyId?: string | undefined;
    /** Who keeps the contract. */
    readonly responsibleId?: string | undefined;
    /** The unit that keeps it. */
    readonly unitId?: string | undefined;
    /** Within how many days it ends. */
    readonly endsWithin?: number | undefined;
    /** The smallest amount. */
    readonly amountFrom?: number | undefined;
    /** The largest amount. */
    readonly amountTo?: number | undefined;
    /** The currency. */
    readonly currency?: string | undefined;
    /** A part of the number, the subject or the title. */
    readonly search?: string | undefined;
    /** The sorted column. */
    readonly sortBy?: string | undefined;
    /** Whether the largest or the latest goes first. */
    readonly descending: boolean;
}

/**
 * The filters as the addresses of the register take them.
 * @param filters The filters.
 * @returns The query parameters.
 */
function queryOf(filters: ContractFilters) {
    return {
        State: filters.state,
        Disagreements: filters.disagreements,
        CounterpartyId: filters.counterpartyId,
        ResponsibleId: filters.responsibleId,
        UnitId: filters.unitId,
        EndsWithin: filters.endsWithin,
        AmountFrom: filters.amountFrom,
        AmountTo: filters.amountTo,
        Currency: filters.currency,
        Search: filters.search,
    };
}

/**
 * A page of the contracts the person sees.
 * @param filters The filters and the sorting.
 * @param page The page.
 * @param pageSize Its size.
 * @returns The query.
 */
export function contractsQuery(filters: ContractFilters, page: number, pageSize: number) {
    return queryOptions({
        queryKey: ["contracts", "list", filters, page, pageSize],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/contracts", {
                    signal,
                    params: {
                        query: {
                            ...queryOf(filters),
                            SortBy: filters.sortBy,
                            Descending: filters.descending,
                            Page: page,
                            PageSize: pageSize,
                        },
                    },
                }),
            ),
        placeholderData: keepPreviousData,
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The sums of all the contracts the filters leave, a sum per currency.
 * @param filters The filters; the sorting changes nothing.
 * @returns The query.
 */
export function contractTotalsQuery(filters: ContractFilters) {
    const query = queryOf(filters);
    return queryOptions({
        queryKey: ["contracts", "totals", query],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/contracts/totals", { signal, params: { query } })),
        placeholderData: keepPreviousData,
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * Finds counterparties by a part of the name or the code.
 * @param term The text.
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
 * The counterparty a filter is set to, for its name.
 * @param id The counterparty, if any.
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

/**
 * Exports every contract the filters leave to a file and saves it.
 * @param filters The filters and the sorting.
 * @param format The format.
 * @returns How the export ended.
 */
export function exportContracts(filters: ContractFilters, format: ReportFormat): Promise<ExportOutcome> {
    return receiveExport(
        api.POST("/api/v1/contracts/exports", {
            body: {
                format,
                state: filters.state,
                disagreements: filters.disagreements,
                counterpartyId: filters.counterpartyId,
                responsibleId: filters.responsibleId,
                unitId: filters.unitId,
                endsWithin: filters.endsWithin,
                amountFrom: filters.amountFrom,
                amountTo: filters.amountTo,
                currency: filters.currency,
                search: filters.search,
                sortBy: filters.sortBy,
                descending: filters.descending,
            },
            headers: inBackground,
            parseAs: "blob",
        }),
        `contracts.${format.toLowerCase()}`,
    );
}
