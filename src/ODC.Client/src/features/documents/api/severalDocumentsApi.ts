import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { maxSelected } from "@/features/documents/lib/selection";

/**
 * The cards of the documents reviewed before they are signed together. Kept apart from the other document queries: what
 * the person reviewed must not change under their eyes, so nothing but {@link reviewedKeys} reads them again, and they
 * are forgotten with the window.
 */
export const reviewedKeys = {
    all: ["documents-to-sign"] as const,
};

/**
 * The card of a document in the review; its failure is told in its row.
 * @param id The document.
 * @returns The query.
 */
export function reviewedDocumentQuery(id: string) {
    return queryOptions({
        queryKey: [...reviewedKeys.all, id] as const,
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}", { signal, params: { path: { id } } })),
        staleTime: Infinity,
        gcTime: 0,
        meta: { loadErrors: "quiet" },
    });
}

/**
 * A document chosen to be signed, with the number of its annexes, which are signed with it.
 */
export type ChosenDocument = Pick<DocumentListItemDto, "id" | "title" | "registrationNumber" | "annexCount">;

/**
 * A document on the list of the signing window.
 */
export interface DocumentOnList extends Pick<DocumentListItemDto, "id" | "title" | "registrationNumber"> {
    /** The document it was chosen with: itself, or the main document of an annex. */
    readonly chosenId: string;
}

/**
 * The chosen documents one window signs: a document always comes with all its annexes, so one that would pass
 * {@link maxSelected} together with them waits for the next time.
 * @param chosen The chosen documents.
 * @returns The documents that fit, in their order; a document alone always does.
 */
export function fittingDocuments(chosen: readonly ChosenDocument[]): readonly ChosenDocument[] {
    let count = 0;
    return chosen.filter((item) => {
        if (count + 1 + item.annexCount > maxSelected) {
            return false;
        }

        count += 1 + item.annexCount;
        return true;
    });
}

/**
 * The documents to sign with their annexes. Of a document with annexes only what still waits for the person's signature is
 * listed: some of it may be signed already. Read once per window: what is signed must not change under their eyes.
 * @param chosen The chosen documents.
 * @returns The query.
 */
export function signingListQuery(chosen: readonly ChosenDocument[], seal = false) {
    return queryOptions({
        queryKey: ["documents-with-annexes", seal, chosen.map((item) => item.id)] as const,
        queryFn: async ({ signal }): Promise<readonly DocumentOnList[]> => {
            const groups = await Promise.all(
                chosen.map(async ({ id, title, registrationNumber, annexCount }): Promise<readonly DocumentOnList[]> => {
                    const main = { id, title, registrationNumber, chosenId: id };
                    if (annexCount === 0) {
                        return [main];
                    }

                    const [card, annexes] = await Promise.all([
                        unwrap(api.GET("/api/v1/documents/{id}", { signal, params: { path: { id } } })),
                        unwrap(api.GET("/api/v1/documents/{id}/annexes", { signal, params: { path: { id } } })),
                    ]);
                    const waiting = annexes
                        .filter((annex) => (seal ? annex.canSeal : annex.canSign))
                        .map((annex) => ({
                            id: annex.id,
                            title: annex.title,
                            registrationNumber: annex.registrationNumber,
                            chosenId: id,
                        }));
                    return (seal ? card.actions.canSeal : card.actions.canSign) ? [main, ...waiting] : waiting;
                }),
            );
            return groups.flat();
        },
        staleTime: Infinity,
        gcTime: 0,
        meta: { loadErrors: "quiet" },
    });
}
