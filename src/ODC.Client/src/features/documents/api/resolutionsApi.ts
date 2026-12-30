import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type {
    ReportFormat,
    ResolutionListScope,
    ResolutionListState,
    ResolutionPersonDto,
    ResolutionReportRequestDto,
    ResolutionRequestDto,
} from "@/shared/api/schema";
import { inBackground, receiveExport, type ExportOutcome } from "@/shared/exchange/jobsApi";
import type { GridView } from "@/shared/lib/gridView";

/** The longest text of a resolution (matches Resolution.TextMaxLength). */
export const maxTextLength = 2000;

/** The longest reason of a change (matches Resolution.ReasonMaxLength). */
export const maxReasonLength = 500;

/** The longest report (matches ResolutionAssignee.ReportMaxLength). */
export const maxReportLength = 4000;

/** The most people in a resolution (matches Resolution.MaxAssignees). */
export const maxAssignees = 20;

/** The most documents a report names (matches ResolutionAnswer.MaxPerReport). */
export const maxAnswers = 10;

/** How far ahead a last day may be, in days (matches DeadlineRules.MaxDays). */
export const maxDaysAhead = 365;

/** The most working days a deadline may be given in (matches Resolution.MaxWorkingDays). */
export const maxWorkingDays = 250;

/** The new last day of a resolution: a day, or a number of working days from today. */
export type NewDue = { readonly day: string } | { readonly day: null; readonly workingDays: number };

/** The periods of the control board in days (the server takes no other). */
export const controlPeriods = [30, 90, 365] as const;

/** A period of the control board. */
export type ControlPeriod = (typeof controlPeriods)[number];

/**
 * The filters of the lists of resolutions.
 */
export interface ResolutionFilters {
    /** Whose resolutions. */
    readonly scope: ResolutionListScope;
    /** Where they stand; undefined for all. */
    readonly state?: ResolutionListState | undefined;
    /** A part of the text, or of the document's title or number. */
    readonly search?: string | undefined;
}

/**
 * The resolutions of a document the user sees. The keys here begin like every other key of the documents, so a change of one
 * and a notification about it read them again.
 * @param documentId The document.
 * @returns The query.
 */
export function documentResolutionsQuery(documentId: string) {
    return queryOptions({
        queryKey: ["documents", "resolutions", "of", documentId],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/resolutions", { signal, params: { path: { id: documentId } } })),
    });
}

/**
 * A page of resolutions.
 * @param filters The filters.
 * @param view The page, its size and the order.
 * @returns The query.
 */
export function resolutionListQuery(filters: ResolutionFilters, { page, pageSize, sortBy, descending }: GridView) {
    return queryOptions({
        queryKey: ["documents", "resolutions", "list", filters, page, pageSize, sortBy, descending] as const,
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/resolutions", {
                    signal,
                    params: {
                        query: {
                            Scope: filters.scope,
                            State: filters.state,
                            Search: filters.search,
                            Page: page,
                            PageSize: pageSize,
                            ...(sortBy === null ? {} : { SortBy: sortBy, Descending: descending }),
                        },
                    },
                }),
            ),
        // The rows of another section would stand under the wrong heading.
        placeholderData: (previous, query) => (query?.queryKey[3].scope === filters.scope ? previous : undefined),
    });
}

/**
 * How the controlled resolutions are carried out: the figures, the units and the people.
 * @param days The period of the finished ones.
 * @returns The query.
 */
export function controlBoardQuery(days: ControlPeriod) {
    return queryOptions({
        queryKey: ["documents", "resolutions", "control", days],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/resolutions/control", { signal, params: { query: { days } } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * What was taken off control in a period: who did it, when and why.
 * @param days The period.
 * @param view The page, its size and the order.
 * @returns The query.
 */
export function controlRemovalsQuery(days: ControlPeriod, { page, pageSize, sortBy, descending }: GridView) {
    return queryOptions({
        queryKey: ["documents", "resolutions", "control-removals", days, page, pageSize, sortBy, descending],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/resolutions/control/removals", {
                    signal,
                    params: {
                        query: {
                            Days: days,
                            Page: page,
                            PageSize: pageSize,
                            ...(sortBy === null ? {} : { SortBy: sortBy, Descending: descending }),
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * The day a number of working days from today ends on, by the calendar of the organization.
 * @param workingDays The number; undefined asks nothing.
 * @returns The query.
 */
export function resolutionDueDayQuery(workingDays: number | undefined) {
    return queryOptions({
        queryKey: ["resolution-due-day", workingDays],
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/resolutions/due-day", { signal, params: { query: { workingDays: workingDays ?? 1 } } })),
        enabled: workingDays !== undefined,
        staleTime: 60_000,
    });
}

/**
 * A signature of the author with the statement it stands under.
 * @param id The resolution.
 * @param signatureId The signature.
 * @returns The query.
 */
export function resolutionSignatureQuery(id: string, signatureId: string) {
    return queryOptions({
        queryKey: ["documents", "resolutions", "signature", id, signatureId],
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/resolutions/{id}/signatures/{signatureId}", { signal, params: { path: { id, signatureId } } })),
    });
}

/**
 * The address of the file of a signature.
 * @param id The resolution.
 * @param signatureId The signature.
 * @returns The address.
 */
export function resolutionSignatureUrl(id: string, signatureId: string): string {
    return apiUrl(`/api/v1/resolutions/${id}/signatures/${signatureId}/file`);
}

/**
 * Finds people a resolution may be given to.
 * @param term A part of the name or e-mail (at least two characters).
 * @returns The query.
 */
export function resolutionPeopleQuery(term: string) {
    return queryOptions({
        queryKey: ["resolution-people", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/resolutions/people", { signal, params: { query: { term } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * Exports a list of resolutions (every page of it) to a file and saves it.
 * @param filters The filters.
 * @param format The format.
 * @returns How the export ended.
 */
export function exportResolutions(filters: ResolutionFilters, format: ReportFormat): Promise<ExportOutcome> {
    return receiveExport(
        api.POST("/api/v1/resolutions/exports", {
            body: { format, scope: filters.scope, state: filters.state, search: filters.search },
            headers: inBackground,
            parseAs: "blob",
        }),
        `resolutions.${format.toLowerCase()}`,
    );
}

/**
 * The changes of resolutions. Each of an existing one carries the revision the person was shown: the server refuses when it
 * has changed since.
 */
export const resolutionsApi = {
    create: (documentId: string, body: ResolutionRequestDto) =>
        unwrap(api.POST("/api/v1/documents/{id}/resolutions", { params: { path: { id: documentId } }, body })),
    delegate: (id: string, body: ResolutionRequestDto) =>
        unwrap(api.POST("/api/v1/resolutions/{id}/delegations", { params: { path: { id } }, body })),
    report: (id: string, body: ResolutionReportRequestDto) =>
        unwrap(api.POST("/api/v1/resolutions/{id}/reports", { params: { path: { id } }, body })),
    accept: (id: string, userId: string, revision: number) =>
        unwrap(api.POST("/api/v1/resolutions/{id}/reports/{userId}/acceptance", { params: { path: { id, userId } }, body: { revision } })),
    returnReport: (id: string, userId: string, reason: string, revision: number) =>
        unwrap(
            api.POST("/api/v1/resolutions/{id}/reports/{userId}/return", { params: { path: { id, userId } }, body: { reason, revision } }),
        ),
    cancel: (id: string, reason: string | null, revision: number) =>
        unwrap(api.POST("/api/v1/resolutions/{id}/cancellation", { params: { path: { id } }, body: { reason, revision } })),
    moveDue: (id: string, due: NewDue, reason: string, revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/due", { params: { path: { id } }, body: { ...due, reason, revision } })),
    takeUnderControl: (id: string, revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/control", { params: { path: { id } }, body: { isControlled: true, revision } })),
    takeOffControl: (id: string, reason: string, revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/control", { params: { path: { id } }, body: { isControlled: false, reason, revision } })),
    /** Asks for the statement the author signs. */
    statement: (id: string, revision: number) =>
        unwrap(api.POST("/api/v1/resolutions/{id}/statement", { params: { path: { id } }, body: { revision } })),
    /** Sends the signed statement. */
    sign: (id: string, token: string, signature: string) =>
        unwrap(api.POST("/api/v1/resolutions/{id}/signature", { params: { path: { id } }, body: { token, signature } })),
    setAssignees: (id: string, assignees: ResolutionPersonDto[], revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/assignees", { params: { path: { id } }, body: { assignees, revision } })),
};
