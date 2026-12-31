import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { orders } from "@/shared/api/requestKey";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { JobDirection, JobDto } from "@/shared/api/schema";
import { isUnderWay } from "./jobs";

/** What a file can be imported into. */
export type ImportKind = "people.users" | "documents.counterparties";

/**
 * A page of the person's jobs.
 */
export interface JobPageRequest {
    /** The exports or the imports. */
    readonly direction: JobDirection;
    /** The page, from 1. */
    readonly page: number;
    /** How many rows it has. */
    readonly pageSize: number;
}

/** The first pause between two looks at a job, in milliseconds; it grows by as much with every look. */
const firstPause = 2_000;

/** The longest pause between two looks at a job. */
const longestPause = 10_000;

/**
 * The keys of the jobs' queries.
 */
export const jobKeys = {
    all: ["jobs"] as const,
    lists: ["jobs", "list"] as const,
    list: (request: JobPageRequest) => ["jobs", "list", request] as const,
    details: (id: string) => ["jobs", "details", id] as const,
    unseen: ["jobs", "unseen"] as const,
};

/**
 * The pause before the next look: a short job shows its end at once, a long one is asked about less and less.
 * @param looks How many times the server answered already.
 * @returns The pause in milliseconds.
 */
export function pauseAfter(looks: number): number {
    return Math.min(longestPause, firstPause * Math.max(1, looks));
}

/**
 * A page of the person's exports or imports, the newest first; looked at again while one of them is under way.
 * @param request Which of them and the page.
 * @returns The query.
 */
export function jobsQuery(request: JobPageRequest) {
    return queryOptions({
        queryKey: jobKeys.list(request),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/jobs", {
                    signal,
                    params: { query: { Direction: request.direction, Page: request.page, PageSize: request.pageSize } },
                }),
            ),
        // The former page stands while the next one loads, never the exports in the place of the imports.
        placeholderData: (previous, query) => (query?.queryKey[2].direction === request.direction ? previous : undefined),
        refetchInterval: (query) => (query.state.data?.items.some(isUnderWay) ? pauseAfter(query.state.dataUpdateCount) : false),
    });
}

/**
 * A job of the person, looked at again while it is under way. One that does not exist is the page's own state, not a
 * toast.
 * @param id The job.
 * @returns The query.
 */
export function jobQuery(id: string) {
    return queryOptions({
        queryKey: jobKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/jobs/{id}", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
        refetchInterval: (query) => (query.state.data && isUnderWay(query.state.data) ? pauseAfter(query.state.dataUpdateCount) : false),
    });
}

/**
 * How many exports and imports of the person ended and were not seen on their page yet: the number beside it in the menu.
 * It is only a hint, so a failure to read it is told nobody.
 */
export const unseenJobsQuery = queryOptions({
    queryKey: jobKeys.unseen,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/jobs/unseen", { signal })),
    meta: { loadErrors: "quiet" },
    refetchOnWindowFocus: true,
});

/**
 * Keeps what the server answered about a job and reads the lists again.
 * @param queryClient The query cache.
 * @param job The job.
 */
export function rememberJob(queryClient: QueryClient, job: JobDto): void {
    queryClient.setQueryData(jobKeys.details(job.id), job);
    void queryClient.invalidateQueries({ queryKey: jobKeys.lists });
}

/**
 * The changes of the jobs.
 */
export const jobsApi = {
    startImport: (kind: ImportKind, file: File): Promise<JobDto> =>
        unwrap(
            api.POST("/api/v1/imports/{kind}", { headers: orders, params: { path: { kind } }, body: { file }, bodySerializer: toFormData }),
        ),
    confirm: (id: string): Promise<JobDto> => unwrap(api.POST("/api/v1/jobs/{id}/confirmation", { params: { path: { id } } })),
    cancel: (id: string) => unwrap(api.DELETE("/api/v1/jobs/{id}", { params: { path: { id } } })),
    markSeen: (ids: readonly string[]) => unwrap(api.POST("/api/v1/jobs/seen", { body: { ids: [...ids] } })),
};

/**
 * The address of the file an export made.
 * @param id The job.
 * @returns The address.
 */
export function jobFileUrl(id: string): string {
    return apiUrl(`/api/v1/jobs/${id}/file`);
}

/**
 * The address of the workbook with what must be corrected in an imported file.
 * @param id The job.
 * @returns The address.
 */
export function jobProblemsUrl(id: string): string {
    return apiUrl(`/api/v1/jobs/${id}/problems.xlsx`);
}
