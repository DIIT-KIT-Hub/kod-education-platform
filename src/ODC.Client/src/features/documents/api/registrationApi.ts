import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type {
    CreateRegistrationJournalRequestDto,
    DocumentFieldInputDto,
    IncomingDuplicateRequestDto,
    RegisterDocumentRequestDto,
    RegistrationFactsRequestDto,
    ReportFormat,
    UpdateRegistrationJournalRequestDto,
} from "@/shared/api/schema";
import { inBackground, receiveExport, type ExportOutcome } from "@/shared/exchange/jobsApi";
import type { GridView } from "@/shared/lib/gridView";
import { documentKeys, refreshDocuments } from "@/features/documents/api/documentsApi";

/**
 * What narrows the book of a journal.
 */
export interface JournalFilters {
    /** The first day of registration (`yyyy-MM-dd`). */
    readonly from?: string | undefined;
    /** The last day. */
    readonly to?: string | undefined;
    /** A part of the correspondent's name. */
    readonly correspondent?: string | undefined;
    /** A part of the index, the title, the summary or the correspondent's number. */
    readonly search?: string | undefined;
}

/**
 * A page of the book.
 */
export interface JournalPageRequest extends JournalFilters {
    /** The page, from 1. */
    readonly page: number;
    /** How many rows it has. */
    readonly pageSize: number;
    /** The column the lines are sorted by; without one they stand in the order of their indexes. */
    readonly sortBy?: string | undefined;
    /** Whether the greatest (the newest index) comes first. */
    readonly descending: boolean;
}

/**
 * The key of everything read about the registration. It begins like the other keys of the documents, so a change of a
 * document reads it again too.
 */
const registrationKey = [...documentKeys.all, "registration"] as const;

/**
 * The journals whose books the user reads, and every journal for whoever keeps them or the types of documents.
 */
export const journalsQuery = queryOptions({
    queryKey: [...registrationKey, "journals"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/registration-journals", { signal })),
});

/**
 * The units a journal may be limited to.
 */
export const journalUnitsQuery = queryOptions({
    queryKey: [...registrationKey, "units"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/registration-journals/units", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * A page of the documents whose routes ended and which no journal has taken.
 * @param view The page, its size and the order.
 * @returns The query.
 */
export function awaitingRegistrationQuery({ page, pageSize, sortBy, descending }: GridView) {
    return queryOptions({
        queryKey: [...registrationKey, "awaiting", page, pageSize, sortBy, descending],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/registration-journals/awaiting", {
                    signal,
                    params: {
                        query: { Page: page, PageSize: pageSize, ...(sortBy === null ? {} : { SortBy: sortBy, Descending: descending }) },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * A page of the book of a journal.
 * @param id The journal.
 * @param request The filters and the page.
 * @returns The query.
 */
export function journalEntriesQuery(id: string, request: JournalPageRequest) {
    return queryOptions({
        queryKey: [...registrationKey, "book", id, request],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/registration-journals/{id}/entries", {
                    signal,
                    params: {
                        path: { id },
                        query: {
                            From: request.from,
                            To: request.to,
                            Correspondent: request.correspondent,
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
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * Exports the book with its filters (every page of it) to a file and saves it.
 * @param id The journal.
 * @param filters The filters.
 * @param format The format.
 * @returns How the export ended.
 */
export function exportJournal(id: string, filters: JournalFilters, format: ReportFormat): Promise<ExportOutcome> {
    return receiveExport(
        api.POST("/api/v1/registration-journals/{id}/exports", {
            params: { path: { id } },
            body: {
                format,
                from: filters.from,
                to: filters.to,
                correspondent: filters.correspondent,
                search: filters.search,
            },
            headers: inBackground,
            parseAs: "blob",
        }),
        `journal.${format.toLowerCase()}`,
    );
}

/**
 * What the journal says of a document and what the user may do about it.
 * @param id The document.
 * @returns The query.
 */
export function documentRegistrationQuery(id: string) {
    return queryOptions({
        queryKey: [...registrationKey, "document", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/registration", { signal, params: { path: { id } } })),
    });
}

/**
 * The units and the journals the user registers incoming documents in.
 */
export const incomingOptionsQuery = queryOptions({
    queryKey: [...registrationKey, "incoming-options"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/incoming-documents/options", { signal })),
});

/**
 * Whether the same document of a correspondent is registered already.
 * @param request The correspondent with their number and date, or null while something of them is missing.
 * @returns The query.
 */
export function incomingDuplicateQuery(request: IncomingDuplicateRequestDto | null) {
    return queryOptions({
        queryKey: [...registrationKey, "duplicate", request],
        queryFn: async ({ signal }) =>
            request ? (await unwrap(api.POST("/api/v1/incoming-documents/duplicate-checks", { signal, body: request }))).duplicate : null,
        enabled: request !== null,
        // Only a help while typing: the registration checks it again.
        meta: { loadErrors: "quiet" },
    });
}

/**
 * An incoming document as its form sends it.
 */
export interface IncomingDocument extends RegistrationFactsRequestDto {
    readonly title: string;
    readonly typeId: string;
    readonly organizationUnitId: string;
    readonly journalId: string;
    readonly fields: DocumentFieldInputDto[];
    readonly tags: string[];
    readonly file: File;
}

/**
 * Reads the journals again after a change of one, with the documents and the types that name it.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshJournals(queryClient: QueryClient): Promise<void> {
    await Promise.all([refreshDocuments(queryClient), queryClient.invalidateQueries({ queryKey: ["document-types"] })]);
}

/**
 * The changes of the journals.
 */
export const journalsApi = {
    create: (body: CreateRegistrationJournalRequestDto) => unwrap(api.POST("/api/v1/registration-journals", { body })),
    update: (id: string, body: UpdateRegistrationJournalRequestDto) =>
        unwrap(api.PUT("/api/v1/registration-journals/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/registration-journals/{id}", { params: { path: { id } } })),
};

/**
 * The registration of documents.
 */
export const registrationApi = {
    register: (id: string, body: RegisterDocumentRequestDto) =>
        unwrap(api.POST("/api/v1/documents/{id}/registration", { params: { path: { id } }, body })),
    change: (id: string, body: RegistrationFactsRequestDto) =>
        unwrap(api.PUT("/api/v1/documents/{id}/registration", { params: { path: { id } }, body })),
    receive: async (body: IncomingDocument): Promise<string> =>
        (await unwrap(api.POST("/api/v1/incoming-documents", { body, bodySerializer: toFormData }))).id,
};
