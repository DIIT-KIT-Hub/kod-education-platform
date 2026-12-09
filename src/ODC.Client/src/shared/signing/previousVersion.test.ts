import { describe, expect, it, vi } from "vitest";
import {
    agreesWithLibrary,
    checkPrevious,
    isCumulative,
    otherDocument,
    pdfSignedToTheEnd,
    readPdfSignatures,
    signatureCountMismatch,
    type SignedVersionReader,
} from "./previousVersion";

/** Bytes of a text (Latin-1, as a PDF is read). */
const bytes = (text: string) => new TextEncoder().encode(text);

/** The byte range of a signature before its numbers are known (the same width as the numbers written later). */
const placeholder = "[0 AAAAAAAAAA BBBBBBBBBB CCCCCCCCCC]";

/** A /Contents hex string (the signature value). */
const signatureValue = "<3082ABCDEF0123456789>";

/** A number of a byte range, padded to the placeholder's width. */
const pad = (value: number) => String(value).padStart(10, "0");

/**
 * Writes the numbers of the last placeholder range of a text: from 0 to the start of the /Contents string after it,
 * then from its end to the end of the text (a signature made right after the update was written).
 * @param text The text with the placeholder.
 * @param start The first number of the range (0 for a real signature).
 * @returns The text with the range.
 */
function sealed(text: string, start = 0): string {
    const at = text.lastIndexOf(placeholder);
    const contents = text.indexOf("/Contents ", at) + "/Contents ".length;
    const gapEnd = text.indexOf(text[contents] === "<" ? ">" : ")", contents) + 1;
    const range = `[${start} ${pad(contents)} ${pad(gapEnd)} ${pad(text.length - gapEnd)}]`;
    expect(range).toHaveLength(placeholder.length);
    return text.slice(0, at) + range + text.slice(at + placeholder.length);
}

/** What a signature or a time-stamp update may vary for a test. */
interface SignatureOptions {
    /** The entries that say what the dictionary is (a signature by default). */
    readonly kind?: string;
    /** The widget's rectangle and flags (invisible by default). */
    readonly widget?: string;
    /** The first number of the range. */
    readonly start?: number;
    /** The bytes the range leaves out. */
    readonly gap?: string;
    /** More objects written in the update. */
    readonly extra?: string;
}

/**
 * Writes signed PDFs as a viewer reads them: a document, then incremental updates of signers (a signature dictionary,
 * an invisible widget, the form and the page's annotations), of B-LT validation data (a document security store, the
 * catalog with its /DSS) and of B-LTA document time-stamps, each with its cross-reference section and trailer.
 */
class PdfBuilder {
    /** The text written so far. */
    text: string;
    /** The number of objects (the trailer's /Size). */
    size = 6;
    /** The number of the form, once a signer added it. */
    form: number | null = null;
    /** The number of the document security store, once written. */
    store: number | null = null;
    /** The signature fields (and widgets) so far. */
    fields: number[] = [];

    /**
     * Writes the document: a catalog, a page tree with one page and its content, the information.
     * @param content The page's content.
     */
    constructor(content = "BT (order) Tj ET") {
        this.text =
            `%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n` +
            `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n` +
            `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
            this.trailer();
    }

    /** The document as it was registered (before any signature). */
    get document(): string {
        return this.text.slice(0, this.text.indexOf("%%EOF") + 6);
    }

    /** The PDF. */
    get bytes(): Uint8Array {
        return bytes(this.text);
    }

    /**
     * The catalog written again with its form and store.
     * @returns The object.
     */
    catalog(): string {
        const form = this.form === null ? "" : ` /AcroForm ${this.form} 0 R`;
        const store = this.store === null ? "" : ` /DSS ${this.store} 0 R`;
        return `1 0 obj\n<< /Type /Catalog /Pages 2 0 R${form}${store} >>\nendobj\n`;
    }

    /**
     * A cross-reference section and the trailer of the current size.
     * @returns The text.
     */
    trailer(): string {
        return `xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size ${this.size} /Root 1 0 R /Info 5 0 R >>\nstartxref\n0\n%%EOF\n`;
    }

    /**
     * Adds a signer's (or a time-stamp's) update, signed right after it was written.
     * @param options What to vary.
     * @returns The builder.
     */
    sign(options: SignatureOptions = {}): this {
        const kind = options.kind ?? "/Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached";
        const n = this.size;
        let update =
            `${n} 0 obj\n<< ${kind} /ByteRange ${placeholder} /Contents ${options.gap ?? signatureValue} /M (D:20261208120000+02'00') >>\nendobj\n` +
            `${n + 1} 0 obj\n<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature${n}) /V ${n} 0 R ${options.widget ?? "/Rect [0 0 0 0] /F 132"} /P 3 0 R >>\nendobj\n`;
        this.fields.push(n + 1);
        this.size = n + 2;
        const fields = `[${this.fields.map((f) => `${f} 0 R`).join(" ")}]`;
        if (this.form === null) {
            this.form = this.size++;
            update += `${this.form} 0 obj\n<< /Fields ${fields} /SigFlags 3 >>\nendobj\n${this.catalog()}`;
        } else {
            update += `${this.form} 0 obj\n<< /Fields ${fields} /SigFlags 3 >>\nendobj\n`;
        }

        update += `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Annots ${fields} >>\nendobj\n`;
        update += options.extra ?? "";
        this.text = sealed(this.text + update + this.trailer(), options.start);
        return this;
    }

    /**
     * Adds a document time-stamp's update (PAdES B-LTA).
     * @param options What to vary.
     * @returns The builder.
     */
    stamp(options: SignatureOptions = {}): this {
        return this.sign({ kind: "/Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161", ...options });
    }

    /**
     * Adds the validation data of a long-term signature (PAdES B-LT): a new document security store with a
     * certificate, the catalog written again with its /DSS.
     * @param extra More objects written in the update.
     * @returns The builder.
     */
    validationData(extra = ""): this {
        const n = this.size;
        this.store = n;
        this.size = n + 2;
        const update =
            `${n} 0 obj\n<< /Type /DSS /Certs [${n + 1} 0 R] >>\nendobj\n${n + 1} 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n` +
            this.catalog() +
            extra;
        this.text += update + this.trailer();
        return this;
    }

    /**
     * Adds an update nobody signed.
     * @param objects Its objects.
     * @returns The builder.
     */
    update(objects: string): this {
        this.text += objects + this.trailer();
        return this;
    }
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

/** A page whose content was changed after signing. */
const changedPage = "4 0 obj\n<< /Length 12 >>\nstream\nBT (900) Tj ET\nendstream\nendobj\n";

describe("readPdfSignatures and pdfSignedToTheEnd", () => {
    it("are true when the newest signature covers the file to its end", () => {
        const pdf = new PdfBuilder().sign();
        expect(readPdfSignatures(pdf.bytes)).toEqual({ signatures: 1, timeStamps: 0, signedToTheEnd: true });
        expect(pdfSignedToTheEnd(pdf.bytes, 1)).toBe(true);
    });

    it("is false for an update after the signature", () => {
        expect(pdfSignedToTheEnd(new PdfBuilder().sign().update(changedPage).bytes, 1)).toBe(false);
        expect(pdfSignedToTheEnd(bytes(`${new PdfBuilder().sign().text}% added later`), 1)).toBe(false);
    });

    it("is false for a PDF without signatures", () => {
        const pdf = new PdfBuilder();
        expect(readPdfSignatures(pdf.bytes)).toEqual({ signatures: 0, timeStamps: 0, signedToTheEnd: false });
        expect(pdfSignedToTheEnd(pdf.bytes, 0)).toBe(false);
    });

    it("takes the signature that reaches furthest when there are several", () => {
        const pdf = new PdfBuilder().sign().sign();
        expect(readPdfSignatures(pdf.bytes).signatures).toBe(2);
        expect(pdfSignedToTheEnd(pdf.bytes, 2)).toBe(true);
        expect(pdfSignedToTheEnd(pdf.update(changedPage).bytes, 2)).toBe(false);
    });

    it("ignores /ByteRange text that is no signature's range", () => {
        // A later update that only writes a range claiming to reach the end, in a comment.
        const signed = new PdfBuilder().sign().text;
        const forged = (claimed: number) => `${signed}% /ByteRange [0 00000010 00000020 ${pad(claimed - 20)}]`;
        expect(pdfSignedToTheEnd(bytes(forged(forged(0).length)), 1)).toBe(false);

        // A range that does not start at 0, that leaves out anything but a hex string, or whose dictionary is a stream.
        expect(readPdfSignatures(new PdfBuilder().sign({ start: 5 }).bytes).signatures).toBe(0);
        expect(readPdfSignatures(new PdfBuilder().sign({ gap: "(not hex)" }).bytes).signatures).toBe(0);
        expect(pdfSignedToTheEnd(new PdfBuilder().sign({ gap: "<3082 abcd\n00>" }).bytes, 1)).toBe(true);
    });

    it("never takes a signature dictionary the library does not count, however exactly it imitates one (R6-N01)", () => {
        // An update nobody signed changes the page and adds a dictionary written exactly like the signer's, its range
        // reaching the end of the file: read alone, the file looks signed to the end.
        const pdf = new PdfBuilder().sign();
        const n = pdf.size;
        pdf.size = n + 1;
        pdf.text = sealed(
            `${pdf.text}${changedPage}${n} 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached /ByteRange ${placeholder} /Contents ${signatureValue} /M (D:20261208120000+02'00') >>\nendobj\n${pdf.trailer()}`,
        );
        const reading = readPdfSignatures(pdf.bytes);
        expect(reading).toEqual({ signatures: 2, timeStamps: 0, signedToTheEnd: true });

        // The library knows of one signature: the reading does not agree, so the file is changed after signing.
        expect(agreesWithLibrary(reading, 1)).toBe(false);
        expect(pdfSignedToTheEnd(pdf.bytes, 1)).toBe(false);
        // Should the library count it, the server knows of one signature only (checkPrevious below).
        expect(pdfSignedToTheEnd(pdf.bytes, 2)).toBe(true);
    });

    describe("the validation data of a long-term signature (B-LT)", () => {
        it("may follow the signed bytes", () => {
            expect(pdfSignedToTheEnd(new PdfBuilder().sign().validationData().bytes, 1)).toBe(true);
            expect(
                pdfSignedToTheEnd(new PdfBuilder().sign().validationData("5 0 obj\n<< /Producer (IIT) /ModDate (D:2026) >>\nendobj\n").bytes, 1),
            ).toBe(true);
            expect(pdfSignedToTheEnd(new PdfBuilder().sign().validationData().validationData().bytes, 1)).toBe(true);
        });

        it("changes nothing else", () => {
            const changed = (extra: string) => pdfSignedToTheEnd(new PdfBuilder().sign().validationData(extra).bytes, 1);
            const pdf = new PdfBuilder().sign();
            expect(pdfSignedToTheEnd(pdf.update(pdf.catalog()).bytes, 1), "no store").toBe(false);
            expect(changed("1 0 obj\n<< /Type /Catalog /Pages 99 0 R /DSS 9 0 R >>\nendobj\n"), "other pages").toBe(false);
            expect(changed("2 0 obj\n<< /Type /Pages /Kids [3 0 R 30 0 R] /Count 2 >>\nendobj\n"), "the page tree").toBe(false);
            expect(changed("30 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n"), "a page").toBe(false);
            expect(changed(changedPage), "the page's content").toBe(false);
            expect(changed("30 0 obj\n<< /Type /Annot /Subtype /FreeText /Contents (900) >>\nendobj\n"), "an annotation").toBe(false);
            expect(changed("30 0 obj\n<< /Subtype /Square /Rect [0 0 50 50] >>\nendobj\n"), "a drawing without a type").toBe(false);
            expect(changed("30 0 obj\n<< /FT /Sig /T (x) /Rect [0 0 0 0] >>\nendobj\n"), "a field").toBe(false);
            expect(changed("5 0 obj\n<< /Producer (IIT) /OpenAction 7 0 R >>\nendobj\n"), "more than the information").toBe(false);
            expect(changed("30 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 9 >>\nstream\n4 0 <<>>\nendstream\nendobj\n"), "an object stream").toBe(
                false,
            );
        });

        it("defines no object the signed version knows or refers to", () => {
            const written = new PdfBuilder().sign().validationData("3 0 obj\n<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>\nendobj\n");
            expect(pdfSignedToTheEnd(written.bytes, 1), "an object of the signed version written again").toBe(false);

            // Below the size of the signed version: an object kept in a compressed object stream, written again.
            const compressed = new PdfBuilder();
            compressed.size = 12;
            compressed.text = compressed.text.replace("/Size 6", "/Size 12");
            compressed.sign();
            const hidden = compressed.validationData("7 0 obj\n<< /Length 3 >>\nstream\n900\nendstream\nendobj\n");
            expect(pdfSignedToTheEnd(hidden.bytes, 1), "a compressed object of the signed version").toBe(false);

            // A reference the signed version already holds: a viewer follows it to what the update defines.
            const dangling = new PdfBuilder("BT /X1 Do ET");
            dangling.text = dangling.text.replace("/Contents 4 0 R >>", "/Contents 4 0 R /Resources << /XObject << /X1 40 0 R >> >> >>");
            dangling.sign();
            const drawn = dangling.validationData("40 0 obj\n<< /Subtype /Form /BBox [0 0 595 842] /Length 3 >>\nstream\n900\nendstream\nendobj\n");
            expect(pdfSignedToTheEnd(drawn.bytes, 1), "a dangling reference").toBe(false);
        });

        it("keeps the trailer's catalog", () => {
            const pdf = new PdfBuilder().sign().validationData();
            expect(pdfSignedToTheEnd(bytes(pdf.text.replace(/\/Root 1 0 R(?![\s\S]*\/Root 1 0 R)/, "/Root 9 0 R")), 1)).toBe(false);
        });
    });

    describe("the document time-stamps of PAdES B-LTA", () => {
        it("are no signers and may follow the signed bytes with validation data before and after them", () => {
            const pdf = new PdfBuilder().sign().validationData().stamp();
            expect(readPdfSignatures(pdf.bytes)).toEqual({ signatures: 1, timeStamps: 1, signedToTheEnd: true });
            expect(pdfSignedToTheEnd(pdf.bytes, 1), "the library leaves time-stamps out").toBe(true);
            expect(pdfSignedToTheEnd(pdf.bytes, 2), "the library counts them").toBe(true);
            expect(pdfSignedToTheEnd(pdf.bytes, 3)).toBe(false);

            expect(pdfSignedToTheEnd(new PdfBuilder().sign().stamp().bytes, 1), "without validation data").toBe(true);
            expect(pdfSignedToTheEnd(new PdfBuilder().sign().validationData().stamp().validationData().bytes, 1), "data after it").toBe(true);
            const two = new PdfBuilder().sign().validationData().stamp().validationData().stamp().bytes;
            expect(pdfSignedToTheEnd(two, 1), "two, left out").toBe(true);
            expect(pdfSignedToTheEnd(two, 3), "two, counted").toBe(true);
            expect(pdfSignedToTheEnd(two, 2), "one of two counted").toBe(false);
        });

        it("of two signers keep both counted", () => {
            const pdf = new PdfBuilder().sign().validationData().stamp().sign().validationData().stamp();
            expect(readPdfSignatures(pdf.bytes)).toEqual({ signatures: 2, timeStamps: 2, signedToTheEnd: true });
            expect(pdfSignedToTheEnd(pdf.bytes, 2)).toBe(true);
            expect(pdfSignedToTheEnd(pdf.bytes, 4)).toBe(true);
            expect(pdfSignedToTheEnd(pdf.bytes, 3)).toBe(false);
        });

        it("change nothing the signed version shows", () => {
            const stamped = (options: SignatureOptions) => pdfSignedToTheEnd(new PdfBuilder().sign().validationData().stamp(options).bytes, 2);
            expect(stamped({}), "the time-stamp alone").toBe(true);
            expect(stamped({ extra: changedPage }), "the page's content").toBe(false);
            expect(stamped({ widget: "/Rect [10 10 200 60] /F 4" }), "a visible widget").toBe(false);
            expect(stamped({ widget: "/Rect [10 10 200 60] /F 6" }), "a hidden widget").toBe(true);
            expect(stamped({ extra: "40 0 obj\n<< /Type /Annot /Subtype /Stamp /Rect [0 0 50 50] >>\nendobj\n" }), "a drawing").toBe(false);
            const withCatalog = (catalog: (written: string) => string) => {
                const pdf = new PdfBuilder().sign().validationData();
                return pdfSignedToTheEnd(pdf.stamp({ extra: catalog(pdf.catalog()) }).bytes, 2);
            };
            expect(
                withCatalog((c) => c),
                "the catalog as it was",
            ).toBe(true);
            expect(
                withCatalog((c) => c.replace(" >>", " /OpenAction 4 0 R >>")),
                "an action of the catalog",
            ).toBe(false);
            expect(
                withCatalog((c) => c.replace(/\/AcroForm \d+ 0 R/, "/AcroForm << /Fields [] /XFA 4 0 R >>")),
                "another form",
            ).toBe(false);
            expect(stamped({ extra: "40 0 obj\n<< /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>\nendobj\n" }), "a second signature").toBe(false);
        });

        it("must be document time-stamps", () => {
            const claimed = (kind: string) => new PdfBuilder().sign().validationData().stamp({ kind }).bytes;
            expect(readPdfSignatures(claimed("/Type /Sig /SubFilter /ETSI.RFC3161")).signedToTheEnd, "of the type of a signature").toBe(false);
            expect(readPdfSignatures(claimed("/Type /DocTimeStamp /SubFilter /ETSI.CAdES.detached")).signedToTheEnd, "of another sub-filter").toBe(
                false,
            );
            expect(readPdfSignatures(claimed("/SubFilter /ETSI.RFC3161")).signedToTheEnd, "without a type").toBe(true);
        });

        it("cover their whole update and leave no change before it", () => {
            // An update nobody signed, then a time-stamp over everything: the change is no validation data.
            expect(pdfSignedToTheEnd(new PdfBuilder().sign().update(changedPage).stamp().bytes, 2)).toBe(false);
            expect(pdfSignedToTheEnd(bytes(`${new PdfBuilder().sign().stamp().text}% added later`), 2)).toBe(false);
        });
    });
});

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

    it("accepts a signed PDF that starts with the document, holds the known signatures and is signed to its end", () => {
        expect(() => checkPrevious("PAdES", pdf.bytes, document, 1, reader({ pdf: 1 }))).not.toThrow();
    });

    it("refuses a version with another number of signatures than the server knows of", () => {
        expect(() => checkPrevious("PAdES", pdf.bytes, document, 2, reader({ pdf: 2 }))).toThrow(signatureCountMismatch);
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 3 }))).toThrow(signatureCountMismatch);
        expect(() => checkPrevious("AsicE", bytes("zip"), document, 1, reader({ asic: 0 }))).toThrow(signatureCountMismatch);
    });

    it("refuses a count the library could not give", () => {
        const broken: SignedVersionReader = { ...reader({}), pdfSignatures: () => undefined as unknown as number };
        expect(() => checkPrevious("PAdES", pdf.bytes, document, 1, broken)).toThrow(signatureCountMismatch);
    });

    it("refuses a PDF whose signatures the library counts otherwise", () => {
        expect(() => checkPrevious("PAdES", pdf.bytes, document, 1, reader({ pdf: 2 }))).toThrow(otherDocument);
    });

    it("refuses a signature dictionary added in an update nobody signed (R6-N01)", () => {
        const forged = new PdfBuilder().sign();
        const n = forged.size;
        forged.size = n + 1;
        forged.text = sealed(
            `${forged.text}${changedPage}${n} 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached /ByteRange ${placeholder} /Contents ${signatureValue} /M (D:20261208120000+02'00') >>\nendobj\n${forged.trailer()}`,
        );
        // The library does not count it: one more signature than the server knows of.
        expect(() => checkPrevious("PAdES", forged.bytes, document, 1, reader({ pdf: 1 }))).toThrow(signatureCountMismatch);
        // Nor when the server's count is raised to it: the library still knows one.
        expect(() => checkPrevious("PAdES", forged.bytes, document, 2, reader({ pdf: 1 }))).toThrow(otherDocument);
        // The library counts it: the server knows of one only.
        expect(() => checkPrevious("PAdES", forged.bytes, document, 1, reader({ pdf: 2 }))).toThrow(signatureCountMismatch);
    });

    it("counts no document time-stamp as a signer, whether or not the library does", () => {
        const stamped = new PdfBuilder().sign().validationData().stamp();
        expect(() => checkPrevious("PAdES", stamped.bytes, document, 1, reader({ pdf: 1 }))).not.toThrow();
        expect(() => checkPrevious("PAdES", stamped.bytes, document, 1, reader({ pdf: 2 }))).not.toThrow();
        expect(() => checkPrevious("PAdES", stamped.bytes, document, 2, reader({ pdf: 2 }))).toThrow(signatureCountMismatch);

        const twice = new PdfBuilder().sign().validationData().stamp().sign().validationData().stamp();
        expect(() => checkPrevious("PAdES", twice.bytes, document, 2, reader({ pdf: 4 }))).not.toThrow();
    });

    it("refuses a signed PDF of another document", () => {
        const other = new PdfBuilder("BT (other) Tj ET").sign();
        expect(() => checkPrevious("PAdES", other.bytes, document, 1, reader({ pdf: 1 }))).toThrow(otherDocument);
    });

    it("refuses a signed PDF changed after its last signature", () => {
        const changed = new PdfBuilder().sign().update(changedPage);
        expect(() => checkPrevious("PAdES", changed.bytes, document, 1, reader({ pdf: 1 }))).toThrow(otherDocument);
    });

    it("refuses a signed PDF shorter than the document", () => {
        expect(() => checkPrevious("PAdES", bytes("%PDF"), document, 0, reader({ pdf: 0 }))).toThrow(otherDocument);
    });

    it("checks the document inside an enveloped CAdES container", () => {
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 1 }, document))).not.toThrow();
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 1, reader({ cades: 1 }, bytes("%PDF-1.7 other")))).toThrow(
            otherDocument,
        );
    });

    it("checks a detached CAdES signature and an ASiC-E container by the count only", () => {
        expect(() => checkPrevious("CAdES", bytes("p7s"), document, 2, reader({ cades: 2 }, null))).not.toThrow();
        expect(() => checkPrevious("AsicE", bytes("zip"), document, 1, reader({ asic: 1 }))).not.toThrow();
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
