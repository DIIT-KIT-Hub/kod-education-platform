import { describe, expect, it, vi } from "vitest";
import { checkPrevious, otherDocument, pdfSignedToTheEnd, signatureCountMismatch, type SignedVersionReader } from "./previousVersion";

/** Bytes of a text (Latin-1, as a PDF is read). */
const bytes = (text: string) => new TextEncoder().encode(text);

/** A /ByteRange number padded to a fixed width, so the lengths are known before the numbers are written. */
const number = (value: number) => String(value).padStart(8, "0");

/**
 * The text of a PDF signed to its end: the document, then a signature dictionary whose /ByteRange leaves out exactly
 * its /Contents hex string.
 * @param document The text before the signature (the document and any earlier signatures).
 * @param start The first number of the range (0 for a real signature).
 * @param gap The bytes the range leaves out (a hex string for a real signature).
 * @returns The signed text.
 */
function signedText(document: string, start = 0, gap = "<3082ABCD>"): string {
    const head = (first: number, second: number, rest: number) =>
        `${document}\n<< /Type /Sig /ByteRange [${start} ${number(first)} ${number(second)} ${number(rest)}] /Contents `;
    const tail = " >>\n%%EOF";
    const first = head(0, 0, 0).length;
    return head(first, first + gap.length, tail.length) + gap + tail;
}

/**
 * A PDF whose newest signature covers every byte, followed by `tail`.
 * @param document The document's bytes the signed version starts with.
 * @param tail Bytes added after the signed part.
 * @returns The signed version.
 */
function signedPdf(document: string, tail = ""): Uint8Array {
    return bytes(signedText(document) + tail);
}

/**
 * A reader of the library that answers the given counts and content.
 * @param counts The signature count each format reports.
 * @param content The document inside an enveloped CAdES container.
 * @returns The reader.
 */
function reader(counts: { pdf?: number; cades?: number; asic?: number }, content: Uint8Array | null = null): SignedVersionReader {
    return {
        pdfSignatures: vi.fn(() => counts.pdf ?? 0),
        cadesSignatures: vi.fn(() => counts.cades ?? 0),
        asicSignatures: vi.fn(() => counts.asic ?? 0),
        cadesContent: vi.fn(() => content),
    };
}

describe("pdfSignedToTheEnd", () => {
    it("is true when the newest /ByteRange ends at the end of the file", () => {
        expect(pdfSignedToTheEnd(signedPdf("%PDF-1.7 order"))).toBe(true);
    });

    it("is false for an update after the signature", () => {
        expect(pdfSignedToTheEnd(signedPdf("%PDF-1.7 order", "\n1 0 obj << /Changed true >> endobj"))).toBe(false);
    });

    it("is false for a PDF without signatures", () => {
        expect(pdfSignedToTheEnd(bytes("%PDF-1.7 order %%EOF"))).toBe(false);
    });

    it("takes the range that reaches furthest when there are several", () => {
        const twice = signedText(signedText("%PDF-1.7 order"));
        expect(pdfSignedToTheEnd(bytes(twice))).toBe(true);
        expect(pdfSignedToTheEnd(bytes(`${twice}\n% added later`))).toBe(false);
    });

    it("ignores /ByteRange text that is no signature's range", () => {
        // A later update that only writes a range claiming to reach the end, in a comment or a stream.
        const signed = signedText("%PDF-1.7 order");
        const forged = (claimed: number) => `${signed}\n% /ByteRange [0 00000010 00000020 ${number(claimed - 20)}]`;
        const length = forged(0).length;
        expect(pdfSignedToTheEnd(bytes(forged(length)))).toBe(false);

        // A range that does not start at 0, or that leaves out anything but a hex string.
        expect(pdfSignedToTheEnd(bytes(signedText("%PDF-1.7 order", 5)))).toBe(false);
        expect(pdfSignedToTheEnd(bytes(signedText("%PDF-1.7 order", 0, "(not hex)")))).toBe(false);
        expect(pdfSignedToTheEnd(bytes(signedText("%PDF-1.7 order", 0, "<3082 abcd\n00>")))).toBe(true);
    });

    describe("the validation data of a long-term signature", () => {
        const document =
            "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n4 0 obj << /Producer (Word) >> endobj";
        const store = "\n5 0 obj << /Type /DSS /Certs [6 0 R] >> endobj\n6 0 obj << /Length 4 >> stream\nCERT\nendstream endobj";
        const catalog = "\n1 0 obj <</Type/Catalog/Pages 2 0 R/DSS 5 0 R>> endobj";
        const ending = "\nxref\n0 1\n0000000000 65535 f \ntrailer << /Root 1 0 R >>\nstartxref\n0\n%%EOF";

        it("may follow the signed bytes", () => {
            expect(pdfSignedToTheEnd(signedPdf(document, catalog + store + ending))).toBe(true);
            expect(
                pdfSignedToTheEnd(
                    signedPdf(document, `${catalog}${store}\n4 0 obj << /Producer (IIT) /ModDate (D:2026) >> endobj${ending}`),
                ),
            ).toBe(true);
            expect(pdfSignedToTheEnd(signedPdf(document, store + ending))).toBe(true);
        });

        it("changes nothing else", () => {
            const changed = (extra: string) => pdfSignedToTheEnd(signedPdf(document, catalog + store + extra + ending));
            expect(pdfSignedToTheEnd(signedPdf(document, catalog + ending)), "no store").toBe(false);
            expect(
                pdfSignedToTheEnd(signedPdf(document, `\n1 0 obj << /Type /Catalog /Pages 7 0 R /DSS 5 0 R >> endobj${store}${ending}`)),
                "other pages",
            ).toBe(false);
            expect(changed("\n2 0 obj << /Type /Pages /Kids [7 0 R] /Count 1 >> endobj"), "the page tree").toBe(false);
            expect(changed("\n7 0 obj << /Type /Page /Parent 2 0 R >> endobj"), "a page").toBe(false);
            expect(changed("\n7 0 obj << /Type /Annot /Subtype /FreeText /Contents (900) >> endobj"), "an annotation").toBe(false);
            expect(changed("\n4 0 obj << /Producer (IIT) /OpenAction 7 0 R >> endobj"), "more than the information").toBe(false);
        });
    });
});

describe("checkPrevious", () => {
    const document = bytes("%PDF-1.7 order");

    it("accepts a signed PDF that starts with the document, holds the known signatures and is signed to its end", () => {
        expect(() => checkPrevious("PAdES", signedPdf("%PDF-1.7 order"), document, 1, reader({ pdf: 1 }))).not.toThrow();
    });

    it("refuses a version with another number of signatures than the server knows of", () => {
        expect(() => checkPrevious("PAdES", signedPdf("%PDF-1.7 order"), document, 2, reader({ pdf: 1 }))).toThrow(signatureCountMismatch);
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 3 }))).toThrow(signatureCountMismatch);
        expect(() => checkPrevious("AsicE", bytes("zip"), document, 1, reader({ asic: 0 }))).toThrow(signatureCountMismatch);
    });

    it("refuses a count the library could not give", () => {
        const broken: SignedVersionReader = { ...reader({}), pdfSignatures: () => undefined as unknown as number };
        expect(() => checkPrevious("PAdES", signedPdf("%PDF-1.7 order"), document, 1, broken)).toThrow(signatureCountMismatch);
    });

    it("refuses a signed PDF of another document", () => {
        expect(() => checkPrevious("PAdES", signedPdf("%PDF-1.7 other"), document, 1, reader({ pdf: 1 }))).toThrow(otherDocument);
    });

    it("refuses a signed PDF changed after its last signature", () => {
        expect(() => checkPrevious("PAdES", signedPdf("%PDF-1.7 order", "\n% added later"), document, 1, reader({ pdf: 1 }))).toThrow(
            otherDocument,
        );
    });

    it("refuses a signed PDF shorter than the document", () => {
        expect(() => checkPrevious("PAdES", bytes("%PDF"), document, 1, reader({ pdf: 1 }))).toThrow(otherDocument);
    });

    it("checks the document inside an enveloped CAdES container", () => {
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 1 }, document))).not.toThrow();
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 1 }, bytes("%PDF-1.7 other")))).toThrow(
            otherDocument,
        );
    });

    it("checks a detached CAdES signature and an ASiC container by the count only", () => {
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 2, reader({ cades: 2 }, null))).not.toThrow();
        expect(() => checkPrevious("AsicS", bytes("zip"), document, 1, reader({ asic: 1 }))).not.toThrow();
    });

    it("asks the library of the format only", () => {
        const library = reader({ asic: 1 });
        checkPrevious("AsicE", bytes("zip"), document, 1, library);
        expect(library.asicSignatures).toHaveBeenCalledOnce();
        expect(library.pdfSignatures).not.toHaveBeenCalled();
        expect(library.cadesSignatures).not.toHaveBeenCalled();
        expect(library.cadesContent).not.toHaveBeenCalled();
    });
});
