import { describe, expect, it, vi } from "vitest";
import { checkPrevious, otherDocument, pdfSignedToTheEnd, signatureCountMismatch, type SignedVersionReader } from "./previousVersion";

/** Bytes of a text (Latin-1, as a PDF is read). */
const bytes = (text: string) => new TextEncoder().encode(text);

/**
 * A PDF whose newest signature covers `signedLength` bytes, followed by `tail`.
 * @param document The document's bytes the signed version starts with.
 * @param tail Bytes added after the signed part.
 * @returns The signed version.
 */
function signedPdf(document: string, tail = ""): Uint8Array {
    // The /ByteRange numbers are padded to a fixed width, so the length is known before they are written.
    const body = (end: number) => `${document}\n/ByteRange [0 10 20 ${String(end - 20).padStart(8, "0")}]\n%%EOF`;
    const length = body(0).length;
    return bytes(body(length) + tail);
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
        const first = "%PDF-1.7 order\n/ByteRange [0 1 2 3]\n";
        const signed = signedPdf(first);
        expect(pdfSignedToTheEnd(signed)).toBe(true);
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
