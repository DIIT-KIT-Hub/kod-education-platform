/**
 * The checks of the signed version a new signature is added to (the cumulative formats: CAdES, PAdES, ASiC). They run in
 * the signing worker right before signing; the library's functions come in as {@link SignedVersionReader}, so the rules
 * themselves are pure and tested without the library. The messages are the worker's Ukrainian texts, translated by the
 * page (`workerMessages` in `client.ts`).
 */

/**
 * The functions of the signing library the checks need.
 */
export interface SignedVersionReader {
    /** Counts the signatures of a signed PDF. */
    readonly pdfSignatures: (data: Uint8Array) => number;
    /** Counts the signatures of a CAdES container. */
    readonly cadesSignatures: (data: Uint8Array) => number;
    /** Counts the signatures of an ASiC container. */
    readonly asicSignatures: (data: Uint8Array) => number;
    /** The document inside an enveloped CAdES container, or null for a detached signature. */
    readonly cadesContent: (data: Uint8Array) => Uint8Array | null;
}

/** The previous version holds another number of signatures than the server knows of. */
export const signatureCountMismatch =
    "Остання підписана версія документа не збігається з даними системи. Оновіть сторінку й спробуйте ще раз.";

/** The previous version carries another document. */
export const otherDocument = "Остання підписана версія містить інший документ. Підписання зупинено.";

/**
 * Tells whether the newest signature of a PDF covers the whole file: its /ByteRange [a b c d] must end at the end of
 * the file (c + d = length). Anything after it (an incremental update made later) is not signed.
 * @param bytes The PDF.
 * @returns True when the newest signature covers every byte.
 */
export function pdfSignedToTheEnd(bytes: Uint8Array): boolean {
    const text = new TextDecoder("latin1").decode(bytes);
    const ranges = [...text.matchAll(/\/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]/g)];
    if (ranges.length === 0) {
        return false;
    }

    let end = 0;
    for (const range of ranges) {
        end = Math.max(end, Number(range[3]) + Number(range[4]));
    }

    return end === bytes.length;
}

/**
 * Tells whether two byte arrays are equal.
 * @param a One.
 * @param b The other.
 * @returns True when they hold the same bytes.
 */
function sameBytes(a: Uint8Array, b: Uint8Array): boolean {
    return a.length === b.length && a.every((byte, index) => byte === b[index]);
}

/**
 * Checks the signed version a new signature is about to be added to: it must hold exactly the signatures the server
 * knows about and contain this very document (a signed PDF starts with it and is signed to its last byte, an enveloped
 * CAdES container carries it; a detached CAdES signature and an ASiC container are checked by the count only).
 * @param format The signature format (`PAdES`, `CAdES`, else an ASiC container).
 * @param previous The signed version.
 * @param data The document file.
 * @param expected The number of signatures it must hold.
 * @param reader The library's functions.
 * @throws {Error} With {@link signatureCountMismatch} or {@link otherDocument}.
 */
export function checkPrevious(format: string, previous: Uint8Array, data: Uint8Array, expected: number, reader: SignedVersionReader): void {
    const count =
        format === "PAdES"
            ? reader.pdfSignatures(previous)
            : format === "CAdES"
              ? reader.cadesSignatures(previous)
              : reader.asicSignatures(previous);
    if (typeof count !== "number" || count !== expected) {
        throw new Error(signatureCountMismatch);
    }

    let sameDocument = true;
    if (format === "PAdES") {
        sameDocument = previous.length >= data.length && sameBytes(previous.subarray(0, data.length), data) && pdfSignedToTheEnd(previous);
    } else if (format === "CAdES") {
        const inner = reader.cadesContent(previous);
        sameDocument = inner === null || sameBytes(inner, data);
    }

    if (!sameDocument) {
        throw new Error(otherDocument);
    }
}
