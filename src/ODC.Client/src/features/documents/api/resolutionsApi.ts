import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type {
    RegisterFormat,
    ResolutionListScope,
    ResolutionListState,
    ResolutionPersonDto,
    ResolutionReportRequestDto,
    ResolutionRequestDto,
} from "@/shared/api/schema";
import { downloadAnswer } from "@/shared/lib/download";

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
 * @param page The page.
 * @param pageSize The size of a page.
 * @returns The query.
 */
export function resolutionListQuery(filters: ResolutionFilters, page: number, pageSize: number) {
    return queryOptions({
        queryKey: ["documents", "resolutions", "list", filters, page, pageSize] as const,
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/resolutions", {
                    signal,
                    params: {
                        query: { Scope: filters.scope, State: filters.state, Search: filters.search, Page: page, PageSize: pageSize },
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
 * @returns The name the file was saved under.
 */
export function exportResolutions(filters: ResolutionFilters, format: RegisterFormat): Promise<string> {
    return downloadAnswer(
        api.POST("/api/v1/resolutions/exports", {
            body: { format, scope: filters.scope, state: filters.state, search: filters.search },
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
    moveDue: (id: string, day: string, reason: string, revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/due", { params: { path: { id } }, body: { day, reason, revision } })),
    setControl: (id: string, isControlled: boolean, revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/control", { params: { path: { id } }, body: { isControlled, revision } })),
    setAssignees: (id: string, assignees: ResolutionPersonDto[], revision: number) =>
        unwrap(api.PUT("/api/v1/resolutions/{id}/assignees", { params: { path: { id } }, body: { assignees, revision } })),
};
