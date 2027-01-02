import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { DocumentFieldInputDto, DocumentTypeOptionDto, ImportReportDto } from "@/shared/api/schema";
import { fieldProblem, fieldsToSend } from "@/features/documents/lib/documentFields";
import { filesOf, importFieldsOf, type ImportItem } from "@/features/documents/lib/importFiles";

/**
 * How a document signed elsewhere came into the cabinet, with the verdicts on its signatures. The key begins like every
 * other key of the documents, so a change of the document reads it again.
 * @param id The document or its annex.
 * @returns The query.
 */
export function documentImportQuery(id: string) {
    return queryOptions({
        queryKey: ["documents", "import", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/import", { signal, params: { path: { id } } })),
    });
}

/**
 * The address the received file of an imported document is downloaded from.
 * @param id The document.
 * @returns The address.
 */
export function importedFileUrl(id: string): string {
    return apiUrl(`/api/v1/documents/${id}/import/file`);
}

/**
 * The address of the PDF report about an imported document by the trusted lists of the EU.
 * @param id The document.
 * @returns The address.
 */
export function europeanPdfReportUrl(id: string): string {
    return apiUrl(`/api/v1/documents/${id}/import/european-reports/pdf`);
}

/**
 * The address of the ETSI validation report (XML) about an imported document by the trusted lists of the EU.
 * @param id The document.
 * @returns The address.
 */
export function europeanEtsiReportUrl(id: string): string {
    return apiUrl(`/api/v1/documents/${id}/import/european-reports/etsi`);
}

/**
 * What an import registers its documents with.
 */
export interface ImportTarget {
    /** The unit. */
    readonly unitId: string;
    /** The type of the documents that name none of their own; an empty string for "Other". */
    readonly typeId: string;
    /** The types of the organization: they tell which own fields each document has. */
    readonly types: readonly DocumentTypeOptionDto[];
}

/**
 * The values of a document's own fields. A check leaves out what is not right yet, since the server would refuse all the
 * files over it; what is imported is sent whole.
 * @param item The document.
 * @param target What the import registers its documents with.
 * @param commit Whether the documents are created.
 * @returns The values to send.
 */
function fieldsOf(item: ImportItem, target: ImportTarget, commit: boolean): DocumentFieldInputDto[] {
    const fields = importFieldsOf(item.typeId, target.typeId, target.types);
    return fieldsToSend(commit ? fields : fields.filter((field) => fieldProblem(field, item.fields) === null), item.fields);
}

/**
 * Sends the files of an import.
 * @param items The documents; the report answers them in this order.
 * @param target What they are registered with.
 * @param commit Whether the documents are created; otherwise the files are only checked and nothing is stored.
 * @returns The report.
 */
function send(items: readonly ImportItem[], target: ImportTarget, commit: boolean): Promise<ImportReportDto> {
    const files = filesOf(items);
    return unwrap(
        api.POST("/api/v1/document-imports", {
            body: {
                commit,
                organizationUnitId: target.unitId,
                typeId: target.typeId || undefined,
                items: items.map((item) => ({
                    file: files.indexOf(item.signed),
                    original: item.original ? files.indexOf(item.original) : undefined,
                    title: item.title.trim() || undefined,
                    typeId: item.typeId || undefined,
                    documentDate: item.documentDate || undefined,
                    fields: fieldsOf(item, target, commit),
                    tags: [...item.tags],
                    counterpartyIds: item.counterparties.map((counterparty) => counterparty.id),
                })),
                files,
            },
            bodySerializer: toFormData,
        }),
    );
}

/**
 * The import of documents signed elsewhere.
 */
export const documentImportApi = {
    check: (items: readonly ImportItem[], target: ImportTarget) => send(items, target, false),
    create: (items: readonly ImportItem[], target: ImportTarget) => send(items, target, true),
    recheck: (id: string) => unwrap(api.POST("/api/v1/documents/{id}/import/checks", { params: { path: { id } } })),
};
