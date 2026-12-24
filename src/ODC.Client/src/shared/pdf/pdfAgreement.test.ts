import { describe, expect, it } from "vitest";
import { bytes, compressedDocument, helvetica, PdfBuilder } from "@/test/pdf";
import { linearized, twoSums } from "@/test/pdfViewerFiles";
import { agreementLimits, readsAlike } from "./pdfAgreement";

/** The page of {@link PdfBuilder} with another content. */
const otherPage =
    `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 6 0 R >>\nendobj\n` +
    "6 0 obj\n<< /Length 16 >>\nstream\nBT (other) Tj ET\nendstream\nendobj\n";

describe("readsAlike", () => {
    it("refuses the file that shows one sum here and another in other programs, and takes its control", async () => {
        expect(await readsAlike(twoSums(true))).toBe(false);
        expect(await readsAlike(twoSums(false))).toBe(true);
    });

    it.each<[string, Uint8Array]>([
        ["a plain file", new PdfBuilder().bytes],
        ["a file with compressed objects", compressedDocument().bytes],
        ["a hybrid file", compressedDocument({ hybrid: true }).bytes],
        ["a file saved again", new PdfBuilder().update(otherPage).bytes],
        ["a signed file", new PdfBuilder().sign().bytes],
        ["a file for fast web view", linearized("first")],
        ["a deleted object nothing shown refers to", new PdfBuilder().update(otherPage, { free: new Map([[4, 1]]) }).bytes],
    ])("takes %s", async (_, pdf) => {
        expect(await readsAlike(pdf)).toBe(true);
    });

    it.each<[string, Uint8Array]>([
        ["no PDF", bytes("no PDF")],
        ["an encrypted file", new PdfBuilder().update("", { trailer: " /Encrypt << /Filter /Standard >>" }).bytes],
        ["a file cut off", new PdfBuilder().bytes.subarray(0, -30)],
        ["a file whose end stands far from its last bytes", bytes(`${new PdfBuilder().text}${" ".repeat(2000)}`)],
        ["a file for fast web view whose two ends name other sections", linearized("main")],
        ["a page that refers to a deleted object", new PdfBuilder().update("", { free: new Map([[4, 1]]) }).bytes],
    ])("refuses %s", async (_, pdf) => {
        expect(await readsAlike(pdf)).toBe(false);
    });

    it("does not vouch for a file beyond its limits", async () => {
        const pdf = new PdfBuilder().bytes;
        expect(await readsAlike(pdf, { ...agreementLimits, maxObjects: 2 })).toBe(false);
        expect(agreementLimits.deadline).toBeLessThanOrEqual(3000);
    });
});
