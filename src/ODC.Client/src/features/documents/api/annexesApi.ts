import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type { DocumentFieldInputDto } from "@/shared/api/schema";

/** How many annexes a document may have (matches Document.MaxAnnexes). */
export const maxAnnexes = 20;

/** The longest title of an annex (matches Document.TitleMaxLength). */
export const maxAnnexTitle = 300;

/**
 * The annexes of a document in their order. The key begins like every other key of the documents, so a change of one reads
 * them again too.
 * @param documentId The main document.
 * @returns The query.
 */
export function annexesQuery(documentId: string) {
    return queryOptions({
        queryKey: ["documents", "annexes", documentId] as const,
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/annexes", { signal, params: { path: { id: documentId } } })),
    });
}

/**
 * The fields of a changed annex.
 */
export interface AnnexForm {
    /** The revision of the annex the form was opened with: the server refuses an earlier one than it has now. */
    readonly revision: number;
    /** The title. */
    readonly title: string;
    /** The description, sent back as it was: the annex loses one that is left out. */
    readonly description: string | null;
    /** The type. */
    readonly typeId: string;
    /** The values of the type's own fields. */
    readonly fields: readonly DocumentFieldInputDto[];
    /** A new file, or null to keep the one there is. */
    readonly file: File | null;
}

/**
 * The changes of a document's annexes.
 */
export const annexesApi = {
    add: async (documentId: string, title: string, file: File): Promise<string> =>
        (
            await unwrap(
                api.POST("/api/v1/documents/{id}/annexes", {
                    params: { path: { id: documentId } },
                    body: { title, fields: [], file },
                    bodySerializer: toFormData,
                }),
            )
        ).id,
    update: (documentId: string, annexId: string, form: AnnexForm) =>
        unwrap(
            api.PUT("/api/v1/documents/{id}/annexes/{annexId}", {
                params: { path: { id: documentId, annexId } },
                body: {
                    revision: form.revision,
                    title: form.title,
                    description: form.description,
                    typeId: form.typeId,
                    fields: form.fields.map(({ key, value }) => ({ key, value })),
                    file: form.file ?? undefined,
                },
                bodySerializer: toFormData,
            }),
        ),
    reorder: (documentId: string, annexIds: readonly string[]) =>
        unwrap(
            api.PUT("/api/v1/documents/{id}/annexes/order", {
                params: { path: { id: documentId } },
                body: { annexIds: [...annexIds] },
            }),
        ),
    remove: (documentId: string, annexId: string) =>
        unwrap(api.DELETE("/api/v1/documents/{id}/annexes/{annexId}", { params: { path: { id: documentId, annexId } } })),
};
