import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ApiError, describeError } from "@/shared/api/problem";
import { toast } from "@/shared/ui/Toast";
import { refreshDeals } from "@/features/deals/api/dealsApi";

/**
 * Runs the changes of a deal: tells how each ended and reads the deals again after a saved one, and after one the server
 * refused because the deal is not as it was shown.
 * @returns The function that runs a change: what the server answered in `value`, or null when it was not saved.
 */
export function useDealChange() {
    const { t } = useLingui();
    const queryClient = useQueryClient();

    /**
     * Runs a change.
     * @param call The request.
     * @param done What to say once it is saved; nothing when the caller says it.
     * @returns The answer, or null when the change was refused or failed.
     */
    return async function run<T>(call: () => Promise<T>, done?: string): Promise<{ readonly value: T } | null> {
        let value: T;
        try {
            value = await call();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                await refreshDeals(queryClient);
            }

            return null;
        }

        if (done) {
            toast(done);
        }

        await refreshDeals(queryClient);
        return { value };
    };
}
