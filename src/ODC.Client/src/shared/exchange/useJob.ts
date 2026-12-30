import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect } from "react";
import { useLiveEvent } from "@/shared/realtime/live";
import { subjectOf } from "./jobs";
import { jobKeys, jobQuery, unseenJobsQuery } from "./jobsApi";

/**
 * Listens to the changes of the person's jobs: the server names the one that changed, and what the page shows of it is read
 * again. It is a hint; the queries look by themselves too.
 */
export function useJobChanges(): void {
    const queryClient = useQueryClient();
    useLiveEvent(
        "JobChanged",
        (id: string) => {
            void queryClient.invalidateQueries({ queryKey: jobKeys.details(id) });
            void queryClient.invalidateQueries({ queryKey: jobKeys.lists });
        },
        () => void queryClient.invalidateQueries({ queryKey: jobKeys.all }),
    );
}

/**
 * The number beside the page of the files in the menu, read again whenever a job changes.
 * @param enabled Whether the person has that page.
 * @returns How many exports and imports ended and were not seen yet.
 */
export function useUnseenJobs(enabled: boolean): number {
    const queryClient = useQueryClient();
    const { data } = useQuery({ ...unseenJobsQuery, enabled });
    const refresh = () => void queryClient.invalidateQueries({ queryKey: jobKeys.unseen });
    useLiveEvent("JobChanged", refresh, refresh);
    return enabled && data ? data.exports + data.imports : 0;
}

/**
 * A job as it is now, until it ends. Once its import is saved, the lists that show those data are read again.
 * @param id The job; null while there is none.
 * @returns The query.
 */
export function useJob(id: string | null) {
    const queryClient = useQueryClient();
    const query = useQuery({ ...jobQuery(id ?? ""), enabled: id !== null });
    useJobChanges();

    const applied = query.data?.report?.applied === true ? query.data.kind : null;
    useEffect(() => {
        if (applied !== null) {
            subjectOf(applied).stale?.forEach((key) => void queryClient.invalidateQueries({ queryKey: [key] }));
        }
    }, [applied, queryClient]);

    return query;
}
