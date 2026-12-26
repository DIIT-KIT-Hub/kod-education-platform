import type { CounterpartyRefDto, DocumentFieldDefinitionDto, DocumentTypeOptionDto } from "@/shared/api/schema";
import { titleOfFile } from "@/features/documents/lib/annexes";
import type { FieldValues } from "@/features/documents/lib/documentFields";

/** The most files of one import, the originals included (the server's ImportDocumentsCommand.MaxFiles). */
export const maxImportFiles = 20;

/** The most all files of one import may take together: 120 MB (the server's setting decides). */
export const maxImportBytes = 120 * 1024 * 1024;

/**
 * A document of an import: the signed file, with the original a separate signature signs, and what it is registered with.
 */
export interface ImportItem {
    /** The key of the row. */
    readonly key: string;
    /** The signed file. */
    readonly signed: File;
    /** The original of a separate signature, or null. */
    readonly original: File | null;
    /** The title. */
    readonly title: string;
    /** The type, or an empty string for the one of the whole import. */
    readonly typeId: string;
    /** The day the document itself bears (`yyyy-MM-dd`), or an empty string. */
    readonly documentDate: string;
    /** The values of the type's own fields. */
    readonly fields: FieldValues;
    /** The tags. */
    readonly tags: readonly string[];
    /** The counterparties. */
    readonly counterparties: readonly CounterpartyRefDto[];
}

/** The built-in type "Other", which the server gives a document without a type (its BuiltInDocumentTypes.Other). */
export const otherTypeId = "d0c70000-0000-7000-8000-000000000063";

/**
 * The own fields a document of an import has: those of its type, else of the type of the whole import, else of "Other".
 * @param typeId The type of the document, or an empty string.
 * @param commonTypeId The type of the whole import, or an empty string.
 * @param types The types of the organization.
 * @returns The fields, in their order.
 */
export function importFieldsOf(
    typeId: string,
    commonTypeId: string,
    types: readonly DocumentTypeOptionDto[],
): readonly DocumentFieldDefinitionDto[] {
    const id = typeId || commonTypeId || otherTypeId;
    return types.find((type) => type.id === id)?.fields ?? [];
}

/**
 * The values that stay when a document gets another type: those of the fields both types have, of one key and one kind.
 * @param before The fields of the former type.
 * @param after The fields of the new one.
 * @param values The values.
 * @returns The values left.
 */
export function keepFieldValues(
    before: readonly DocumentFieldDefinitionDto[],
    after: readonly DocumentFieldDefinitionDto[],
    values: FieldValues,
): FieldValues {
    const kept = after.filter((field) => before.some((former) => former.key === field.key && former.kind === field.kind));
    return Object.fromEntries(Object.entries(values).filter(([key]) => kept.some((field) => field.key === key)));
}

/** The extensions of files that hold a signature. */
const signatureExtensions = [".p7s", ".p7m", ".xml", ".xades"];

/**
 * The name of a file without its extension, in small letters.
 * @param name The name.
 * @returns The stem.
 */
function stemOf(name: string): string {
    const dot = name.lastIndexOf(".");
    return (dot > 0 ? name.slice(0, dot) : name).toLowerCase();
}

/**
 * Whether a file is a signature by its name.
 * @param name The name.
 * @returns Whether it is.
 */
export function isSignatureName(name: string): boolean {
    const small = name.toLowerCase();
    return signatureExtensions.some((extension) => small.endsWith(extension));
}

/**
 * Finds the file a signature file is named after: `contract.pdf.p7s` belongs to `contract.pdf`, and `contract.p7s` too when
 * exactly one other file is called `contract`.
 * @param signature The signature file.
 * @param files All the files.
 * @returns The original, or null.
 */
function originalOf(signature: File, files: readonly File[]): File | null {
    if (!isSignatureName(signature.name)) {
        return null;
    }

    const stem = stemOf(signature.name);
    const others = files.filter((file) => file !== signature);
    const exact = others.filter((file) => file.name.toLowerCase() === stem);
    if (exact.length > 0) {
        return exact.length === 1 ? (exact[0] ?? null) : null;
    }

    const alike = others.filter((file) => !isSignatureName(file.name) && stemOf(file.name) === stem);
    return alike.length === 1 ? (alike[0] ?? null) : null;
}

/**
 * The title a document gets from its file: the name without the extensions of the signature and of the document.
 * @param signed The signed file.
 * @param original The original, if there is one.
 * @returns The title.
 */
function titleOf(signed: File, original: File | null): string {
    const title = titleOfFile((original ?? signed).name);
    return !original && isSignatureName(signed.name) && title.includes(".") ? titleOfFile(title) : title;
}

/**
 * Makes a document of a signed file.
 * @param signed The signed file.
 * @param original The original, or null.
 * @returns The document.
 */
function itemOf(signed: File, original: File | null): ImportItem {
    return {
        key: crypto.randomUUID(),
        signed,
        original,
        title: titleOf(signed, original),
        typeId: "",
        documentDate: "",
        fields: {},
        tags: [],
        counterparties: [],
    };
}

/**
 * Pairs files by their names: every signature with its original, every other file by itself.
 * @param files The files.
 * @returns The documents in the order of the signed files.
 */
export function pairFiles(files: readonly File[]): ImportItem[] {
    const originals = new Map<File, File>();
    const taken = new Set<File>();
    for (const file of files) {
        const original = originalOf(file, files);
        if (original && !taken.has(original)) {
            originals.set(file, original);
            taken.add(original);
        }
    }

    return files.filter((file) => !taken.has(file)).map((file) => itemOf(file, originals.get(file) ?? null));
}

/**
 * Adds files to an import. The pairs made before stay; a new signature finds its original among the files that stand alone,
 * and a new original its signature.
 * @param items The documents so far.
 * @param files The new files.
 * @returns The documents.
 */
export function addFiles(items: readonly ImportItem[], files: readonly File[]): ImportItem[] {
    const alone = items.filter((item) => item.original === null);
    const known = new Map(alone.map((item) => [item.signed, item]));
    const paired = pairFiles([...alone.map((item) => item.signed), ...files]);
    return [
        ...items.filter((item) => item.original !== null),
        ...paired.map((item) => {
            const before = known.get(item.signed);
            return before ? { ...before, original: item.original } : item;
        }),
    ];
}

/**
 * Pairs a signature with another original by hand. The former original stands alone again, the new one no longer does.
 * @param items The documents.
 * @param key The document of the signature.
 * @param originalKey The document that becomes the original, or null to part them.
 * @returns The documents.
 */
export function pairByHand(items: readonly ImportItem[], key: string, originalKey: string | null): ImportItem[] {
    const chosen = items.find((item) => item.key === originalKey && item.key !== key && item.original === null)?.signed ?? null;
    return items.flatMap((item) => {
        if (item.key === key) {
            const freed = item.original ? [itemOf(item.original, null)] : [];
            return [{ ...item, original: chosen, title: titleOf(item.signed, chosen) }, ...freed];
        }

        return item.signed === chosen ? [] : [item];
    });
}

/**
 * The files of the documents in the order they are sent.
 * @param items The documents.
 * @returns The files.
 */
export function filesOf(items: readonly ImportItem[]): File[] {
    return items.flatMap((item) => (item.original ? [item.signed, item.original] : [item.signed]));
}
