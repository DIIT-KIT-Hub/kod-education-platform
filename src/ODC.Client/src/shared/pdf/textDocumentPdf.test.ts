import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { readPdfSignatures } from "@/shared/signing/pdfSignatures";
import { readsAlike } from "./pdfAgreement";

/**
 * A document the server's own PDF writer made with everything it draws: headings, lists, alignment, a table over two pages.
 * The server's `TextDocumentPdfTests` writes it with `ODC_UPDATE_TEXT_PDF=1`.
 */
const sample = join(process.cwd(), "..", "..", "tests", "fixtures", "text-document", "everything.pdf");

describe("a PDF the cabinet writes itself", () => {
    // The file is written by the server's test, so a checkout without it has nothing to read.
    it.skipIf(!existsSync(sample))("is read whole by the strict reader and holds no signature", async () => {
        const pdf = new Uint8Array(readFileSync(sample));

        expect(await readsAlike(pdf)).toBe(true);
        expect(await readPdfSignatures(pdf)).toMatchObject({ readable: true, signatures: 0, timeStamps: 0 });
    });
});
