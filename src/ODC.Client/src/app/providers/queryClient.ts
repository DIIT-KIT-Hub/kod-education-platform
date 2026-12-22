import { QueryClient } from "@tanstack/react-query";
import { createQueryCache } from "@/shared/api/loadErrors";
import { retryLoad, retryPause } from "@/shared/api/retry";

/**
 * The cache of server data. Answers the server gave on purpose (4xx) are not retried, but for a limit of requests that has
 * room again soon; the server's `Retry-After` is kept (`retryLoad`, `retryPause`). A load that still fails is
 * reported as a toast (`createQueryCache`).
 */
export const queryClient = new QueryClient({
    queryCache: createQueryCache(),
    defaultOptions: {
        queries: {
            staleTime: 30_000,
            retry: retryLoad,
            retryDelay: retryPause,
        },
    },
});
