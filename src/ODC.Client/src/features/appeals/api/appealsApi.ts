import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type {
    AppealAssignmentRequestDto,
    AppealClosingRequestDto,
    AppealExtensionRequestDto,
    AppealKind,
    AppealListView,
    AppealRedirectionRequestDto,
    AppealRegistrationRequestDto,
    AppealReturnPlanRequestDto,
    AppealReturnRequestDto,
    AppealSettingAsideRequestDto,
    AppealShorteningRequestDto,
    AppealState,
    ReportFormat,
} from "@/shared/api/schema";
import { inBackground, receiveExport, type ExportOutcome } from "@/shared/exchange/jobsApi";

/**
 * What narrows the register of citizens' appeals.
 */
export interface AppealFilters {
    /** The tab of the register. */
    readonly view: AppealListView;
    /** The kind of the appeals. */
    readonly kind?: AppealKind | undefined;
    /** The state of the appeals. */
    readonly state?: AppealState | undefined;
    /** The topic. */
    readonly topicId?: string | undefined;
    /** The responsible unit; the units under it count too. */
    readonly unitId?: string | undefined;
    /** Who carries the appeals out. */
    readonly executorId?: string | undefined;
    /** Only those the reader carries out, their own or an absent colleague's. */
    readonly isMine?: true | undefined;
    /** The first day of registration (`yyyy-MM-dd`). */
    readonly registeredFrom?: string | undefined;
    /** The last day of registration (`yyyy-MM-dd`). */
    readonly registeredTo?: string | undefined;
    /** A part of the index, the subject or, where the reader may search by it, the applicant's name. */
    readonly search?: string | undefined;
}

/**
 * What decides the deadline of an appeal that is being registered.
 */
export interface AppealTerms {
    /** The kind. */
    readonly kind: AppealKind;
    /** The day it came (`yyyy-MM-dd`). */
    readonly receivedOn: string;
    /** The time it came (`HH:mm:ss`), needed for an urgent request. */
    readonly receivedTime?: string | undefined;
    /** Whether it needs no further study. */
    readonly isSimple: boolean;
    /** Whether the request is urgent. */
    readonly isUrgent: boolean;
}

/**
 * The order of the register.
 */
export interface AppealOrder {
    /** The sort key of the column; null for the order of the tab. */
    readonly sortBy: string | null;
    /** Whether the greatest comes first. */
    readonly descending: boolean;
}

/** The order of the tab itself. */
const ownOrder: AppealOrder = { sortBy: null, descending: false };

/**
 * The keys of the queries of citizens' appeals.
 */
export const appealKeys = {
    all: ["appeals"] as const,
    list: (filters: AppealFilters, page: number, pageSize: number, order: AppealOrder) =>
        ["appeals", "list", filters, page, pageSize, order.sortBy, order.descending] as const,
    details: (id: string) => ["appeals", "details", id] as const,
    report: (from: string, to: string) => ["appeals", "report", from, to] as const,
};

/**
 * A page of the register. It is asked for with a POST, so that a searched name never stands in an address.
 * @param filters The filters.
 * @param page The page, from 1.
 * @param pageSize How many rows it has.
 * @param order The order; that of the tab unless given.
 * @returns The query.
 */
export function appealListQuery(filters: AppealFilters, page: number, pageSize: number, order = ownOrder) {
    const sorting = order.sortBy === null ? {} : { sortBy: order.sortBy, descending: order.descending };
    return queryOptions({
        queryKey: appealKeys.list(filters, page, pageSize, order),
        queryFn: ({ signal }) => unwrap(api.POST("/api/v1/appeals/searches", { signal, body: { ...filters, page, pageSize, ...sorting } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * What the forms and the filters of the register offer, and what the reader may do.
 */
export const appealOptionsQuery = queryOptions({
    queryKey: ["appeals", "options"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/appeals/options", { signal })),
});

/**
 * An appeal. One that is not there is a state of the page, not a toast.
 * @param id The appeal.
 * @returns The query.
 */
export function appealQuery(id: string) {
    return queryOptions({
        queryKey: appealKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/appeals/{id}", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The deadline an appeal would get if it were registered now.
 * @param terms What decides it.
 * @returns The query.
 */
export function appealDeadlineQuery(terms: AppealTerms) {
    return queryOptions({
        queryKey: ["appeals", "deadline", terms],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/appeals/deadline", { signal, params: { query: { ...terms } } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * The appeals of the same applicant on the same subject within a year.
 * @param applicantName The applicant's name.
 * @param subject The subject.
 * @returns The query.
 */
export function appealDuplicatesQuery(applicantName: string, subject: string) {
    return queryOptions({
        queryKey: ["appeals", "duplicates", applicantName, subject],
        queryFn: ({ signal }) => unwrap(api.POST("/api/v1/appeals/duplicate-searches", { signal, body: { applicantName, subject } })),
    });
}

/**
 * Finds people who may carry an appeal out.
 * @param term A part of the name.
 * @returns The query.
 */
export function appealPeopleQuery(term: string) {
    return queryOptions({
        queryKey: ["appeals", "people", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/appeals/people", { signal, params: { query: { term } } })),
    });
}

/**
 * Finds documents to link to an appeal, among those the person sees.
 * @param search A part of the name or of the number.
 * @param page The page, from 1.
 * @param pageSize How many rows it has.
 * @returns The query.
 */
export function linkableDocumentsQuery(search: string, page: number, pageSize: number) {
    return queryOptions({
        queryKey: ["appeals", "linkable-documents", search, page, pageSize],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/documents", {
                    signal,
                    params: { query: { Scope: "Accessible", Search: search, Page: page, PageSize: pageSize, Descending: false } },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * The figures of a period.
 * @param from The first day of registration (`yyyy-MM-dd`).
 * @param to The last one.
 * @returns The query.
 */
export function appealReportQuery(from: string, to: string) {
    return queryOptions({
        queryKey: appealKeys.report(from, to),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/appeals/report", { signal, params: { query: { from, to } } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * Saves the report of a period as a file.
 * @param from The first day of registration (`yyyy-MM-dd`).
 * @param to The last one.
 * @param format The format.
 * @returns How the export ended.
 */
export function exportAppealReport(from: string, to: string, format: ReportFormat): Promise<ExportOutcome> {
    return receiveExport(
        api.POST("/api/v1/appeals/report-exports", { body: { format, from, to }, headers: inBackground, parseAs: "blob" }),
        `appeals-report.${format.toLowerCase()}`,
    );
}

/**
 * Reads the appeals again after a change of one.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export function refreshAppeals(queryClient: QueryClient): Promise<void> {
    return queryClient.invalidateQueries({ queryKey: appealKeys.all });
}

/**
 * The changes of appeals. Each of an existing one carries the revision the person was shown: the server refuses when it has
 * changed since.
 */
export const appealsApi = {
    register: async (body: AppealRegistrationRequestDto) => (await unwrap(api.POST("/api/v1/appeals", { body }))).id,
    assign: (id: string, body: AppealAssignmentRequestDto) =>
        unwrap(api.PUT("/api/v1/appeals/{id}/assignment", { params: { path: { id } }, body })),
    extend: (id: string, body: AppealExtensionRequestDto) =>
        unwrap(api.POST("/api/v1/appeals/{id}/extension", { params: { path: { id } }, body })),
    shorten: (id: string, body: AppealShorteningRequestDto) =>
        unwrap(api.POST("/api/v1/appeals/{id}/shortening", { params: { path: { id } }, body })),
    planReturn: (id: string, body: AppealReturnPlanRequestDto) =>
        unwrap(api.PUT("/api/v1/appeals/{id}/return-plan", { params: { path: { id } }, body })),
    returnToApplicant: (id: string, body: AppealReturnRequestDto) =>
        unwrap(api.POST("/api/v1/appeals/{id}/return", { params: { path: { id } }, body })),
    setAside: (id: string, body: AppealSettingAsideRequestDto) =>
        unwrap(api.POST("/api/v1/appeals/{id}/set-aside", { params: { path: { id } }, body })),
    redirect: (id: string, body: AppealRedirectionRequestDto) =>
        unwrap(api.POST("/api/v1/appeals/{id}/redirection", { params: { path: { id } }, body })),
    linkAnswer: (id: string, documentId: string, revision: number) =>
        unwrap(api.PUT("/api/v1/appeals/{id}/answer", { params: { path: { id } }, body: { documentId, revision } })),
    unlinkAnswer: (id: string, revision: number) =>
        unwrap(api.DELETE("/api/v1/appeals/{id}/answer", { params: { path: { id }, query: { revision } } })),
    close: (id: string, body: AppealClosingRequestDto) =>
        unwrap(api.POST("/api/v1/appeals/{id}/closing", { params: { path: { id } }, body })),
    reopen: (id: string, reason: string, revision: number) =>
        unwrap(api.POST("/api/v1/appeals/{id}/reopening", { params: { path: { id } }, body: { reason, revision } })),
    erase: (id: string, revision: number) =>
        unwrap(api.POST("/api/v1/appeals/{id}/erasure", { params: { path: { id } }, body: { revision } })),
    linkFile: (id: string, documentId: string, revision: number) =>
        unwrap(api.POST("/api/v1/appeals/{id}/files", { params: { path: { id } }, body: { documentId, revision } })),
    unlinkFile: (id: string, documentId: string, revision: number) =>
        unwrap(api.DELETE("/api/v1/appeals/{id}/files/{documentId}", { params: { path: { id, documentId }, query: { revision } } })),
};
