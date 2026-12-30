import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";

/** The key of everything read about the templates. */
export const templatesKey = ["document-templates"] as const;

/** The longest name of a template (the server's DocumentTemplate.NameMaxLength). */
export const maxTemplateName = 150;

/** The largest file of a template: 5 MB (the server checks it again). */
export const maxTemplateBytes = 5 * 1024 * 1024;

/**
 * The templates an author may make a document from, with the places their files hold.
 * @param typeId The type of documents; without it the templates of every type an author may choose.
 * @returns The query.
 */
export function documentTemplatesQuery(typeId?: string) {
    return queryOptions({
        queryKey: [...templatesKey, "options", typeId ?? "every-type"],
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/document-templates", { signal, params: { query: typeId === undefined ? {} : { typeId } } })),
        staleTime: 60_000,
    });
}

/**
 * The templates of a type as its administrator sees them: the inactive ones and those with unknown places too.
 * @param typeId The type.
 * @returns The query.
 */
export function managedTemplatesQuery(typeId: string) {
    return queryOptions({
        queryKey: [...templatesKey, "managed", typeId],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-templates/all", { signal, params: { query: { typeId } } })),
    });
}

/**
 * The places a template of a type may hold.
 * @param typeId The type.
 * @returns The query.
 */
export function templateFieldsQuery(typeId: string) {
    return queryOptions({
        queryKey: [...templatesKey, "fields", typeId],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-templates/fields", { signal, params: { query: { typeId } } })),
    });
}

/**
 * Reads the templates again after a change of one.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export function refreshDocumentTemplates(queryClient: QueryClient): Promise<void> {
    return queryClient.invalidateQueries({ queryKey: templatesKey });
}

/**
 * The address the file of a template is downloaded from.
 * @param id The template.
 * @returns The address.
 */
export function templateFileUrl(id: string): string {
    return apiUrl(`/api/v1/document-templates/${id}/file`);
}

/**
 * The changes of the templates.
 */
export const documentTemplatesApi = {
    create: (typeId: string, name: string, file: File) =>
        unwrap(api.POST("/api/v1/document-templates", { body: { typeId, name, file }, bodySerializer: toFormData })),
    update: (id: string, name: string, isActive: boolean, file: File | null) =>
        unwrap(
            api.PUT("/api/v1/document-templates/{id}", {
                params: { path: { id } },
                body: { name, isActive, file: file ?? undefined },
                bodySerializer: toFormData,
            }),
        ),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/document-templates/{id}", { params: { path: { id } } })),
};
