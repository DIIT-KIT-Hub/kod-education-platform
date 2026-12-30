import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { JobDto } from "@/shared/api/schema";
import { toast } from "@/shared/ui/Toast";
import { rememberJob } from "./jobsApi";

/**
 * Orders files of the cabinet. The background service makes every one of them, and it is taken on the page of the files
 * alone: nothing is saved by itself, the number in the menu tells when a file is ready.
 * @returns Whether an order is being sent, and the way to send one.
 */
export function useFileOrder() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);

    /**
     * Orders a file and tells where it will be.
     * @param ask Sends the order; the server answers with the job that makes the file.
     */
    async function order(ask: () => Promise<JobDto>): Promise<void> {
        setBusy(true);
        try {
            rememberJob(queryClient, await ask());
            toast(t`Файл готується. Завантажити його можна буде у «Файли та імпорт».`, {
                tone: "info",
                action: { label: t`Показати`, run: () => void navigate("/exchange") },
            });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося замовити файл. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return { busy, order };
}
