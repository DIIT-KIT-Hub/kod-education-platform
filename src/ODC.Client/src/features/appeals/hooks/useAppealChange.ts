import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ApiError, describeError } from "@/shared/api/problem";
import { toast } from "@/shared/ui/Toast";
import { refreshAppeals } from "@/features/appeals/api/appealsApi";

/** How a change ended: saved, refused because the appeal has changed since it was shown, or failed. */
export type AppealChangeOutcome = "saved" | "stale" | "failed";

/**
 * Runs the changes of an appeal: reports how each ended and reads the appeals again after a saved one, and after one the
 * server refused because somebody else changed the appeal meanwhile.
 * @returns The function that runs a change.
 */
export function useAppealChange() {
    const { t } = useLingui();
    const queryClient = useQueryClient();

    /**
     * Runs a change.
     * @param call The request.
     * @param done What to say once it is saved.
     * @returns How it ended.
     */
    return async function run(call: () => Promise<unknown>, done: string): Promise<AppealChangeOutcome> {
        try {
            await call();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                await refreshAppeals(queryClient);
                return failure.code === "concurrency" ? "stale" : "failed";
            }

            return "failed";
        }

        toast(done);
        await refreshAppeals(queryClient);
        return "saved";
    };
}
