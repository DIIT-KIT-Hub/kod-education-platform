import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ApiError, describeError } from "@/shared/api/problem";
import { toast } from "@/shared/ui/Toast";
import { refreshDocuments } from "@/features/documents/api/documentsApi";

/** How a change ended: saved, refused because the resolution has changed since it was shown, or failed. */
export type ChangeOutcome = "saved" | "stale" | "failed";

/**
 * Runs the changes of resolutions: reports how each ended and reads the resolutions again after a saved one, and after one
 * the server refused because somebody else changed the resolution meanwhile.
 * @returns The function that runs a change.
 */
export function useResolutionChange() {
    const { t } = useLingui();
    const queryClient = useQueryClient();

    /**
     * Runs a change.
     * @param call The request.
     * @param done What to say once it is saved.
     * @returns How it ended.
     */
    return async function run(call: () => Promise<unknown>, done: string): Promise<ChangeOutcome> {
        try {
            await call();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                await refreshDocuments(queryClient);
                return failure.code === "concurrency" ? "stale" : "failed";
            }

            return "failed";
        }

        toast(done);
        await refreshDocuments(queryClient);
        return "saved";
    };
}
