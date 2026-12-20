/**
 * The checks of the signed version a new signature is added to (the cumulative formats: CAdES, PAdES, ASiC-E). They run
 * in the signing worker right before signing; the library's functions come in as {@link SignedVersionReader}, so the
 * rules themselves are pure and tested without the library. The messages are the worker's Ukrainian texts, translated by
 * the page (`workerMessages` in `client.ts`).
 *
 * A signed PDF is read through its cross-reference, as a viewer reads it (`readPdfSignatures` in `pdfSignatures.ts`):
 * its signature dictionaries, the document time-stamps of PAdES B-LTA and the incremental updates after the newest
 * signature. What the reading finds is tied to what the library counts (review R6-N01), so a dictionary that merely
 * looks like a signature never passes for one, and a PDF whose structure cannot be read is not signed at all (review
 * R6-Q01). The server checks every signature and every update again.
 */

import { agreesWithLibrary, readPdfSignatures } from "./pdfSignatures";
import { sameBytes } from "./pdfStructure";

/**
 * The formats whose new signature is added to the newest signed version, so one file ends up holding the document with
 * every signature: CAdES, PAdES and ASiC-E. The library appends nothing to XAdES and to ASiC-S (CtxASiCAppendSign
 * answers "not supported" for ASiC-S), so their signatures stay independent: every signer signs the document itself.
 */
export const cumulativeFormats: readonly string[] = ["CAdES", "PAdES", "AsicE"];

/**
 * Tells whether a format gathers the signatures of a route in one file (the server's SignatureChain.IsCumulative).
 * @param format The signature format.
 * @returns Whether a new signature is added to the newest signed version.
 */
export function isCumulative(format: string): boolean {
    return cumulativeFormats.includes(format);
}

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
    "Остання підписана версія документа не збігається з даними кабінету. Оновіть сторінку й спробуйте ще раз.";

/** The previous version carries another document. */
export const otherDocument = "Остання підписана версія містить інший документ. Підписання зупинено.";

/** The structure of the previous signed PDF cannot be read (encrypted, broken, or beyond the reader's limits). */
export const unreadableStructure =
    "Не вдалося прочитати будову останньої підписаної версії PDF, тож не можна перевірити, що в ній нічого не змінено після підписів. Підписання зупинено.";

/**
 * Checks the signed version a new signature is about to be added to: it must hold exactly the signatures the server
 * knows about and contain this very document (a signed PDF starts with it and is signed to its last byte but its
 * long-term data, an enveloped CAdES container carries it; a detached CAdES signature and an ASiC-E container are checked
 * by the count only). In a PDF the signatures are counted by reading it through its cross-reference, not by the
 * library: document time-stamps are no signers; the library's count must agree with the reading, and a PDF the reading
 * cannot read is refused.
 * @param format The signature format (`PAdES`, `CAdES`, else an ASiC-E container).
 * @param previous The signed version.
 * @param data The document file.
 * @param expected The number of signatures it must hold.
 * @param reader The library's functions.
 * @returns Resolves when the version may be signed.
 * @throws {Error} With {@link signatureCountMismatch}, {@link otherDocument} or {@link unreadableStructure}.
 */
export async function checkPrevious(
    format: string,
    previous: Uint8Array,
    data: Uint8Array,
    expected: number,
    reader: SignedVersionReader,
): Promise<void> {
    if (format === "PAdES") {
        const reading = await readPdfSignatures(previous);
        if (!reading.readable) {
            throw new Error(unreadableStructure);
        }

        const library = reader.pdfSignatures(previous);
        if (typeof library !== "number" || reading.signatures !== expected) {
            throw new Error(signatureCountMismatch);
        }

        // A signature dictionary the library does not count (or one more than the server knows of) is no signature.
        if (
            !agreesWithLibrary(reading, library) ||
            previous.length < data.length ||
            !sameBytes(previous.subarray(0, data.length), data) ||
            !reading.signedToTheEnd
        ) {
            throw new Error(otherDocument);
        }

        return;
    }

    const count = format === "CAdES" ? reader.cadesSignatures(previous) : reader.asicSignatures(previous);
    if (typeof count !== "number" || count !== expected) {
        throw new Error(signatureCountMismatch);
    }

    if (format === "CAdES") {
        const inner = reader.cadesContent(previous);
        if (inner !== null && !sameBytes(inner, data)) {
            throw new Error(otherDocument);
        }
    }
}
