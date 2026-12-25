import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/** How often the figures are read again while files wait to be read. */
const refreshEvery = 15_000;

/**
 * How many files of the documents the user manages can be searched by their text.
 */
export const searchIndexQuery = queryOptions({
    queryKey: ["documents", "search-index"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/search-index", { signal })),
    refetchInterval: (query) => (query.state.data && query.state.data.pending > 0 ? refreshEvery : false),
});

/**
 * Has the texts of the documents the user manages read anew.
 * @param queryClient The query cache.
 * @returns Settles once the figures are fresh.
 */
export async function rebuildSearchIndex(queryClient: QueryClient): Promise<void> {
    await unwrap(api.POST("/api/v1/documents/search-index/rebuild"));
    await queryClient.invalidateQueries({ queryKey: searchIndexQuery.queryKey });
}
