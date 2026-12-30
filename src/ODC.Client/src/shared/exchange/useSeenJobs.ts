import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import type { JobDto } from "@/shared/api/schema";
import { jobKeys, jobsApi } from "./jobsApi";

/** Nothing new was shown yet. */
const nothing: ReadonlySet<string> = new Set();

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
            jobsApi.markSeen(unseen.split(",")).then(
                () => void queryClient.invalidateQueries({ queryKey: jobKeys.unseen }),
                () => undefined,
            );
        }
    }, [unseen, queryClient]);

    return shown;
}
