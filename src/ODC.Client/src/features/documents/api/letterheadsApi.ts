import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { LetterheadRequestDto, UpdateLetterheadRequestDto } from "@/shared/api/schema";

/**
 * The letterheads of the organization in the order of their names, the inactive ones too: a type of documents keeps its own.
 * They are read again with the types, whose names they show.
 */
export const letterheadsQuery = queryOptions({
    queryKey: ["document-types", "letterheads"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/letterheads", { signal })),
});

/**
 * Reads the letterheads again after a change of one.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export function refreshLetterheads(queryClient: QueryClient): Promise<void> {
    return queryClient.invalidateQueries({ queryKey: letterheadsQuery.queryKey });
}

/**
 * The changes of the letterheads and the sample of one as it is typed, which saves nothing.
 */
export const letterheadsApi = {
    create: (body: LetterheadRequestDto) => unwrap(api.POST("/api/v1/letterheads", { body })),
    update: (id: string, body: UpdateLetterheadRequestDto) =>
        unwrap(api.PUT("/api/v1/letterheads/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/letterheads/{id}", { params: { path: { id } } })),
    preview: (body: LetterheadRequestDto) => unwrap(api.POST("/api/v1/letterheads/preview", { body, parseAs: "blob" })),
};
