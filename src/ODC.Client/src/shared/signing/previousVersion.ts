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
 * the file (c + d = length). Anything after it (an incremental update made later) is not signed. Only a range that is
 * the range of a signature counts (review R6-N01): it starts at 0, the bytes it leaves out are exactly the signature's
 * `/Contents <…>` hex string, and the range itself is written inside the bytes it covers (the signature dictionary is
 * signed with the document). Any other "/ByteRange" text — in a comment, a stream or a later update — is ignored. The
 * server checks the signature itself and every update after the signed version.
 * @param bytes The PDF.
 * @returns True when the newest signature covers every byte.
 */
export function pdfSignedToTheEnd(bytes: Uint8Array): boolean {
    const text = new TextDecoder("latin1").decode(bytes);
    let end = 0;
    for (const range of text.matchAll(/\/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]/g)) {
        const [start, firstLength, second, secondLength] = range.slice(1, 5).map(Number) as [number, number, number, number];
        if (isSignatureRange(text, range.index, range[0].length, { start, firstLength, second, secondLength })) {
            end = Math.max(end, second + secondLength);
        }
    }

    return end > 0 && end === bytes.length;
}

/**
 * The two parts of a PDF a signature covers: [start, start + firstLength) and [second, second + secondLength).
 */
interface ByteRange {
    /** Where the first part starts (0 for a signature). */
    readonly start: number;
    /** The length of the first part (up to the signature's hex string). */
    readonly firstLength: number;
    /** Where the second part starts (right after the hex string). */
    readonly second: number;
    /** The length of the second part. */
    readonly secondLength: number;
}

/**
 * Tells whether a /ByteRange found in a PDF is the range of a signature.
 * @param text The PDF read as Latin-1.
 * @param at Where the /ByteRange text starts.
 * @param length The length of the /ByteRange text.
 * @param range Its numbers.
 * @returns True when it starts at 0, leaves out exactly a `/Contents <hex>` string and lies inside the signed bytes.
 */
function isSignatureRange(text: string, at: number, length: number, range: ByteRange): boolean {
    const { start, firstLength, second, secondLength } = range;
    if (start !== 0 || firstLength <= 0 || second <= firstLength + 1 || second + secondLength > text.length) {
        return false;
    }

    const inFirst = at + length <= firstLength;
    const inSecond = at >= second && at + length <= second + secondLength;
    return (
        (inFirst || inSecond) &&
        /\/Contents\s*$/.test(text.slice(Math.max(0, firstLength - 32), firstLength)) &&
        /^<[0-9A-Fa-f\s]*>$/.test(text.slice(firstLength, second))
    );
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
