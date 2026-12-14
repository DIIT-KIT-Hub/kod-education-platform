import { describe, expect, it, vi } from "vitest";
import { bytes, claimedTime, PdfBuilder, placeholder, sealed, signatureValue } from "@/test/pdf";
import { form40, formDocument, storeObjects } from "@/test/pdfParity";
import {
    checkPrevious,
    isCumulative,
    otherDocument,
    signatureCountMismatch,
    type SignedVersionReader,
    unreadableStructure,
} from "./previousVersion";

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

/** A page whose content was changed after signing. */
const changedPage = "4 0 obj\n<< /Length 14 >>\nstream\nBT (900) Tj ET\nendstream\nendobj\n";

describe("isCumulative", () => {
    it("adds a signature to the newest signed version in CAdES, PAdES and ASiC-E only", () => {
        expect(["CAdES", "PAdES", "AsicE", "AsicS", "XAdES", "constructor"].map(isCumulative)).toEqual([
            true,
            true,
            true,
            false,
            false,
            false,
        ]);
    });
});

describe("checkPrevious", () => {
    const pdf = new PdfBuilder().sign();
    const document = bytes(pdf.document);

    it("accepts a signed PDF that starts with the document, holds the known signatures and is signed to its end", async () => {
        await expect(checkPrevious("PAdES", pdf.bytes, document, 1, reader({ pdf: 1 }))).resolves.toBeUndefined();
    });

    it("refuses a version with another number of signatures than the server knows of", async () => {
        await expect(checkPrevious("PAdES", pdf.bytes, document, 2, reader({ pdf: 2 }))).rejects.toThrow(signatureCountMismatch);
        await expect(checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 3 }))).rejects.toThrow(signatureCountMismatch);
        await expect(checkPrevious("AsicE", bytes("zip"), document, 1, reader({ asic: 0 }))).rejects.toThrow(signatureCountMismatch);
    });

    it("refuses a count the library could not give", async () => {
        const broken: SignedVersionReader = { ...reader({}), pdfSignatures: () => undefined as unknown as number };
        await expect(checkPrevious("PAdES", pdf.bytes, document, 1, broken)).rejects.toThrow(signatureCountMismatch);
    });

    it("refuses a PDF whose signatures the library counts otherwise", async () => {
        await expect(checkPrevious("PAdES", pdf.bytes, document, 1, reader({ pdf: 2 }))).rejects.toThrow(otherDocument);
    });

    it("refuses a signature dictionary added in an update nobody signed (R6-N01)", async () => {
        const forged = new PdfBuilder().sign();
        const n = forged.size++;
        forged.update(
            `${changedPage}${n} 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached /ByteRange ${placeholder} /Contents ${signatureValue} /M (${claimedTime}) >>\nendobj\n`,
        );
        forged.text = sealed(forged.text);
        // The library does not count it: one more signature than the server knows of.
        await expect(checkPrevious("PAdES", forged.bytes, document, 1, reader({ pdf: 1 }))).rejects.toThrow(signatureCountMismatch);
        // Nor when the server's count is raised to it: the library still knows one.
        await expect(checkPrevious("PAdES", forged.bytes, document, 2, reader({ pdf: 1 }))).rejects.toThrow(otherDocument);
        // The library counts it: the server knows of one only.
        await expect(checkPrevious("PAdES", forged.bytes, document, 1, reader({ pdf: 2 }))).rejects.toThrow(signatureCountMismatch);
    });

    it("counts no document time-stamp as a signer, whether or not the library does", async () => {
        const stamped = new PdfBuilder().sign().validationData().stamp();
        await expect(checkPrevious("PAdES", stamped.bytes, document, 1, reader({ pdf: 1 }))).resolves.toBeUndefined();
        await expect(checkPrevious("PAdES", stamped.bytes, document, 1, reader({ pdf: 2 }))).resolves.toBeUndefined();
        await expect(checkPrevious("PAdES", stamped.bytes, document, 2, reader({ pdf: 2 }))).rejects.toThrow(signatureCountMismatch);

        const twice = new PdfBuilder().sign().validationData().stamp().sign().validationData().stamp();
        await expect(checkPrevious("PAdES", twice.bytes, document, 2, reader({ pdf: 4 }))).resolves.toBeUndefined();
    });

    it("refuses a signed PDF of another document", async () => {
        const other = new PdfBuilder("BT (other) Tj ET").sign();
        await expect(checkPrevious("PAdES", other.bytes, document, 1, reader({ pdf: 1 }))).rejects.toThrow(otherDocument);
    });

    it("refuses a signed PDF changed after its last signature", async () => {
        const changed = new PdfBuilder().sign().update(changedPage);
        await expect(checkPrevious("PAdES", changed.bytes, document, 1, reader({ pdf: 1 }))).rejects.toThrow(otherDocument);
    });

    it("refuses a signed PDF shorter than the document", async () => {
        const longer = bytes(`${pdf.text}% more of the document`);
        await expect(checkPrevious("PAdES", pdf.bytes, longer, 1, reader({ pdf: 1 }))).rejects.toThrow(otherDocument);
    });

    it("signs no PDF whose structure it cannot read, and asks the library nothing then (R6-Q01)", async () => {
        const library = reader({ pdf: 1 });
        await expect(checkPrevious("PAdES", bytes("%PDF"), document, 0, library)).rejects.toThrow(unreadableStructure);

        // An object hidden in a certificate's data that the cross-reference of the validation data points at.
        const hidden = new PdfBuilder().sign().validationData("", `CERT\n4 0 obj\n${changedPage.slice("4 0 obj\n".length)}`);
        await expect(checkPrevious("PAdES", hidden.bytes, document, 1, library)).rejects.toThrow(unreadableStructure);

        // An encrypted file.
        const encrypted = new PdfBuilder().sign().update("", { trailer: " /Encrypt << /Filter /Standard >>" });
        await expect(checkPrevious("PAdES", encrypted.bytes, document, 1, library)).rejects.toThrow(unreadableStructure);
        expect(library.pdfSignatures).not.toHaveBeenCalled();
    });

    it("appends to no version whose validation data add an object a freed number's last definition names (R6-Y01)", async () => {
        for (const generation of [0, 1]) {
            const attack = formDocument(generation).sign();
            const registered = bytes(attack.text.slice(0, attack.signedFrom));
            attack.update(storeObjects(attack, " 40 0 R") + form40());
            await expect(checkPrevious("PAdES", attack.bytes, registered, 1, reader({ pdf: 1 }))).rejects.toThrow(otherDocument);

            // The same history with validation data of its own: appended to as usual.
            const plain = formDocument(generation).sign();
            const document = bytes(plain.text.slice(0, plain.signedFrom));
            await expect(checkPrevious("PAdES", plain.validationData().bytes, document, 1, reader({ pdf: 1 }))).resolves.toBeUndefined();
        }
    });

    it("checks the document inside an enveloped CAdES container", async () => {
        await expect(checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 1 }, document))).resolves.toBeUndefined();
        await expect(checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 1 }, bytes("%PDF-1.7 other")))).rejects.toThrow(
            otherDocument,
        );
    });

    it("checks a detached CAdES signature and an ASiC-E container by the count only", async () => {
        await expect(checkPrevious("CAdES", bytes("p7s"), document, 2, reader({ cades: 2 }, null))).resolves.toBeUndefined();
        await expect(checkPrevious("AsicE", bytes("zip"), document, 1, reader({ asic: 1 }))).resolves.toBeUndefined();
    });

    it("asks the library of the format only", async () => {
        const library = reader({ asic: 1 });
        await checkPrevious("AsicE", bytes("zip"), document, 1, library);
        expect(library.asicSignatures).toHaveBeenCalledOnce();
        expect(library.pdfSignatures).not.toHaveBeenCalled();
        expect(library.cadesSignatures).not.toHaveBeenCalled();
        expect(library.cadesContent).not.toHaveBeenCalled();
    });
});
