import { describe, expect, it } from "vitest";
import {
    bytes,
    claimedTime,
    compressedDocument,
    flate,
    offsetsOf,
    pad,
    PdfBuilder,
    placeholder,
    sealed,
    signatureValue,
    type SignatureOptions,
    type StreamEntry,
} from "@/test/pdf";
import { agreesWithLibrary, pdfSignedToTheEnd, readPdfSignatures } from "./pdfSignatures";
import { PdfBudget, PdfFile, type PdfLimits, pdfLimits } from "./pdfStructure";

/** A page whose content was changed after signing. */
const changedPage = "4 0 obj\n<< /Length 14 >>\nstream\nBT (900) Tj ET\nendstream\nendobj\n";

/**
 * What the reading says of a PDF: signed to the end, changed after its newest signature, or unreadable.
 * @param pdf The PDF.
 * @param limits The limits of the reading.
 * @returns The verdict.
 */
async function verdict(pdf: PdfBuilder | Uint8Array, limits?: PdfLimits): Promise<"signed" | "changed" | "unreadable"> {
    const reading = await readPdfSignatures(pdf instanceof PdfBuilder ? pdf.bytes : pdf, limits);
    if (!reading.readable) {
        return "unreadable";
    }

    return reading.signedToTheEnd ? "signed" : "changed";
}

/**
 * A signature dictionary written exactly like a signer's, in an update nobody signed.
 * @param n Its object number.
 * @returns The object.
 */
const forgedSignature = (n: number) =>
    `${n} 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached /ByteRange ${placeholder} /Contents ${signatureValue} /M (${claimedTime}) >>\nendobj\n`;

describe("readPdfSignatures and pdfSignedToTheEnd", () => {
    it("are true when the newest signature covers the file to its end", async () => {
        const pdf = new PdfBuilder().sign();
        expect(await readPdfSignatures(pdf.bytes)).toEqual({
            readable: true,
            signatures: 1,
            timeStamps: 0,
            signedToTheEnd: true,
            signingTimes: [claimedTime],
        });
        expect(await pdfSignedToTheEnd(pdf.bytes, 1)).toBe(true);
    });

    it("is false for an update after the signature, and for bytes that are no update at all", async () => {
        expect(await verdict(new PdfBuilder().sign().update(changedPage))).toBe("changed");
        expect(await pdfSignedToTheEnd(new PdfBuilder().sign().update(changedPage).bytes, 1)).toBe(false);

        const appended = bytes(`${new PdfBuilder().sign().text}% added later`);
        expect(await verdict(appended)).toBe("unreadable");
        expect(await pdfSignedToTheEnd(appended, 1)).toBe(false);
    });

    it("is false for a PDF without signatures", async () => {
        const pdf = new PdfBuilder();
        expect(await readPdfSignatures(pdf.bytes)).toEqual({
            readable: true,
            signatures: 0,
            timeStamps: 0,
            signedToTheEnd: false,
            signingTimes: [],
        });
        expect(await pdfSignedToTheEnd(pdf.bytes, 0)).toBe(false);
    });

    it("takes the signature that reaches furthest when there are several", async () => {
        const pdf = new PdfBuilder().sign().sign();
        expect((await readPdfSignatures(pdf.bytes)).signatures).toBe(2);
        expect(await pdfSignedToTheEnd(pdf.bytes, 2)).toBe(true);
        expect(await pdfSignedToTheEnd(pdf.update(changedPage).bytes, 2)).toBe(false);
    });

    it("counts no dictionary whose byte range is no signature's", async () => {
        // A range that does not start at 0, or that leaves out anything but a hex string: no signature, though the
        // library may still be asked for the time it claims.
        const moved = await readPdfSignatures(new PdfBuilder().sign({ start: 5 }).bytes);
        expect(moved).toMatchObject({ readable: true, signatures: 0, signedToTheEnd: false, signingTimes: [claimedTime] });
        expect((await readPdfSignatures(new PdfBuilder().sign({ gap: "(not hex)" }).bytes)).signatures).toBe(0);
        expect(await pdfSignedToTheEnd(new PdfBuilder().sign({ gap: "<3082 abcd\n00>" }).bytes, 1)).toBe(true);

        // A range that reaches past the file.
        const pdf = new PdfBuilder().sign();
        const range = /\[0 (\d{10}) (\d{10}) (\d{10})\]/.exec(pdf.text) ?? [""];
        const longer = pdf.text.replace(range[0], `[0 ${range[1]} ${range[2]} ${pad(Number(range[3]) + 1)}]`);
        expect(await readPdfSignatures(bytes(longer))).toMatchObject({ readable: true, signatures: 0 });
    });

    it("decodes names as a viewer does", async () => {
        const pdf = new PdfBuilder().sign({ kind: "/T#79pe /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached" });
        expect(await readPdfSignatures(pdf.bytes)).toMatchObject({ readable: true, signatures: 1, signedToTheEnd: true });
    });

    it("never takes a signature dictionary the library does not count, however exactly it imitates one (R6-N01)", async () => {
        // An update nobody signed changes the page and adds a dictionary written exactly like the signer's, its range
        // reaching the end of the file: read alone, the file looks signed to the end.
        const pdf = new PdfBuilder().sign();
        const n = pdf.size++;
        pdf.update(changedPage + forgedSignature(n));
        pdf.text = sealed(pdf.text);
        const reading = await readPdfSignatures(pdf.bytes);
        expect(reading).toMatchObject({ readable: true, signatures: 2, timeStamps: 0, signedToTheEnd: true });

        // The library knows of one signature: the reading does not agree, so the file is changed after signing.
        expect(agreesWithLibrary(reading, 1)).toBe(false);
        expect(await pdfSignedToTheEnd(pdf.bytes, 1)).toBe(false);
        // Should the library count it, the server knows of one signature only (checkPrevious).
        expect(await pdfSignedToTheEnd(pdf.bytes, 2)).toBe(true);
    });

    it("agrees with no count when the structure could not be read", () => {
        const unreadable = { readable: false, signatures: 0, timeStamps: 0, signedToTheEnd: false, signingTimes: [] };
        expect(agreesWithLibrary(unreadable, 0)).toBe(false);
        expect(agreesWithLibrary({ ...unreadable, readable: true }, 0)).toBe(true);
        expect(agreesWithLibrary({ ...unreadable, readable: true }, "0")).toBe(false);
    });

    describe("the validation data of a long-term signature (B-LT)", () => {
        it("may follow the signed bytes", async () => {
            expect(await verdict(new PdfBuilder().sign().validationData())).toBe("signed");
            expect(
                await verdict(new PdfBuilder().sign().validationData("5 0 obj\n<< /Producer (IIT) /ModDate (D:2026) >>\nendobj\n")),
            ).toBe("signed");
            expect(await verdict(new PdfBuilder().sign().validationData().validationData())).toBe("signed");

            // The catalog written again with nothing changed changes nothing (as on the server).
            const pdf = new PdfBuilder().sign();
            expect(await verdict(pdf.update(pdf.catalog()))).toBe("signed");
        });

        it("changes nothing else", async () => {
            const changed = (extra: string) => verdict(new PdfBuilder().sign().validationData(extra));
            expect(
                await verdict(new PdfBuilder().sign().update("1 0 obj\n<< /Type /Catalog /Pages 99 0 R /AcroForm 8 0 R >>\nendobj\n")),
                "other pages",
            ).toBe("changed");
            expect(await changed("2 0 obj\n<< /Type /Pages /Kids [3 0 R 30 0 R] /Count 2 >>\nendobj\n"), "the page tree").toBe("changed");
            expect(await changed("30 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n"), "a page").toBe("changed");
            expect(await changed("30 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"), "a catalog").toBe("changed");
            expect(await changed("30 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"), "a page tree").toBe("changed");
            expect(await changed(changedPage), "the page's content").toBe("changed");
            expect(await changed("30 0 obj\n<< /Type /Annot /Subtype /FreeText /Contents (900) >>\nendobj\n"), "an annotation").toBe(
                "changed",
            );
            expect(await changed("30 0 obj\n<< /Subtype /Square /Rect [0 0 50 50] >>\nendobj\n"), "a drawing without a type").toBe(
                "changed",
            );
            expect(await changed("30 0 obj\n<< /FT /Sig /T (x) /Rect [0 0 0 0] >>\nendobj\n"), "a field").toBe("changed");
            expect(await changed("30 0 obj\n<< /Type /Sig /Contents <00> >>\nendobj\n"), "a signature").toBe("changed");
            expect(await changed("5 0 obj\n<< /Producer (IIT) /OpenAction 7 0 R >>\nendobj\n"), "more than the information").toBe(
                "changed",
            );
            expect(await changed("5 0 obj\n<< /Producer /IIT >>\nendobj\n"), "the information's producer as no string").toBe("changed");
            expect(await changed("5 0 obj\n<< /Length 0 >>\nstream\n\nendstream\nendobj\n"), "the information as a stream").toBe("changed");
        });

        it("defines no object the signed version knows or refers to", async () => {
            const written = new PdfBuilder().sign().validationData("3 0 obj\n<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>\nendobj\n");
            expect(await verdict(written), "an object of the signed version written again").toBe("changed");

            // An object of the signed version kept in a compressed object stream, written again.
            const compressed = compressedDocument().sign().validationData("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            expect(await verdict(compressed), "a compressed object of the signed version").toBe("changed");

            // A reference the signed version already holds: a viewer follows it to what the update defines.
            const dangling = new PdfBuilder(undefined, " /Names 40 0 R").sign();
            dangling.validationData("40 0 obj\n<< /Subtype /Form /BBox [0 0 595 842] /Length 3 >>\nstream\n900\nendstream\nendobj\n");
            expect(await verdict(dangling), "a dangling reference").toBe("changed");
        });

        it("keeps the trailer's catalog", async () => {
            const pdf = new PdfBuilder().sign().validationData();
            expect(await verdict(bytes(pdf.text.replace(/\/Root 1 0 R(?![\s\S]*\/Root 1 0 R)/, "/Root 9 0 R")))).toBe("changed");
        });

        it("reads every value a viewer reads: escapes, octal codes, hexadecimal strings, numbers, booleans", async () => {
            const information =
                "5 0 obj\n<< /Producer (I\\(I\\)T \\n\\r\\t\\b\\f\\\\ \\101\\1\\12 \\\n(nested) end\r\n) /ModDate <4> /Creator <49 49 54> >>\nendobj\n";
            expect(await verdict(new PdfBuilder().sign().validationData(information))).toBe("signed");

            // The catalog of the validation data compared with the signed one value by value (the replacements keep every
            // offset of the file).
            const catalog = " /OpenAction [3 0 R /XYZ null 1.50 -2.0 true false] /PageMode /UseNone /Lang (uk) /ID <0aFF>";
            const pdf = new PdfBuilder(undefined, catalog).sign().validationData();
            const last = /1\.50 -2\.0 true false(?![\s\S]*1\.50 -2\.0)/;
            expect(await verdict(pdf)).toBe("signed");
            expect(await verdict(bytes(pdf.text.replace(last, "1.50 -2.0 true true ")))).toBe("changed");
            expect(await verdict(bytes(pdf.text.replace(last, "1.5 -2    true false"))), "the same numbers written otherwise").toBe(
                "signed",
            );
            expect(await verdict(bytes(pdf.text.replace(last, "1.50 -2.1 true false")))).toBe("changed");
        });
    });

    describe("the document time-stamps of PAdES B-LTA", () => {
        it("are no signers and may follow the signed bytes with validation data before and after them", async () => {
            const pdf = new PdfBuilder().sign().validationData().stamp();
            expect(await readPdfSignatures(pdf.bytes)).toMatchObject({
                readable: true,
                signatures: 1,
                timeStamps: 1,
                signedToTheEnd: true,
            });
            expect(await pdfSignedToTheEnd(pdf.bytes, 1), "the library leaves time-stamps out").toBe(true);
            expect(await pdfSignedToTheEnd(pdf.bytes, 2), "the library counts them").toBe(true);
            expect(await pdfSignedToTheEnd(pdf.bytes, 3)).toBe(false);

            expect(await pdfSignedToTheEnd(new PdfBuilder().sign().stamp().bytes, 1), "without validation data").toBe(true);
            expect(
                await pdfSignedToTheEnd(new PdfBuilder().sign().validationData().stamp().validationData().bytes, 1),
                "data after it",
            ).toBe(true);
            const two = new PdfBuilder().sign().validationData().stamp().validationData().stamp().bytes;
            expect(await pdfSignedToTheEnd(two, 1), "two, left out").toBe(true);
            expect(await pdfSignedToTheEnd(two, 3), "two, counted").toBe(true);
            expect(await pdfSignedToTheEnd(two, 2), "one of two counted").toBe(false);
        });

        it("of two signers keep both counted", async () => {
            const pdf = new PdfBuilder().sign().validationData().stamp().sign().validationData().stamp();
            expect(await readPdfSignatures(pdf.bytes)).toMatchObject({ signatures: 2, timeStamps: 2, signedToTheEnd: true });
            expect(await pdfSignedToTheEnd(pdf.bytes, 2)).toBe(true);
            expect(await pdfSignedToTheEnd(pdf.bytes, 4)).toBe(true);
            expect(await pdfSignedToTheEnd(pdf.bytes, 3)).toBe(false);
        });

        it("change nothing the signed version shows", async () => {
            const stamped = (options: SignatureOptions) => verdict(new PdfBuilder().sign().validationData().stamp(options));
            expect(await stamped({}), "the time-stamp alone").toBe("signed");
            expect(await stamped({ extra: changedPage }), "the page's content").toBe("changed");
            expect(await stamped({ widget: "/Rect [10 10 200 60] /F 4" }), "a widget that draws nothing").toBe("signed");
            expect(await stamped({ widget: "/Rect [10 10 200 60] /F 4 /AP << /N 40 0 R >>" }), "a visible widget").toBe("changed");
            expect(await stamped({ widget: "/Rect [10 10 200 60] /F 6 /AP << /N 40 0 R >>" }), "a hidden widget").toBe("signed");
            expect(await stamped({ widget: "/Rect [0 0 0 0] /F 132 /A << /S /JavaScript >>" }), "a widget with an action").toBe("changed");
            expect(await stamped({ extra: "40 0 obj\n<< /Type /Annot /Subtype /Stamp /Rect [0 0 50 50] >>\nendobj\n" }), "a drawing").toBe(
                "changed",
            );
            expect(
                await stamped({ extra: "40 0 obj\n<< /Type /Annot /Subtype /Widget /FT /Tx /Rect [0 0 0 0] >>\nendobj\n" }),
                "another field",
            ).toBe("changed");
            const withCatalog = async (catalog: (written: string) => string, extra = "") => {
                const pdf = new PdfBuilder().sign().validationData();
                return verdict(pdf.stamp({ extra: catalog(pdf.catalog()) + extra }));
            };
            expect(await withCatalog((c) => c), "the catalog as it was").toBe("signed");
            expect(await withCatalog((c) => c.replace(" >>", " /OpenAction 4 0 R >>")), "an action of the catalog").toBe("changed");
            expect(await withCatalog((c) => c.replace(/\/AcroForm \d+ 0 R/, "/AcroForm << /Fields [] /XFA 4 0 R >>")), "another form").toBe(
                "changed",
            );
            const copy = "40 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n";
            expect(await withCatalog((c) => c.replace("/Pages 2 0 R", "/Pages 40 0 R"), copy), "a copy of the page tree").toBe("signed");
            expect(
                await withCatalog((c) => c.replace("/Pages 2 0 R", "/Pages 40 0 R"), copy.replace("/Count 1", "/Count 2")),
                "another page tree",
            ).toBe("changed");
            expect(
                await stamped({ extra: "40 0 obj\n<< /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>\nendobj\n" }),
                "a second signature",
            ).toBe("changed");
        });

        it("must be document time-stamps", async () => {
            const claimed = (kind: string) => verdict(new PdfBuilder().sign().validationData().stamp({ kind }));
            expect(await claimed("/Type /Sig /SubFilter /ETSI.RFC3161"), "of the type of a signature").toBe("changed");
            expect(await claimed("/Type /DocTimeStamp /SubFilter /ETSI.CAdES.detached"), "of another sub-filter").toBe("changed");
            expect(await claimed("/SubFilter /ETSI.RFC3161"), "without a type").toBe("signed");
        });

        it("cover their whole update and leave no change before it", async () => {
            // An update nobody signed, then a time-stamp over everything: the change is no validation data.
            expect(await verdict(new PdfBuilder().sign().update(changedPage).stamp())).toBe("changed");
            expect(await verdict(bytes(`${new PdfBuilder().sign().stamp().text}% added later`))).toBe("unreadable");
        });
    });
});

describe("the reading through the cross-reference (R6-Q01, M25)", () => {
    it("refuses an object hidden in another stream's data that the update's cross-reference points at", async () => {
        // The certificate's data holds a definition of the page's content, and the cross-reference points there: a
        // viewer shows it, a reader that searched the text for objects would take it for a part of the certificate.
        const hidden = "\n4 0 obj\n<< /Length 14 >>\nstream\nBT (900) Tj ET\nendstream\nendobj";
        const pdf = new PdfBuilder().sign().validationData("", `CERT${hidden}`);
        const file = await PdfFile.read(pdf.bytes, pdf.bytes.length, new PdfBudget());
        expect(file.get(4)?.offset, "the viewer's page content").toBe(pdf.text.lastIndexOf("4 0 obj"));

        expect(await verdict(pdf)).toBe("unreadable");
        expect(await pdfSignedToTheEnd(pdf.bytes, 1)).toBe(false);

        // Not pointed at, it is nothing but data: no viewer reads it.
        const unlisted = new PdfBuilder().sign();
        const n = unlisted.size;
        unlisted.store = n;
        unlisted.size += 2;
        const objects =
            `${n} 0 obj\n<< /Type /DSS /Certs [${n + 1} 0 R] >>\nendobj\n` +
            `${n + 1} 0 obj\n<< /Length ${4 + hidden.length} >>\nstream\nCERT${hidden}\nendstream\nendobj\n${unlisted.catalog()}`;
        const entries = offsetsOf(objects, unlisted.text.length);
        expect(entries.has(4), "a text search finds the hidden definition").toBe(true);
        entries.delete(4);
        expect(await verdict(unlisted.update(objects, { entries }))).toBe("signed");
    });

    it("refuses a definition the cross-reference does not list, or lists elsewhere", async () => {
        // The page's content written again, but the update's cross-reference leaves it out: a text reader sees the change.
        const unlisted = new PdfBuilder().sign();
        expect(await verdict(unlisted.update(changedPage, { entries: new Map() }))).toBe("unreadable");

        // An object defined twice in one revision (the certificate's number written again).
        const twice = new PdfBuilder().sign();
        expect(await verdict(twice.validationData(`${twice.size + 1} 0 obj\n<< /Length 3 >>\nstream\n900\nendstream\nendobj\n`))).toBe(
            "unreadable",
        );

        // An entry of an object the revision does not define that points at another definition than the current one.
        const older = new PdfBuilder().sign();
        const page = older.text.indexOf("3 0 obj");
        expect(await verdict(older.update("", { entries: new Map([[3, page]]) }))).toBe("unreadable");

        // A revision whose /Prev is not the section before it.
        const prev = new PdfBuilder().sign().validationData();
        expect(await verdict(bytes(prev.text.replace(/\/Prev \d+(?![\s\S]*\/Prev)/, "/Prev 9")))).toBe("unreadable");
    });

    it("never counts a signature dictionary only a text search finds", async () => {
        // A certificate's data holds a dictionary written exactly like a signer's, its range reaching the end of the
        // file; no cross-reference lists it, so it is no object of the file and no signature.
        const pdf = new PdfBuilder().sign().validationData("", `CERT 99 0 obj ${forgedSignature(99).slice("99 0 obj\n".length)}`);
        pdf.text = sealed(pdf.text);
        const reading = await readPdfSignatures(pdf.bytes);
        expect(reading).toEqual({ readable: true, signatures: 1, timeStamps: 0, signedToTheEnd: true, signingTimes: [claimedTime] });
        expect(agreesWithLibrary(reading, 1)).toBe(true);
    });

    it("reads object streams and cross-reference streams", async () => {
        const pdf = compressedDocument().sign();
        expect(await readPdfSignatures(pdf.bytes)).toMatchObject({ readable: true, signatures: 1, timeStamps: 0, signedToTheEnd: true });
        expect(await verdict(compressedDocument().sign().validationData().stamp())).toBe("signed");

        // Validation data written in an object stream with a cross-reference stream (PNG predictor).
        const inStream = (third: string, listed = true) => {
            const signed = compressedDocument().sign();
            const s = signed.size;
            signed.store = s + 1;
            signed.size = s + 3;
            const catalog = signed.catalog().slice("1 0 obj\n".length, -"\nendobj\n".length);
            const inner = [`<< /Type /DSS /Certs [${s + 2} 0 R] >>`, catalog, third];
            let header = "";
            let body = "";
            const numbers = [s + 1, 1, 4];
            inner.forEach((object, index) => {
                header += `${numbers[index]} ${body.length} `;
                body += `${object}\n`;
            });
            const data = flate(header + body);
            const objects =
                `${s} 0 obj\n<< /Type /ObjStm /N 3 /First ${header.length} /Filter /FlateDecode /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n` +
                `${s + 2} 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n`;
            const offsets = offsetsOf(objects, signed.text.length);
            const entries = new Map<number, StreamEntry>([
                [s, [1, offsets.get(s) ?? 0, 0]],
                [s + 2, [1, offsets.get(s + 2) ?? 0, 0]],
                [s + 1, [2, s, 0]],
                [1, [2, s, 1]],
            ]);
            if (listed) {
                entries.set(4, [2, s, 2]);
            }

            return signed.reviseWithStream(objects, entries, { predictor: true });
        };
        expect(await verdict(inStream("<< /Changed true >>")), "an object of the signed version in the object stream").toBe("changed");
        expect(await verdict(inStream("<< /Changed true >>", false)), "an object the cross-reference does not list").toBe("unreadable");
    });

    it("reads validation data in an object stream", async () => {
        const signed = compressedDocument().sign();
        const s = signed.size;
        signed.store = s + 1;
        signed.size = s + 3;
        const catalog = signed.catalog().slice("1 0 obj\n".length, -"\nendobj\n".length);
        const header = `${s + 1} 0 1 ${`<< /Type /DSS /Certs [${s + 2} 0 R] >>\n`.length} `;
        const data = flate(`${header}<< /Type /DSS /Certs [${s + 2} 0 R] >>\n${catalog}\n`);
        const objects =
            `${s} 0 obj\n<< /Type /ObjStm /N 2 /First ${header.length} /Filter [/FlateDecode] /DecodeParms [null] /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n` +
            `${s + 2} 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n`;
        const offsets = offsetsOf(objects, signed.text.length);
        const pdf = signed.reviseWithStream(
            objects,
            new Map<number, StreamEntry>([
                [s, [1, offsets.get(s) ?? 0, 0]],
                [s + 2, [1, offsets.get(s + 2) ?? 0, 0]],
                [s + 1, [2, s, 0]],
                [1, [2, s, 1]],
            ]),
        );
        expect(await verdict(pdf)).toBe("signed");
        expect(await verdict(pdf.validationData().stamp())).toBe("signed");
    });

    it("reads a hybrid file and a cross-reference stream with predictors", async () => {
        const hybrid = compressedDocument({ hybrid: true });
        expect(await readPdfSignatures(hybrid.sign().validationData().bytes)).toMatchObject({
            readable: true,
            signatures: 1,
            signedToTheEnd: true,
        });

        const predicted = compressedDocument({ predictor: true }).sign();
        expect(await verdict(predicted)).toBe("signed");
        expect(await verdict(bytes(predicted.text.replace("/Columns 7", "/Columns 6"))), "a predictor of other rows").toBe("unreadable");
        expect(await verdict(bytes(predicted.text.replace("/Predictor 12", "/Predictor 2 "))), "a predictor the reader does not read").toBe(
            "unreadable",
        );
        expect(await verdict(bytes(predicted.text.replace("/FlateDecode", "/LZWDecode  "))), "a filter the reader does not read").toBe(
            "unreadable",
        );
    });

    it("decides nothing for an encrypted file", async () => {
        const pdf = new PdfBuilder().sign().update("", { trailer: " /Encrypt << /Filter /Standard >>" });
        expect(await readPdfSignatures(pdf.bytes)).toEqual({
            readable: false,
            signatures: 0,
            timeStamps: 0,
            signedToTheEnd: false,
            signingTimes: [],
        });
    });

    it("decides nothing for a structure it cannot read", async () => {
        expect(await verdict(bytes("%PDF-1.7\n")), "no startxref").toBe("unreadable");
        const pdf = new PdfBuilder().sign();
        expect(await verdict(bytes(pdf.text.replace(/startxref\n\d+\n%%EOF\n$/, "startxref\n99999999\n%%EOF\n"))), "outside the file").toBe(
            "unreadable",
        );
        expect(await verdict(bytes(pdf.text.replace(/\/Prev \d+/, `/Prev ${pdf.xref}`))), "a loop of /Prev").toBe("unreadable");
        expect(await verdict(new PdfBuilder().sign({ kind: "/Type /Sig /Type /Sig /SubFilter /ETSI.CAdES.detached" })), "a key twice").toBe(
            "unreadable",
        );

        const information = (producer: string) =>
            verdict(new PdfBuilder().sign().validationData(`5 0 obj\n<< /Producer ${producer} >>\nendobj\n`));
        expect(await information(")"), "an unexpected delimiter").toBe("unreadable");
        expect(await information("<4G>"), "a broken hexadecimal string").toBe("unreadable");
        expect(await information("1.2.3"), "a broken number").toBe("unreadable");
        expect(await information("/A#zz"), "a broken name").toBe("unreadable");
        expect(await information("/A#00"), "a NUL in a name").toBe("unreadable");
        expect(await information("[1 2"), "a value that does not end").toBe("unreadable");
        expect(await information("1 >> /Creator 2 ] >> % "), "a bracket that closes nothing").toBe("unreadable");
        expect(await information("endstream"), "an unknown keyword").toBe("unreadable");
    });

    it("stays within its limits", async () => {
        const signed = new PdfBuilder().sign();
        expect(await verdict(signed, pdfLimits)).toBe("signed");
        expect(await verdict(signed, { ...pdfLimits, maxValues: 10 }), "values").toBe("unreadable");
        expect(await verdict(signed, { ...pdfLimits, maxContainerItems: 2 }), "items").toBe("unreadable");
        expect(await verdict(signed, { ...pdfLimits, maxSections: 1 }), "sections").toBe("unreadable");
        expect(await verdict(signed, { ...pdfLimits, maxObjects: 3 }), "objects").toBe("unreadable");
        // Cross-reference entries are counted over every section of the reading (review R3-Q01), not per section.
        expect(await verdict(signed, { ...pdfLimits, maxXrefEntries: 3 }), "cross-reference entries").toBe("unreadable");
        expect(await verdict(new PdfBuilder(undefined, ` /Deep ${"[".repeat(70)}${"]".repeat(70)}`).sign()), "depth").toBe("unreadable");

        const many = new PdfBuilder(undefined, ` /Many [${Array.from({ length: 3000 }, (_, i) => i).join(" ")}]`).sign();
        expect(await verdict(many), "within the deadline").toBe("signed");
        expect(await verdict(many, { ...pdfLimits, deadline: -1 }), "past the deadline").toBe("unreadable");

        const compressed = compressedDocument().sign();
        expect(await verdict(compressed, { ...pdfLimits, maxStreamBytes: 16 }), "a stream inflated").toBe("unreadable");
        expect(await verdict(compressed, { ...pdfLimits, maxDecodedBytes: 16 }), "every stream inflated").toBe("unreadable");
        expect(await verdict(bytes(compressed.text.replace(/stream\nx/, "stream\ny"))), "broken compressed data").toBe("unreadable");
    });
});
