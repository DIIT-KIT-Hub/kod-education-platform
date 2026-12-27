import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { CounterpartyImportReportDto, CounterpartyKind, CounterpartyRequestDto } from "@/shared/api/schema";
import type { GridView } from "@/shared/lib/gridView";

/**
 * What narrows the directory.
 */
export interface CounterpartyFilters {
    /** A part of a name or of the public code. */
    readonly search?: string | undefined;
    /** Who the counterparties are. */
    readonly kind?: CounterpartyKind | undefined;
    /** Whether they are offered to authors. */
    readonly isActive: boolean;
}

/**
 * A page of the directory.
 */
export interface CounterpartyPageRequest extends CounterpartyFilters {
    /** The page, from 1. */
    readonly page: number;
    /** How many rows it has. */
    readonly pageSize: number;
    /** The sort key; by the name without one. */
    readonly sortBy?: string | undefined;
    /** Whether the greatest comes first. */
    readonly descending: boolean;
}

/**
 * The keys of the directory's queries.
 */
export const counterpartyKeys = {
    all: ["counterparties"] as const,
    list: (request: CounterpartyPageRequest) => ["counterparties", "list", request] as const,
    details: (id: string) => ["counterparties", "details", id] as const,
    documents: (id: string, archive: boolean, view: GridView) => ["counterparties", "documents", id, archive, view] as const,
};

/**
 * A page of the counterparties of the organization.
 * @param request The filters and the page.
 * @returns The query.
 */
export function counterpartiesQuery(request: CounterpartyPageRequest) {
    return queryOptions({
        queryKey: counterpartyKeys.list(request),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/counterparties", {
                    signal,
                    params: {
                        query: {
                            Kind: request.kind,
                            IsActive: request.isActive,
                            Search: request.search,
                            Page: request.page,
                            PageSize: request.pageSize,
                            SortBy: request.sortBy,
                            Descending: request.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * A counterparty with its contacts. One that does not exist is the page's own state, not a toast.
 * @param id The counterparty.
 * @returns The query.
 */
export function counterpartyQuery(id: string) {
    return queryOptions({
        queryKey: counterpartyKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/counterparties/{id}", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * A page of the documents that name a counterparty, of those the user may see.
 * @param id The counterparty.
 * @param archive Whether to show the archived ones instead of the others.
 * @param view The order and the page.
 * @returns The query.
 */
export function counterpartyDocumentsQuery(id: string, archive: boolean, view: GridView) {
    return queryOptions({
        queryKey: counterpartyKeys.documents(id, archive, view),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/counterparties/{id}/documents", {
                    signal,
                    params: {
                        path: { id },
                        query: {
                            archive,
                            Page: view.page,
                            PageSize: view.pageSize,
                            SortBy: view.sortBy ?? undefined,
                            Descending: view.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * Reads the directory again after a change, and the documents, which show the names.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshCounterparties(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: counterpartyKeys.all }),
        queryClient.invalidateQueries({ queryKey: ["documents"] }),
    ]);
}

/**
 * The address of the export of what the directory shows.
 * @param filters The filters.
 * @returns The address.
 */
export function counterpartiesExportUrl({ search, kind, isActive }: CounterpartyFilters): string {
    const query = new URLSearchParams({ isActive: String(isActive) });
    if (search) {
        query.set("search", search);
    }

    if (kind) {
        query.set("kind", kind);
    }

    return apiUrl(`/api/v1/counterparties/export?${query}`);
}

/**
 * The address of the workbook to fill in for the import.
 * @returns The address.
 */
export function importTemplateUrl(): string {
    return apiUrl("/api/v1/counterparties/import/template");
}

/**
 * The changes of the directory.
 */
export const counterpartiesApi = {
    create: async (body: CounterpartyRequestDto): Promise<string> => (await unwrap(api.POST("/api/v1/counterparties", { body }))).id,
    update: (id: string, body: CounterpartyRequestDto) =>
        unwrap(api.PUT("/api/v1/counterparties/{id}", { params: { path: { id } }, body })),
    setActive: (id: string, isActive: boolean) =>
        unwrap(api.PUT("/api/v1/counterparties/{id}/status", { params: { path: { id } }, body: { isActive } })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/counterparties/{id}", { params: { path: { id } } })),
    importFile: (file: File, dryRun: boolean): Promise<CounterpartyImportReportDto> =>
        unwrap(
            api.POST("/api/v1/counterparties/import", {
                params: { query: { dryRun } },
                body: { file },
                bodySerializer: toFormData,
            }),
        ),
};
