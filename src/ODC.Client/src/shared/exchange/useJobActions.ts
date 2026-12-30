import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { JobDto } from "@/shared/api/schema";
import { downloadFile } from "@/shared/lib/download";
import { toast } from "@/shared/ui/Toast";
import { jobFileUrl, jobKeys, jobProblemsUrl, jobsApi, rememberJob } from "./jobsApi";

/** What a job is doing for the person now. */
export type JobAction = "download" | "problems" | "confirm" | "cancel";

/**
 * The actions of a job with the one that runs: the others wait for it.
 * @param job The job.
 * @returns The running action and the actions.
 */
export function useJobActions(job: JobDto) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [running, setRunning] = useState<JobAction | null>(null);

    /**
     * Runs an action; a refusal is a toast, and the job is read again: it may have moved on meanwhile.
     * @param action The action.
     * @param work What it does.
     * @param failed The text of a failure the server did not explain.
     */
    async function run(action: JobAction, work: () => Promise<void>, failed: string): Promise<void> {
        setRunning(action);
        try {
            await work();
        } catch (failure) {
            toast(describeError(failure, failed), { tone: "error" });
            void queryClient.invalidateQueries({ queryKey: jobKeys.all });
        }

        setRunning(null);
    }

    /**
     * Saves a file of the job.
     * @param action Which file.
     * @param url Its address.
     * @param fallbackName The name to save under when the server gives none.
     * @returns Settles when it is over.
     */
    function save(action: JobAction, url: string, fallbackName: string): Promise<void> {
        return run(
            action,
            async () => {
                const name = await downloadFile(url, fallbackName);
                toast(t`Файл ${name} завантажено.`);
            },
            t`Не вдалося завантажити файл. Спробуйте ще раз.`,
        );
    }

    return {
        running,
        download: () => save("download", jobFileUrl(job.id), job.fileName ?? "export"),
        downloadProblems: () => save("problems", jobProblemsUrl(job.id), "import-errors.xlsx"),
        confirm: () =>
            run(
                "confirm",
                async () => {
                    rememberJob(queryClient, await jobsApi.confirm(job.id));
                    toast(t`Імпорт розпочато. Це може тривати кілька хвилин.`, { tone: "info" });
                },
                t`Не вдалося розпочати імпорт. Спробуйте ще раз.`,
            ),
        cancel: () =>
            run(
                "cancel",
                async () => {
                    await jobsApi.cancel(job.id);
                    await queryClient.invalidateQueries({ queryKey: jobKeys.all });
                    toast(job.direction === "Export" ? t`Експорт скасовано.` : t`Імпорт скасовано. Дані не змінено.`);
                },
                t`Не вдалося скасувати. Спробуйте ще раз.`,
            ),
    };
}
