import { useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import type { JobDto, PagedResultOfJobDto } from "@/shared/api/schema";
import { jobKeys, jobsApi } from "./jobsApi";

/** Nothing new was shown yet. */
const nothing: ReadonlySet<string> = new Set();

/**
 * Takes the mark of new jobs off what is kept of the lists: a page opened again shows that first (review R11-F05).
 * @param queryClient The query cache.
 * @param ids The jobs that were seen.
 */
function forgetNew(queryClient: QueryClient, ids: ReadonlySet<string>): void {
    const seen = (job: JobDto): JobDto => (ids.has(job.id) && job.isNew ? { ...job, isNew: false } : job);
    queryClient.setQueriesData<PagedResultOfJobDto>(
        { queryKey: jobKeys.lists },
        (page) => page && { ...page, items: page.items.map(seen) },
    );
    ids.forEach((id) => queryClient.setQueryData<JobDto>(jobKeys.details(id), (job) => job && seen(job)));
}

/**
 * Tells the server which ended jobs the page shows, so that they leave the number in the menu, and remembers for this visit
 * which of them were new.
 * @param jobs The jobs in sight.
 * @returns The jobs that were new when the page showed them.
 */
export function useSeenJobs(jobs: readonly JobDto[]): ReadonlySet<string> {
    const queryClient = useQueryClient();
    const [shown, setShown] = useState(nothing);
    const found = jobs.filter((job) => job.isNew).map((job) => job.id);
    if (found.some((id) => !shown.has(id))) {
        setShown(new Set([...shown, ...found]));
    }

    const unseen = found.join(",");
    useEffect(() => {
        if (unseen !== "") {
            // A mark that did not reach the server only leaves the number in the menu until the next visit.
            const ids = new Set(unseen.split(","));
            jobsApi.markSeen([...ids]).then(
                () => {
                    forgetNew(queryClient, ids);
                    void queryClient.invalidateQueries({ queryKey: jobKeys.unseen });
                },
                () => undefined,
            );
        }
    }, [unseen, queryClient]);

    return shown;
}
