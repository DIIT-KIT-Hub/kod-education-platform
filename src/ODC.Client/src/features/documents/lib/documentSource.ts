import type { DocumentEditModelDto, DocumentTemplateOptionDto } from "@/shared/api/schema";

/**
 * Where the file of a document comes from: the author uploads it, or the cabinet makes it from a template of the type or
 * of a text written in the editor.
 */
export type SourceKind = "file" | "template" | "text";

/**
 * The source as the form holds it: what was entered for another kind stays while the author tries them.
 */
export interface DocumentSource {
    /** The chosen kind. */
    readonly kind: SourceKind;
    /** The chosen template, or an empty string. */
    readonly templateId: string;
    /** The text as HTML of the editor, or an empty string. */
    readonly bodyHtml: string;
}

/**
 * The source a form starts with.
 * @param existing The document being changed, or null for a new one.
 * @returns The source.
 */
export function sourceOf(existing: Pick<DocumentEditModelDto, "templateId" | "bodyHtml"> | null): DocumentSource {
    const templateId = existing?.templateId ?? "";
    const bodyHtml = existing?.bodyHtml ?? "";
    return { kind: templateId ? "template" : bodyHtml ? "text" : "file", templateId, bodyHtml };
}

/**
 * The source with what was typed in the editor and not told to the form yet.
 * @param source The source as the form holds it.
 * @param text The editor, or null while there is none.
 * @returns The source as it is on the screen.
 */
export function withUntold(source: DocumentSource, text: { readonly untold: () => string | null } | null): DocumentSource {
    const bodyHtml = text?.untold() ?? null;
    return bodyHtml === null ? source : { ...source, bodyHtml };
}

/**
 * Whether two sources would make the same file: what was entered for a kind that is not chosen does not count.
 * @param one A source.
 * @param other Another one.
 * @returns True when nothing that counts differs.
 */
export function sameSource(one: DocumentSource, other: DocumentSource): boolean {
    return (
        one.kind === other.kind &&
        (one.kind !== "template" || one.templateId === other.templateId) &&
        (one.kind !== "text" || one.bodyHtml === other.bodyHtml)
    );
}

/**
 * What a request carries of a source.
 * @param source The source.
 * @returns The template or the text; neither for an uploaded file.
 */
export function sourceToSend(source: DocumentSource): { readonly templateId: string | null; readonly bodyHtml: string | null } {
    return {
        templateId: source.kind === "template" ? source.templateId : null,
        bodyHtml: source.kind === "text" ? source.bodyHtml : null,
    };
}

/**
 * The templates on offer for the chosen type. The one a document was made from stays on offer to it although it is offered
 * no more.
 * @param templates The active templates of the type.
 * @param typeId The chosen type.
 * @param existing The document being changed, or null.
 * @param currentName What to call the template of the document when its name is not known here.
 * @returns The options.
 */
export function templateOptions(
    templates: readonly DocumentTemplateOptionDto[],
    typeId: string,
    existing: Pick<DocumentEditModelDto, "templateId" | "type"> | null,
    currentName: string,
): { readonly value: string; readonly label: string }[] {
    const options = templates.map(({ id, name }) => ({ value: id, label: name }));
    const current = existing?.type.id === typeId ? existing.templateId : null;
    return current && !options.some((option) => option.value === current) ? [{ value: current, label: currentName }, ...options] : options;
}
