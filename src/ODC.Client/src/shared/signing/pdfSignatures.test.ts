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
    type RevisionOptions,
    sealed,
    signatureValue,
    type SignatureOptions,
    type StreamEntry,
} from "@/test/pdf";
import { form40, formDocument, informationCopy, regenerated, storeObjects } from "@/test/pdfParity";
import { agreesWithLibrary, pdfSignedToTheEnd, readPdfSignatures } from "./pdfSignatures";
import {
    PdfBudget,
    PdfFile,
    type PdfLimits,
    PdfParser,
    PdfStructureError,
    type PdfValue,
    collectReferences,
    pdfLimits,
    pdfTailLength,
    pushEach,
    same,
} from "./pdfStructure";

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

        // Not pointed at, it is nothing but data until a viewer rebuilds the cross-reference from the text of the file:
        // the update may not hide it (the defence in depth of reviews R6-A01 and R6-A02).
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
        expect(await verdict(unlisted.update(objects, { entries }))).toBe("unreadable");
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
        // file; no cross-reference lists it, so it is no object of the file and no signature. (With the header of an
        // object before it or `endobj` after it the update is refused: review R6-A01.)
        const forged = forgedSignature(99).slice("99 0 obj\n".length, -"endobj\n".length);
        const pdf = new PdfBuilder().sign().validationData("", `CERT ${forged}`);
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

describe("objects laid over one another (R3-V01)", () => {
    /**
     * A document with a second page written inside a literal string of a first one, the cross-reference listing both.
     * @param nested Whether the second page stands inside the first one's string (else after it).
     * @returns The builder.
     */
    const pages = (nested: boolean) => {
        const pdf = new PdfBuilder("");
        pdf.size = 8;
        const inner = "7 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X (content) >>\nendobj\n";
        const outer = nested
            ? `6 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X (\n${inner}) >>\nendobj\n`
            : `6 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X (content) >>\nendobj\n${inner}`;
        return pdf.revise(
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R 6 0 R 7 0 R] /Count 3 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n" +
                outer,
        );
    };

    it("refuses an entry that points inside another object", async () => {
        const nested = pages(true);
        const file = await PdfFile.read(nested.bytes, nested.bytes.length, new PdfBudget());
        expect(file.get(7), "the inner page alone").toBeDefined();
        expect(() => file.get(6), "the page that holds it").toThrow(PdfStructureError);
        expect(await verdict(nested.sign())).toBe("unreadable");

        expect(await verdict(pages(false).sign()), "the same pages one after another").toBe("signed");
    });

    it("builds each object of the file once for the whole reading", async () => {
        const pdf = new PdfBuilder().sign().validationData();
        // One array: the builder writes its bytes anew at every read, and the objects are kept for one file only.
        const bytes = pdf.bytes;
        const budget = new PdfBudget();
        const signedLength = pdf.text.lastIndexOf("%%EOF", pdf.text.lastIndexOf("%%EOF") - 1) + 6;
        const page = (await PdfFile.read(bytes, signedLength, budget)).get(3);
        expect((await PdfFile.read(bytes, bytes.length, budget)).get(3)).toBe(page);
        expect((await PdfFile.read(bytes, bytes.length, new PdfBudget())).get(3)).not.toBe(page);
    });

    it("counts the bytes of the strings and names it builds", async () => {
        const signed = new PdfBuilder().sign();
        expect(await verdict(signed)).toBe("signed");
        expect(await verdict(signed, { ...pdfLimits, maxStringBytes: 16 })).toBe("unreadable");
    });
});

describe("the startxref a viewer takes (R6-V01)", () => {
    /**
     * Validation data whose certificate's data holds a whole revision that changes the page's content: its definition,
     * a table listing it and a trailer whose /Prev is the file's table before.
     * @returns The builder and where the hidden revision's table stands.
     */
    const hiddenRevision = () => {
        const pdf = new PdfBuilder().sign();
        const n = pdf.size;
        pdf.store = n + 1;
        pdf.size = n + 2;
        const start = pdf.text.length;
        const data = (at: number) =>
            `4 0 obj\n<< /Length 14 >>\nstream\nBT (900) Tj ET\nendstream\nendobj\nxref\n4 1\n${pad(at)} 00000 n \n` +
            `trailer\n<< /Size ${pdf.size} /Prev ${pdf.xref} /Root 1 0 R /Info 5 0 R >>\n`;
        const header = `${n} 0 obj\n<< /Length ${data(0).length} >>\nstream\n`;
        const content = data(start + header.length);
        const xref = start + header.length + content.indexOf("xref\n");
        const objects = `${header}${content}\nendstream\nendobj\n${n + 1} 0 obj\n<< /Type /DSS /Certs [${n} 0 R] >>\nendobj\n${pdf.catalog()}`;
        const entries = offsetsOf(objects, start);
        entries.delete(4);
        pdf.update(objects, { entries });
        return { pdf, xref };
    };

    it("refuses a startxref in a comment after the signed bytes", async () => {
        const { pdf, xref } = hiddenRevision();
        const commented = bytes(`${pdf.text}% startxref ${xref}\n%%EOF\n`);

        // A viewer takes the last startxref and shows the hidden content.
        const viewer = await PdfFile.read(commented, commented.length, new PdfBudget());
        expect(viewer.get(4)?.offset).toBe(pdf.text.indexOf("4 0 obj", pdf.text.lastIndexOf("stream\n4 0 obj")));
        expect(await verdict(commented)).toBe("unreadable");

        // Without the comment only a viewer that rebuilds the cross-reference reaches it: the update may not hide it
        // either (the defence in depth of reviews R6-A01 and R6-A02).
        expect(await verdict(pdf)).toBe("unreadable");
    });

    it("refuses any other way of making a viewer take another startxref", async () => {
        const pdf = new PdfBuilder().sign().validationData();
        const last = pdf.text.lastIndexOf("startxref\n");
        const between = `${pdf.text.slice(0, last)}startxref % 9\n${pdf.text.slice(last + "startxref\n".length)}`;
        expect(await verdict(bytes(between)), "a comment between the keyword and its offset").toBe("unreadable");
        expect(await verdict(bytes(`${pdf.text}% the startxref is 9\n`)), "a comment naming it").toBe("unreadable");
        // Any other comment after the last %%EOF is refused too: the file ends as every viewer reads it (review R3-W03).
        expect(await verdict(bytes(`${pdf.text}% a comment\n`)), "another comment").toBe("unreadable");
        expect(await verdict(bytes(pdf.text.slice(0, -"%%EOF\n".length))), "the last %%EOF before the last startxref").toBe("unreadable");
    });
});

describe("lengths given by reference (R3-W01)", () => {
    /** The page's content. */
    const content = "BT (order) Tj ET";

    /**
     * A document whose page content (object 4) takes its length from other objects.
     * @param objects Object 4 and the objects its length names.
     * @returns The builder.
     */
    const withLengths = (objects: string) => {
        const pdf = new PdfBuilder("");
        pdf.size = 13;
        return pdf.revise(
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n" +
                objects,
        );
    };

    /** A content stream whose length is object 11. */
    const byEleven = `4 0 obj\n<< /Length 11 0 R >>\nstream\n${content}\nendstream\nendobj\n`;

    /** Lengths no viewer can read: a self-reference, a stream, a cycle of two, a cycle further on. */
    const broken: Record<string, string> = {
        "a length naming its own stream": `4 0 obj\n<< /Length 4 0 R >>\nstream\n${content}\nendstream\nendobj\n`,
        "a length that is a stream": `${byEleven}11 0 obj\n<< /Length 2 >>\nstream\n16\nendstream\nendobj\n`,
        "two streams naming each other's lengths": `${byEleven}11 0 obj\n<< /Length 4 0 R >>\nstream\n16\nendstream\nendobj\n`,
        "a cycle after a first length": `${byEleven}11 0 obj\n<< /Length 12 0 R >>\nstream\n16\nendstream\nendobj\n12 0 obj\n<< /Length 11 0 R >>\nstream\n16\nendstream\nendobj\n`,
    };

    it("refuses a length that names a stream, in the signed version, its signature's update and the update after it", async () => {
        for (const [name, objects] of Object.entries(broken)) {
            // The signed version's page content compared with its new definition in the validation data.
            expect(await verdict(withLengths(objects).sign().validationData(changedPage)), name).toBe("unreadable");
            // The update after the signature: its lengths must be written directly.
            expect(await verdict(new PdfBuilder().sign().validationData(objects)), `${name}, in the update`).toBe("unreadable");
            // The signature's own update read as the version the validation data follow.
            const signed = new PdfBuilder();
            signed.size = 13;
            expect(await verdict(signed.sign({ extra: objects }).validationData(changedPage)), `${name}, in the signature's update`).toBe(
                "unreadable",
            );
        }
    });

    it("reads a length that is an integer object", async () => {
        const integer = `${byEleven}11 0 obj\n16\nendobj\n`;
        expect(await verdict(withLengths(integer).sign().validationData())).toBe("signed");
        expect(await verdict(withLengths(integer).sign().validationData(changedPage))).toBe("changed");
        const signed = new PdfBuilder();
        signed.size = 13;
        expect(await verdict(signed.sign({ extra: integer }).validationData(changedPage))).toBe("changed");
    });
});

describe("the work of the rules and the revisions (R3-W02)", () => {
    it("counts every comparison against the deadline", () => {
        const entries = (): PdfValue => ({
            kind: "dictionary",
            entries: new Map(Array.from({ length: 100_000 }, (_, i) => [String(i), { kind: "number", value: i, integer: true }])),
        });
        expect(same(entries(), entries(), new PdfBudget())).toBe(true);
        expect(() => same(entries(), entries(), new PdfBudget({ ...pdfLimits, deadline: -1 }))).toThrow(PdfStructureError);
    });

    it("reads at most forty revisions after the signed version", async () => {
        const revised = (count: number) => {
            const pdf = new PdfBuilder().sign();
            for (let i = 0; i < count; i++) {
                pdf.validationData();
            }

            return pdf;
        };
        expect(await verdict(revised(39))).toBe("signed");
        expect(await verdict(revised(41))).toBe("unreadable");
        expect(await verdict(revised(4), { ...pdfLimits, maxRevisions: 3 })).toBe("unreadable");
    });
});

describe("the beginning and the end of the file (R3-W03)", () => {
    it("takes nothing but white space after the last %%EOF, and the last startxref within the last kilobyte", async () => {
        // After the validation data of a signature.
        const pdf = new PdfBuilder().sign().validationData();
        expect(await verdict(bytes(`${pdf.text}\n \r\n`))).toBe("signed");
        expect(await verdict(bytes(`${pdf.text}% a comment\n`)), "a comment").toBe("unreadable");
        expect(await verdict(bytes(`${pdf.text}%%EOF\n`)), "a second %%EOF").toBe("unreadable");
        expect(await verdict(bytes(`${pdf.text}${" ".repeat(pdfTailLength)}`)), "a startxref far from the end").toBe("unreadable");

        // In the update of a signature that covers the file to its end (the newest of two, R6-N01's way of writing one).
        const sealedWith = (tail: string) => {
            const signed = new PdfBuilder().sign();
            const n = signed.size++;
            signed.update(forgedSignature(n));
            return bytes(sealed(signed.text + tail));
        };
        expect(await verdict(sealedWith("\r\n"))).toBe("signed");
        expect(await verdict(sealedWith("% a comment\n")), "a comment the signature covers").toBe("unreadable");
        expect(await verdict(sealedWith(" ".repeat(pdfTailLength))), "a startxref the signature covers far from the end").toBe(
            "unreadable",
        );
    });

    it("needs the header at the first byte", async () => {
        const text = new PdfBuilder().sign().text;
        expect(await verdict(bytes(`\n%PDF-1.7${text.slice("%PDF-1.7\n".length)}`))).toBe("unreadable");
        expect(await verdict(bytes(`%XDF${text.slice(4)}`))).toBe("unreadable");
    });

    it("refuses a first object that calls the whole file linearized, and ignores one an update left behind", async () => {
        const length = "/L 0000000000";
        const linearized = () => {
            const pdf = new PdfBuilder("");
            pdf.size = 100;
            return pdf.revise(
                `99 0 obj\n<< /Linearized 1 ${length} /O 3 /E 0 /N 1 /T 0 /H [0 0] >>\nendobj\n` +
                    "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                    "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                    "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n",
            );
        };
        const document = linearized().text.length;
        const at = (pdf: PdfBuilder, value: number) => bytes(pdf.text.replace(length, `/L ${pad(value)}`));

        const signed = linearized().sign();
        expect(await verdict(at(signed, document)), "a linearization of the document before its signature").toBe("signed");
        expect(await verdict(at(signed, signed.text.length)), "the whole file, signed to its end").toBe("unreadable");
        const data = linearized().sign().validationData();
        expect(await verdict(at(data, data.text.length)), "the whole file, with validation data").toBe("unreadable");
    });

    it("reads the linearization's numbers in any form a viewer reads (R3-X02)", async () => {
        /**
         * A signed document whose first object is a linearization dictionary.
         * @param header The first object's header.
         * @param length Its /L, given the length of the whole file (as wide as every value the test writes).
         * @returns The file.
         */
        const signed = (header: string, length: (whole: number) => string) => {
            const width = "/L 0000000000";
            const pdf = new PdfBuilder("");
            pdf.size = 100;
            pdf.revise(
                `${header}\n<< /Linearized 1 ${width} /O 3 /E 0 /N 1 /T 0 /H [0 0] >>\nendobj\n` +
                    "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                    "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                    "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n",
            ).sign();
            const value = `/L ${length(pdf.text.length)}`.padEnd(width.length);
            expect(value).toHaveLength(width.length);
            return bytes(pdf.text.replace(width, value));
        };

        expect(await verdict(signed("99 0 obj", (whole) => `${whole}.0`)), "a length written as a real").toBe("unreadable");
        expect(await verdict(signed("99 0 obj", (whole) => `+${whole}`)), "a length with its sign").toBe("unreadable");
        expect(await verdict(signed("99 0 obj", (whole) => `${whole - 9}.0`)), "a real an update left behind").toBe("signed");
        // A real that is no whole number: PDFium truncates it, pdf.js takes the file for not linearized.
        expect(await verdict(signed("99 0 obj", (whole) => `${whole}.5`)), "a real PDFium truncates to the length").toBe("unreadable");
        expect(await verdict(signed("99 0 obj", (whole) => `${whole - 9}.5`)), "a real that is no whole number").toBe("unreadable");
        expect(await verdict(signed("99 0 obj", () => "7 0 R")), "a length by reference").toBe("unreadable");
        expect(await verdict(signed("99 0 obj", () => "(1)")), "a length as a string").toBe("unreadable");

        // A header pdf.js reads as integers (the cross-reference does not list the object, so only viewers that look
        // for a linearization read it).
        expect(await verdict(signed("99. 0 obj", (whole) => `${whole}`)), "a header of reals").toBe("unreadable");
        expect(await verdict(signed("99 0.0 obj", (whole) => `${whole}`)), "a generation written as a real").toBe("unreadable");
        expect(await verdict(signed("99. 0 obj", (whole) => `${whole - 9}`)), "a header of reals left behind").toBe("signed");
        expect(await verdict(signed("99 0 xbj", (whole) => `${whole}`)), "no object at all").toBe("signed");
        expect(await verdict(signed("", (whole) => `${whole}`)), "no header at all").toBe("signed");
    });

    it("ignores a linearization without its length", async () => {
        const pdf = new PdfBuilder("");
        pdf.size = 100;
        pdf.revise(
            "99 0 obj\n<< /Linearized 1 /O 3 >>\nendobj\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
                "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n",
        );
        expect(await verdict(pdf.sign())).toBe("signed");
    });
});

describe("what a reading keeps (R3-W04)", () => {
    it("counts values, strings, entries and references against one bound", async () => {
        const signed = new PdfBuilder().sign();
        expect(await verdict(signed, { ...pdfLimits, maxMemoryBytes: 2_000 })).toBe("unreadable");
        const data = new PdfBuilder().sign().validationData();
        expect(await verdict(data)).toBe("signed");
        expect(await verdict(data, { ...pdfLimits, maxReferences: 3 }), "references").toBe("unreadable");

        const padded = new PdfBuilder(undefined, ` /Pad (${"x".repeat(40_000)})`).sign();
        expect(await verdict(padded)).toBe("signed");
        expect(await verdict(padded, { ...pdfLimits, maxMemoryBytes: 40_000 })).toBe("unreadable");
    });

    it("refuses an object stream that claims more objects than its header holds", async () => {
        const pdf = compressedDocument();
        expect(await verdict(pdf.sign())).toBe("signed");
        const claimed = compressedDocument();
        claimed.text = claimed.text.replace("/Type /ObjStm /N 3", "/Type/ObjStm /N 30");
        expect(await verdict(claimed.sign())).toBe("unreadable");
    });
});

describe("the metadata of a document time-stamp's update (R3-V05)", () => {
    /** The namespace of RDF. */
    const rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /**
     * XMP metadata with a title, a modification date and a history.
     * @param date The modification date.
     * @param inDate What the date element holds after the date.
     * @param history The history (inside its sequence).
     * @returns The XML.
     */
    const xmp = (date: string, inDate = "", history = "") =>
        `<?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="${rdf}">` +
        `<rdf:Description rdf:about="" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:dc="http://purl.org/dc/elements/1.1/">` +
        `<dc:title><rdf:Alt><rdf:li xml:lang="x-default">Pay 100</rdf:li></rdf:Alt></dc:title><xmp:ModifyDate>${date}${inDate}</xmp:ModifyDate>` +
        `<xmpMM:History xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/" xmlns:stEvt="http://ns.adobe.com/xap/1.0/sType/ResourceEvent#"><rdf:Seq>${history}</rdf:Seq></xmpMM:History>` +
        `</rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end="w"?>`;

    /**
     * The metadata stream as object 6.
     * @param xml Its XML.
     * @param dictionary Its dictionary but the length.
     * @returns The object.
     */
    const metadata = (xml: string, dictionary = "/Type /Metadata /Subtype /XML") =>
        `6 0 obj\n<< ${dictionary} /Length ${xml.length} >>\nstream\n${xml}\nendstream\nendobj\n`;

    /**
     * Signs a document with metadata and time-stamps it with the metadata written again.
     * @param again The metadata of the time-stamp's update.
     * @returns The verdict.
     */
    const stamped = (again: string) => {
        const pdf = new PdfBuilder(undefined, " /Metadata 6 0 R");
        pdf.size = 7;
        return verdict(
            pdf
                .update(metadata(xmp("2026-12-01")))
                .sign()
                .validationData()
                .stamp({ extra: again }),
        );
    };

    it("may change only the dates, tools and history", async () => {
        expect(await stamped(metadata(xmp("2026-12-06"))), "a new date").toBe("signed");
        const saved = '<rdf:li rdf:parseType="Resource"><stEvt:action>saved</stEvt:action></rdf:li>';
        expect(await stamped(metadata(xmp("2026-12-06", "", saved))), "a history of saves").toBe("signed");
        expect(
            await stamped(metadata(xmp("2026-12-06", "", '<rdf:li><rdf:Description stEvt:action="saved"/></rdf:li>'))),
            "events as attributes",
        ).toBe("signed");
    });

    it("refuses a title nested inside a property that may change, and another dictionary", async () => {
        const title = '<dc:title><rdf:Alt><rdf:li xml:lang="x-default">Pay 900</rdf:li></rdf:Alt></dc:title>';
        expect(await stamped(metadata(xmp("2026-12-06", title))), "a title inside the date").toBe("changed");
        expect(
            await stamped(metadata(xmp("2026-12-06", "", '<rdf:li><rdf:Description stEvt:action="saved" dc:title="Pay 900"/></rdf:li>'))),
            "a title as an attribute of an event",
        ).toBe("changed");
        expect(await stamped(metadata(xmp("2026-12-06").replace("Pay 100", "Pay 900"))), "another title").toBe("changed");

        // A date or a tool is a property that may change only where properties stand: written inside the title, as an
        // element or an attribute, it is part of the title (review R3-V05, the nested case).
        const inTitle = (replacement: string) => metadata(xmp("2026-12-06").replace("Pay 100", replacement));
        expect(await stamped(inTitle("Pay 100<xmp:ModifyDate>Pay 900</xmp:ModifyDate>")), "a date element inside the title").toBe(
            "changed",
        );
        expect(
            await stamped(
                metadata(
                    xmp("2026-12-06").replace('<rdf:li xml:lang="x-default">', '<rdf:li xml:lang="x-default" xmp:CreatorTool="Pay 900">'),
                ),
            ),
            "a tool as an attribute inside the title",
        ).toBe("changed");
        expect(await stamped(metadata(xmp("2026-12-06"), "/Type /Metadata /Subtype /Other")), "another subtype").toBe("changed");
    });
});

describe("a number a newer section frees (R3-X01)", () => {
    /** A form XObject that paints white over the page and writes another sum. */
    const overlayContent = "1 g 0 0 595 842 re f BT (Pay 900) Tj ET";

    /** What an attacker's validation data define: the page's XObjects again, now with the overlay, and the overlay. */
    const redefined =
        "16 0 obj\n<< /X1 10 0 R /X2 17 0 R >>\nendobj\n" +
        `17 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 595 842] /Length ${overlayContent.length} >>\nstream\n${overlayContent}\nendstream\nendobj\n`;

    /**
     * A document whose page draws "Pay 100" through the XObject dictionary 16.
     * @returns The builder.
     */
    const document = () => {
        const pdf = new PdfBuilder("");
        pdf.size = 18;
        const content = "/X1 Do";
        const form = "BT (Pay 100) Tj ET";
        return pdf.revise(
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject 16 0 R >> /Contents 4 0 R >>\nendobj\n" +
                `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
                `10 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 595 842] /Length ${form.length} >>\nstream\n${form}\nendstream\nendobj\n` +
                "16 0 obj\n<< /X1 10 0 R >>\nendobj\n",
        );
    };

    /**
     * Frees numbers in an update of the document before it is signed.
     * @param free The generation of each freed number's row.
     * @returns The builder.
     */
    const freeing = (free: ReadonlyMap<number, number>) => document().update("", { entries: new Map(), free });

    it("reads a history that frees an object, and takes its definition after a signature for a change of it", async () => {
        for (const generation of [0, 1]) {
            // PDFium frees nothing for a row of a table, whatever its generation (review R6-Z05): for it the page still
            // shows 16, and the validation data's 16 paints "Pay 900"; the reading keeps 16 either way.
            const attack = freeing(new Map([[16, generation]]))
                .sign()
                .validationData(redefined);
            expect(await verdict(attack), `the attack, a free row of generation ${generation}`).toBe("changed");
            expect(await pdfSignedToTheEnd(attack.bytes, 1)).toBe(false);

            // A writer that freed a deleted object (an incremental save of Acrobat): the document is signed as usual.
            const signed = freeing(new Map([[16, generation]])).sign();
            expect(await verdict(signed), `the signed version alone, generation ${generation}`).toBe("signed");
            expect(await verdict(signed.validationData()), `its validation data, generation ${generation}`).toBe("signed");
            expect(await verdict(signed.sign()), `signed again, generation ${generation}`).toBe("signed");
        }

        // Without the free row 16 is an object of the signed version, which validation data may not define again.
        expect(await verdict(document().sign().validationData(redefined)), "the control").toBe("changed");
        expect(await verdict(document().sign().validationData()), "validation data alone").toBe("signed");
    });

    it("keeps the newest definition in use of a freed number", async () => {
        const pdf = document()
            .update("16 0 obj\n<< /X1 10 0 R /X3 10 0 R >>\nendobj\n")
            .update("", { entries: new Map(), free: new Map([[16, 1]]) })
            .sign();
        const file = await PdfFile.read(pdf.bytes, pdf.bytes.length, new PdfBudget());
        expect(file.inUse(16)).toBe(false);
        expect(file.everUsed(16)).toBe(true);
        const last = file.lastDefinition(16)?.value;
        expect(last?.kind === "dictionary" && last.entries.has("X3"), "the update's definition, not the first one").toBe(true);
        expect(file.everUsed(17)).toBe(false);
        expect(file.lastDefinition(17)).toBeUndefined();
        expect(file.lastDefinition(10)?.isStream, "an object in use").toBe(true);
        expect(await verdict(pdf), "the document").toBe("signed");
        expect(await verdict(pdf.validationData(redefined)), "the attack").toBe("changed");
    });

    it("takes a cross-reference stream that frees it alike", async () => {
        const pdf = () => document().reviseWithStream("", new Map<number, StreamEntry>([[16, [0, 0, 0]]]));
        expect(await verdict(pdf().sign()), "the document").toBe("signed");
        expect(await verdict(pdf().sign().validationData(redefined)), "the attack").toBe("changed");
    });

    it("reads the definition of a freed number in an object stream", async () => {
        /**
         * A document whose object stream 6 holds object 7 (and 8, when kept), then an update that frees 7.
         * @param kept Whether the object stream also holds an object still in use.
         * @param freeContainer Whether the update frees the object stream too.
         * @returns The builder.
         */
        const inStream = (kept: boolean, freeContainer = false) => {
            const pdf = new PdfBuilder("");
            const inner = kept ? ["<< /Unused true >>", "<< /Kept true >>"] : ["<< /Unused true >>"];
            let header = "";
            let body = "";
            inner.forEach((object, index) => {
                header += `${7 + index} ${body.length} `;
                body += `${object}\n`;
            });
            const data = flate(header + body);
            const objects =
                "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n" +
                `6 0 obj\n<< /Type /ObjStm /N ${inner.length} /First ${header.length} /Filter /FlateDecode /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n`;
            const entries = new Map<number, StreamEntry>(
                [...offsetsOf(objects, pdf.text.length)].map(([n, offset]) => [n, [1, offset, 0] as const]),
            );
            inner.forEach((_, index) => entries.set(7 + index, [2, 6, index]));
            pdf.size = 9;
            const free = new Map([[7, 0]]);
            if (freeContainer) {
                free.set(6, 0);
            }

            return pdf.reviseWithStream(objects, entries).update("", { entries: new Map(), free });
        };
        const again = "7 0 obj\n<< /Unused false >>\nendobj\n";

        for (const kept of [false, true]) {
            expect(await verdict(inStream(kept).sign()), `the document, kept ${kept}`).toBe("signed");
            expect(await verdict(inStream(kept).sign().validationData(again)), `defined again, kept ${kept}`).toBe("changed");
        }

        // An object stream freed with it: its definition cannot be read, so nothing may define it again.
        expect(await verdict(inStream(false, true).sign()), "the document, its object stream freed").toBe("signed");
        expect(await verdict(inStream(false, true).sign().validationData(again)), "defined again").toBe("unreadable");
    });

    it("keeps free a number no older section uses, and in use one an older section freed and a newer one defines", async () => {
        expect(
            await verdict(
                freeing(new Map([[17, 0]]))
                    .sign()
                    .validationData(),
            ),
            "a number nobody used",
        ).toBe("signed");

        const reused = freeing(new Map([[17, 0]]))
            .update("17 0 obj\n<< /Unused true >>\nendobj\n")
            .sign();
        expect(await verdict(reused), "a number defined after it was freed").toBe("signed");
        // It is in use now: validation data may not define it again.
        expect(await verdict(reused.validationData(redefined.slice(redefined.indexOf("17 0 obj")))), "written again").toBe("changed");
    });

    it("reads a hybrid file by its cross-reference stream, and refuses one whose table places an object otherwise", async () => {
        /**
         * The document with a hybrid update that writes object 17 in the file.
         * @param table What the update's table lists.
         * @param stream What its cross-reference stream lists, given where 17 stands.
         * @returns The document signed.
         */
        const hybridDocument = (table: (at: number) => RevisionOptions, stream: (at: number) => ReadonlyMap<number, StreamEntry>) => {
            const pdf = document();
            const objects = "17 0 obj\n<< /Unused true >>\nendobj\n";
            const start = pdf.text.length;
            const at = start + objects.length;
            const xref = pdf.xrefStream(pdf.size++, at, stream(start));
            return pdf.revise(objects + xref, { ...table(start), trailer: ` /XRefStm ${at}` }).sign();
        };

        /**
         * The verdict on {@link hybridDocument}.
         * @param table What the update's table lists.
         * @param stream What its cross-reference stream lists, given where 17 stands.
         * @returns The verdict.
         */
        const hybrid = (table: (at: number) => RevisionOptions, stream: (at: number) => ReadonlyMap<number, StreamEntry>) =>
            verdict(hybridDocument(table, stream));
        const inUse = (start: number) => new Map<number, StreamEntry>([[17, [1, start, 0]]]);

        expect(await hybrid((start) => ({ entries: new Map([[17, start]]) }), inUse), "both list it alike").toBe("signed");
        expect(
            await hybrid(
                () => ({ entries: new Map(), free: new Map([[17, 1]]) }),
                () => new Map<number, StreamEntry>([[17, [0, 0, 0]]]),
            ),
            "both free it",
        ).toBe("signed");
        // The table frees what its stream places, and nothing refers to the number: no viewer shows it (R6-A02).
        for (const generation of [0, 1, 65535]) {
            expect(
                await hybrid(() => ({ entries: new Map(), free: new Map([[17, generation]]) }), inUse),
                `the table frees it, generation ${generation}`,
            ).toBe("signed");
        }

        const freed = hybridDocument(() => ({ entries: new Map(), free: new Map([[17, 0]]) }), inUse);
        const file = await PdfFile.read(freed.bytes, freed.bytes.length, new PdfBudget());
        expect(file.inUse(17), "the stream's object").toBe(true);
        expect(await verdict(freed.validationData("17 0 obj\n<< /Unused false >>\nendobj\n")), "defined again").toBe("changed");

        // A table that places what its stream frees or places elsewhere: viewers would not read it alike.
        expect(
            await hybrid(
                (start) => ({ entries: new Map([[17, start]]) }),
                () => new Map<number, StreamEntry>([[17, [0, 0, 0]]]),
            ),
            "the stream frees it",
        ).toBe("unreadable");
        expect(
            await hybrid(
                (start) => ({ entries: new Map([[17, start]]) }),
                (start) => new Map<number, StreamEntry>([[17, [1, start + 1, 0]]]),
            ),
            "the stream places it elsewhere",
        ).toBe("unreadable");
    });

    it("takes as validation data only what the document security store reaches", async () => {
        const certificate = "40 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n";
        expect(await verdict(new PdfBuilder().sign().validationData(certificate)), "an object nothing names").toBe("changed");
        expect(
            await verdict(new PdfBuilder().sign().validationData(`${certificate}41 0 obj\n<< /Next 40 0 R >>\nendobj\n`)),
            "objects that name only each other",
        ).toBe("changed");

        // A store whose VRI entries name more objects, through objects of their own.
        const pdf = new PdfBuilder().sign();
        const n = pdf.size;
        pdf.store = n;
        pdf.size = n + 3;
        const store =
            `${n} 0 obj\n<< /Type /DSS /VRI ${n + 1} 0 R /Certs [${n + 2} 0 R] >>\nendobj\n` +
            `${n + 1} 0 obj\n<< /ABCD << /Cert [${n + 2} 0 R] /OCSP [${n + 2} 0 R 3 0 R] >> >>\nendobj\n` +
            `${n + 2} 0 obj\n<< /Length 4 >>\nstream\nOCSP\nendstream\nendobj\n`;
        expect(await verdict(pdf.update(store + pdf.catalog())), "a store and what it names").toBe("signed");
        expect(await verdict(pdf.validationData()), "and a store written after it").toBe("signed");
    });

    it("takes a copy of the document information nothing names, as the IIT library writes beside the store", async () => {
        const copy = (body: string): string => `40 0 obj\n${body}\nendobj\n`;
        expect(
            await verdict(new PdfBuilder().sign().validationData(copy("<< /CreationDate (D:20261213120000+02'00') /Producer (IIT) >>"))),
            "the producer and the date",
        ).toBe("signed");
        expect(
            await verdict(new PdfBuilder().sign().validationData(copy("<< /CreationDate (D:20261213120000+02'00') /Resources 3 0 R >>"))),
            "anything else in it",
        ).toBe("changed");
        expect(
            await verdict(new PdfBuilder().sign().validationData(copy("<< /Producer (IIT) /Length 4 >>\nstream\nq Q\nendstream"))),
            "a stream",
        ).toBe("changed");
    });
});

describe("what makes pdf.js rebuild the cross-reference (R6-A01, R6-A02)", () => {
    /** The update a viewer reads as the signed version's: validation data alone. */
    const followed = (pdf: PdfBuilder) => verdict(pdf.sign().validationData());

    it("reads every slot of the object streams, also those no entry names", async () => {
        const holding = (object: string, number = 30) => followed(compressedDocument({ more: [[number, object]] }));
        expect(await holding("<< /A 1 >>"), "a dictionary").toBe("signed");
        expect(await holding("null % a comment"), "a value and a comment").toBe("signed");
        for (const broken of ["<< /A [", "<< /A 1", "[ 1 2", ")", "(open", "<< >> << >>", "1 2", "", "% nothing", "endobj"]) {
            expect(await holding(broken), `a slot holding ${broken}`).toBe("unreadable");
        }

        // What an unnamed slot refers to is no reference of the file: nothing reads it.
        expect(await holding("<< /A 40 0 R /B 4 9 R >>"), "references of a slot nothing names").toBe("signed");
    });

    it("reads every slot of the signed version also when the validation data add no object (R6-D05)", async () => {
        // Only the catalog written again, with an empty store: no rule asks what the signed version refers to, so nothing
        // but the reading of the whole signed version (`isValidationData`) meets the slot.
        const stored = (object: string) => {
            const pdf = compressedDocument({ more: [[30, object]] }).sign();
            const catalog = pdf.catalog().replace(" >>\nendobj\n", " /DSS << >> >>\nendobj\n");
            expect(catalog, "the catalog with a store").toContain("/DSS");
            return verdict(pdf.update(catalog));
        };
        expect(await stored("<< /A [ ] >>"), "a whole slot (the control)").toBe("signed");
        expect(await stored("<< /A ["), "an array without its end").toBe("unreadable");
    });

    it("takes nothing but white space between an object stream's header and its first object", async () => {
        const gap = (text: string) => {
            const pdf = compressedDocument({ plain: true });
            pdf.text = pdf.text.replace(/(\/Type \/ObjStm \/N 3 \/First )(\d+)( \/Length )(\d+)( >>\nstream\n1 0 2 \d+ 3 \d+ )/, (...m) =>
                [m[1], String(Number(m[2]) + text.length), m[3], String(Number(m[4]) + text.length), m[5], text].join(""),
            );
            // The cross-reference stream after it moves on.
            const at = pdf.text.lastIndexOf("\n7 0 obj") + 1;
            const rows = pdf.xrefStream(
                7,
                at,
                new Map<number, StreamEntry>([
                    ...[0, 1, 2].map((index) => [index + 1, [2, 6, index]] as const),
                    ...[4, 5, 6].map((n) => [n, [1, pdf.text.indexOf(`\n${n} 0 obj`) + 1, 0]] as const),
                ]),
                { plain: true },
            );
            pdf.text = `${pdf.text.slice(0, at)}${rows.replace(/ \/Prev \d+/, "")}startxref\n${at}\n%%EOF\n`;
            pdf.xref = at;
            return followed(pdf);
        };
        expect(await gap(" \n "), "white space").toBe("signed");
        expect(await gap(") "), "a parenthesis").toBe("unreadable");
        expect(await gap("% a comment\n"), "a comment").toBe("unreadable");
    });

    it("refuses a free entry that names an object stream and the index of the number in it", async () => {
        // pdf.js compares the entry's numbers alone: 30 would be in use, the object at the index 3.
        const more = [[30, "<< /A 1 >>"]] as const;
        const free = (row: string) => ({ table: () => `xref\n${row}` });
        const signed = (row: string) => followed(compressedDocument({ more }).update("", free(row)));
        expect(await signed("30 1\n0000000006 00003 f \n"), "in the signed version").toBe("unreadable");
        expect(await signed("30 1\n0000000006 00002 f \n"), "another index").toBe("signed");
        expect(await signed("30 1\n0000000007 00003 f \n"), "no object stream").toBe("signed");

        // In the update after it, whatever the index.
        const after = (row: string) => verdict(compressedDocument({ more }).sign().update("", free(row)).stamp());
        expect(await after("30 1\n0000000006 00002 f \n"), "in the update").toBe("unreadable");
    });

    it("refuses a hybrid file whose table frees a number its stream places, when anything refers to it", async () => {
        const freeing = (number: number, more: readonly (readonly [number, string])[] = []) =>
            followed(compressedDocument({ hybrid: true, freed: new Map([[number, 0]]), more }));
        expect(await freeing(2), "the page tree").toBe("unreadable");
        // The signature's update wrote the catalog and the page again: its entries are the newest for every viewer.
        expect(await freeing(1), "the catalog, written again since").toBe("signed");
        expect(await freeing(3), "the page, written again since").toBe("signed");
        expect(await freeing(30), "a number neither places").toBe("signed");
        expect(await freeing(30, [[30, "<< /A 1 >>"]]), "a number the object stream holds, unplaced").toBe("signed");
    });

    it("needs a catalog and a page tree that are dictionaries", async () => {
        const replaced = (was: string, now: string) => {
            const pdf = new PdfBuilder();
            expect(now).toHaveLength(was.length);
            pdf.text = pdf.text.replace(was, now);
            return followed(pdf);
        };
        expect(await replaced("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "[ /Type /Pages /Kids [3 0 R] /Count 1   ]"), "an array").toBe(
            "unreadable",
        );
        // The catalog, by the same rule (R6-B01).
        const catalog = async (body: string) => {
            const pdf = new PdfBuilder("").revise(
                `1 0 obj\n${body}\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n`,
            );
            const file = await PdfFile.read(pdf.bytes, pdf.bytes.length, new PdfBudget());
            return () => {
                file.checkObjects();
            };
        };
        expect(await catalog("<< /Type /Catalog /Pages 2 0 R >>"), "a catalog").not.toThrow();
        expect(await catalog("[ /Type /Catalog /Pages 2 0 R ]"), "an array").toThrow(PdfStructureError);
        expect(await catalog("<< /Type /Catalog >>"), "no page tree").toThrow(PdfStructureError);
        expect(await catalog("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n)"), "a parenthesis after it").toThrow(PdfStructureError);

        // pdf.js reads the token after `endobj` with the object.
        const after = (token: string) => {
            const pdf = new PdfBuilder("");
            return followed(
                pdf.revise(
                    `1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n${token}\n` +
                        "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                        "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n",
                ),
            );
        };
        expect(await after("% a comment"), "a comment").toBe("signed");
        expect(await after("(a string with \\) and (pairs))"), "a string").toBe("signed");
        expect(await after("x".repeat(128)), "a long word").toBe("signed");
        // The number 0 for pdf.js: a sign or a point before a space, a tab, a line break, `(` or `<` (R6-B03). After a
        // sign it passes over line breaks: here the number of the next object follows them.
        for (const read of [
            "-1 .5",
            "+",
            "-",
            "- x",
            "+\tx",
            ". x",
            ".",
            "-(a)",
            "+<41>",
            ".<<",
            "--5",
            "-.5",
            "-\r\n5",
            "1.2.x",
            "5abc",
            `\u0001${"x".repeat(129)}`,
            `\u00e9${"x".repeat(129)}`,
        ]) {
            expect(await after(read), `the token ${JSON.stringify(read.slice(0, 5))}`).toBe("signed");
        }

        // What makes it give up: a NUL and a form feed are no white space there.
        for (const broken of [
            ")",
            "-x",
            "-\nx",
            "..5",
            "-+5",
            "--- 1",
            "-\u0000 5",
            ".\f5",
            "+/a",
            "-[",
            ".)",
            "->",
            "-% a comment",
            "x".repeat(129),
            `\u0001\u0001${"x".repeat(127)}`,
        ]) {
            expect(await after(broken), `the token ${JSON.stringify(broken.slice(0, 5))}`).toBe("unreadable");
        }

        // It reads two tokens after a trailer's dictionary with it.
        const trailed = (tokens: string) => {
            const pdf = new PdfBuilder();
            expect(pdf.text).toContain("\nstartxref\n");
            pdf.text = pdf.text.replace("\nstartxref\n", `\n${tokens}\nstartxref\n`);
            return followed(pdf);
        };
        expect(await trailed("% a comment"), "a comment after a trailer").toBe("signed");
        expect(await trailed(")"), "the first token after a trailer").toBe("unreadable");
        expect(await trailed("null )"), "the second").toBe("unreadable");
        expect(await trailed("null null )"), "the third").toBe("signed");

        // A token ends where pdf.js ends it: the second one of `1.2.x` is the broken `.x`.
        expect(await trailed("- ."), "two zeros").toBe("signed");
        expect(await trailed("1.2 x"), "a number and a word").toBe("signed");
        expect(await trailed("1.2.x"), "a number and a broken one").toBe("unreadable");
        expect(await trailed("- -"), "a sign before startxref").toBe("unreadable");
        expect(await trailed(`\u0001${"x".repeat(129)}`), "a control byte and a long word").toBe("unreadable");
    });

    it("takes a sign at the end for a number only at the end of the file (R6-B03)", () => {
        const ahead = (text: string, end: number) => {
            new PdfParser(bytes(text), 0, end, new PdfBudget()).checkReadAhead(1);
        };
        for (const text of ["-", "+", ".", "-.", "-\n"]) {
            expect(() => ahead(text, text.length), JSON.stringify(text)).not.toThrow();
            expect(() => ahead(`${text}5`, text.length), `${JSON.stringify(text)} before another byte`).toThrow(PdfStructureError);
        }
    });

    it("refuses an update that hides an object or a trailer, wherever it stands", async () => {
        const hiding = (certificate: string) => verdict(new PdfBuilder().sign().validationData("", certificate, false));
        for (const hidden of [
            "4 0 obj",
            "\r4\t0\n\fobj<<",
            "x-12\u00a0345 obj(",
            "endobj",
            "/endobj",
            "trailer<</Root 1 0 R>>",
            "trailer \n\u00a0<< ",
            "xref 0 0 trailer%\n<< >>",
            // White space after the word is enough, and a NUL is white space in every one of these (R3-B01).
            "trailer << /Root 1 0 R >>",
            "trailer \u0000<< /Root 1 0 R >>",
            "trailer \u0000\u0000<< /Root 1 0 R >>",
            "trailer\u0000<< /Root 1 0 R >>",
            "trailer\f<<",
            "trailer\r% a comment\n<< /Root 1 0 R >>",
            "trailer",
            "trailer < <",
            "trailer xref",
            "4\u0000 0 obj",
            "4 0\u0000obj",
            "4\u00000\u0000\u0000obj\u0000",
            "\u00004 0 obj",
            "endobj\u0000",
            "\u0000endobj",
        ]) {
            expect(await hiding(`CERT ${hidden} DATA`), JSON.stringify(hidden)).toBe("unreadable");
        }

        for (const harmless of [
            "4 0 object",
            "x4 0 obj",
            "4 x0 obj",
            "4 0obj",
            "40 obj",
            "endobjx",
            "xendobj",
            "trailers",
            "trailer-",
            "trailer<x>",
            "trailer/Root",
            "xref",
            "xref\u0000",
            "startxre",
            "4\u00000obj",
            "\u0000obj",
        ]) {
            expect(await hiding(`CERT ${harmless} DATA`), JSON.stringify(harmless)).toBe("signed");
        }

        // In a string, a name and a comment of the update's objects.
        const information = (producer: string) =>
            verdict(new PdfBuilder().sign().validationData(`5 0 obj\n<< /Producer ${producer} >>\nendobj\n`));
        expect(await information("(Word 4 0 object)"), "words in a string").toBe("signed");
        expect(await information("(Word \r4 0 obj)"), "an object in a string").toBe("unreadable");
        expect(await information("(Word) % endobj\n"), "an end in a comment").toBe("unreadable");
        expect(await information("(/XRef )"), "a cross-reference stream's type in an object").toBe("unreadable");
        expect(await information("(/XRefStm)"), "another name").toBe("signed");
    });

    it("looks for hidden objects in time linear in the update", async () => {
        // A megabyte of digits and white space before every `obj`: each byte is looked at a bounded number of times.
        const started = performance.now();
        const digits = `${"1".repeat(300_000)}${" ".repeat(300_000)}objx`.repeat(3);
        expect(await verdict(new PdfBuilder().sign().validationData("", digits, false))).toBe("signed");
        expect(performance.now() - started).toBeLessThan(5_000);
    });
});

describe("arrays of many items (R6-X03)", () => {
    it("are never spread into a call", () => {
        // Half a million arguments are past what any engine takes in one call (JavaScriptCore stops at 65 536).
        const reference: PdfValue = { kind: "reference", number: 7, generation: 0 };
        const kids: PdfValue = { kind: "array", items: Array.from({ length: 500_000 }, () => reference) };
        const references = new Set<number>();
        collectReferences({ kind: "dictionary", entries: new Map([["Kids", kids]]) }, references);
        expect([...references]).toEqual([7]);

        const list: number[] = [1];
        pushEach(list, new Array<number>(500_000).fill(2));
        expect(list).toHaveLength(500_001);
    });
});

describe("the last definitions of freed numbers (R6-Y01, R6-Y04)", () => {
    it("counts the references of a freed number's last definition", async () => {
        for (const generation of [0, 1]) {
            // The signed version frees 16, whose last definition names 40; validation data store 40, a form that paints
            // "Pay 900": a viewer that keeps 16 draws it.
            const attack = formDocument(generation).sign();
            attack.update(storeObjects(attack, " 40 0 R") + form40());
            expect(await verdict(attack), `the store, a free row of generation ${generation}`).toBe("changed");
            expect(await pdfSignedToTheEnd(attack.bytes, 1)).toBe(false);

            // The update of a document time-stamp adding it.
            const stamped = formDocument(generation).sign().validationData().stamp({ extra: form40() });
            expect(await verdict(stamped), `a time-stamp's update, generation ${generation}`).toBe("changed");
            expect(await verdict(formDocument(generation).sign().validationData().stamp()), "the time-stamp alone").toBe("signed");

            // What the file knows of it.
            const file = await PdfFile.read(attack.bytes, attack.signedFrom, new PdfBudget());
            expect(file.isReferenced(40), "40, named by the freed 16").toBe(true);
            expect(file.referenceCount(10), "10, named by the freed 16").toBe(1);
            expect(file.highestInUse(), "16, freed but kept").toBe(16);
        }

        // Without the free row 16 is in use: the same store is refused (the control).
        const control = formDocument(null).sign();
        control.update(storeObjects(control, " 40 0 R") + form40());
        expect(await verdict(control), "the control").toBe("changed");
        expect(await verdict(formDocument(0).sign().validationData()), "a history that frees 16, its validation data").toBe("signed");
    });

    it("reads the last definitions held in object streams, and fails only when one cannot be read", async () => {
        /**
         * A document whose object stream 6 holds object 7, which names 40, then an update that frees 7.
         * @param freeContainer Whether the update frees the object stream too.
         * @returns The builder.
         */
        const inStream = (freeContainer: boolean) => {
            const pdf = new PdfBuilder("");
            const header = "7 0 ";
            const data = flate(`${header}<< /X 40 0 R >>\n`);
            const objects =
                "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n" +
                `6 0 obj\n<< /Type /ObjStm /N 1 /First ${header.length} /Filter /FlateDecode /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n`;
            const entries = new Map<number, StreamEntry>(
                [...offsetsOf(objects, pdf.text.length)].map(([n, offset]) => [n, [1, offset, 0] as const]),
            );
            entries.set(7, [2, 6, 0]);
            pdf.size = 9;
            const free = new Map([[7, 0]]);
            if (freeContainer) {
                free.set(6, 0);
            }

            return pdf.reviseWithStream(objects, entries).update("", { entries: new Map(), free }).sign();
        };

        const stored = inStream(false);
        expect(await verdict(stored.update(storeObjects(stored, " 40 0 R") + form40())), "40, named by the freed 7").toBe("changed");
        expect(await verdict(inStream(false).validationData()), "validation data alone").toBe("signed");

        // Its object stream freed as well: nothing reads 7's definition then, so whatever needs the references of the
        // file is unreadable (as on the server), while the signed version alone stays signed.
        expect(await verdict(inStream(true)), "the document").toBe("signed");
        expect(await verdict(inStream(true).validationData()), "validation data").toBe("unreadable");
        const file = await PdfFile.read(inStream(true).bytes, inStream(true).text.length, new PdfBudget());
        await file.openLastDefinitions();
        expect(() => file.isReferenced(40)).toThrow(PdfStructureError);
    });

    it("lays the last definitions of freed numbers beside the other objects (R6-Y04)", async () => {
        /**
         * A document whose object 6 holds in a literal string the text of object 7, which the cross-reference lists
         * there, then an update that frees 7.
         * @param free Whether the update frees 7.
         * @param inside Whether 7 stands inside 6 (else after it).
         * @returns The builder, signed.
         */
        const nested = (free: boolean, inside = true) => {
            const pdf = new PdfBuilder("");
            pdf.size = 8;
            pdf.revise(
                "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                    "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
                    "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n" +
                    (inside
                        ? "6 0 obj\n<< /Note (\n7 0 obj\n<< /Hidden true >>\nendobj\n) >>\nendobj\n"
                        : "6 0 obj\n<< /Note (none) >>\nendobj\n7 0 obj\n<< /Hidden true >>\nendobj\n"),
            );
            return (free ? pdf.update("", { entries: new Map(), free: new Map([[7, 0]]) }) : pdf).sign();
        };

        // 7 freed: its definition still lies inside 6, which the reading reads for its signatures and references (the
        // server reads it so too); no writer lays objects over one another.
        expect(await verdict(nested(true)), "the signed version alone").toBe("unreadable");
        expect(await verdict(nested(true).validationData()), "freed, validation data").toBe("unreadable");
        expect(await verdict(nested(false).validationData()), "in use, validation data").toBe("unreadable");
        expect(await verdict(nested(true, false).validationData()), "freed, one after the other").toBe("signed");
    });
});

describe("the generation of an object defined again (R6-Y02)", () => {
    it("refuses the catalog written again under another generation than the trailer names", async () => {
        const catalog = (generation: number) => {
            const pdf = new PdfBuilder().sign();
            const objects = storeObjects(pdf).replace("\n1 0 obj\n", `\n1 ${generation} obj\n`);
            const start = pdf.text.length;
            const entries = offsetsOf(objects, start);
            entries.set(1, start + objects.indexOf(`1 ${generation} obj`));
            return pdf.update(objects, { entries, generations: new Map([[1, generation]]) });
        };
        expect(await verdict(catalog(1)), "generation 1").toBe("unreadable");
        expect(await verdict(catalog(0)), "generation 0").toBe("signed");
    });

    it("refuses a freed number, or an object of an object stream, written again under another generation", async () => {
        const dictionary = "<< /X1 10 0 R /X2 40 0 R >>";
        expect(await verdict(regenerated(formDocument(0).sign(), 16, dictionary, 1)), "16 freed, generation 1").toBe("unreadable");
        expect(await verdict(regenerated(formDocument(1).sign(), 16, dictionary, 1)), "16 freed by a row of generation 1").toBe(
            "unreadable",
        );
        expect(await verdict(regenerated(formDocument(0).sign(), 16, dictionary, 0)), "16 freed, generation 0").toBe("changed");
        expect(
            await verdict(regenerated(compressedDocument().sign(), 2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", 1)),
            "compressed",
        ).toBe("unreadable");
        expect(await verdict(regenerated(compressedDocument().sign(), 2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", 0))).toBe("changed");
    });
});

describe("the trailer's /Size (R6-Y03)", () => {
    /**
     * A signed document whose signature's trailer names another /Size, then an update with only the catalog again.
     * @param signed The /Size of the signature's trailer, as wide as "9 " (the bytes it covers keep their places).
     * @param size The /Size of the update's trailer.
     * @returns The verdict.
     */
    const sized = (signed: string, size: string) => {
        const pdf = new PdfBuilder().sign();
        expect(pdf.text).toContain("/Size 9 /Root");
        pdf.text = pdf.text.replace("/Size 9 /Root", `/Size ${signed}/Root`);
        return verdict(pdf.update(pdf.catalog(), { size }));
    };

    it("keeps every revision's /Size a direct integer above every object and never below the signed version's", async () => {
        expect(await sized("9 ", "/Size 9"), "the same").toBe("signed");
        expect(await sized("9 ", "/Size 40"), "larger").toBe("signed");
        expect(await sized("9 ", "/Size 8"), "at the highest object").toBe("changed");
        expect(await sized("9 ", ""), "none").toBe("changed");
        expect(await sized("9 ", "/Size 9.0"), "a real").toBe("changed");
        expect(await sized("9 ", "/Size 9 0 R"), "a reference").toBe("changed");
        expect(await sized("99", "/Size 9"), "below the signed version's").toBe("changed");
        expect(await sized("99", "/Size 99"), "the signed version's").toBe("signed");
        expect(await sized("8 ", "/Size 9"), "the signed version's at its highest object").toBe("changed");
        expect(await sized("9.", "/Size 9"), "the signed version's a real").toBe("changed");
    });
});

describe("a copy of the document information (R7-Y05)", () => {
    /**
     * Validation data with the copy at 40.
     * @param pdf The signed builder.
     * @param more More objects.
     * @param options What to vary of the revision.
     * @returns The verdict.
     */
    const copied = (pdf: PdfBuilder, more = "", options: RevisionOptions = {}) =>
        verdict(pdf.update(`${storeObjects(pdf)}40 0 obj\n${informationCopy}\nendobj\n${more}`, options));

    it("is taken only while nothing refers to it", async () => {
        expect(await copied(new PdfBuilder().sign()), "nothing refers to it").toBe("signed");
        expect(await copied(new PdfBuilder().sign(), "", { trailer: " /Copy 40 0 R" }), "a trailer's own key").toBe("changed");
        expect(await copied(new PdfBuilder().sign(), "41 0 obj\n<< /Copy 40 0 R >>\nendobj\n"), "another new object").toBe("changed");
        expect(await copied(new PdfBuilder(undefined, " /Names 40 0 R").sign()), "the signed version").toBe("changed");
        expect(await copied(formDocument(0).sign()), "a freed number's last definition").toBe("changed");
        expect(await copied(formDocument(1).sign()), "a freed number's last definition, generation 1").toBe("changed");

        // Named by the store, it is a part of the store.
        const store = new PdfBuilder().sign();
        expect(
            await verdict(store.update(`${storeObjects(store, "", " /Extra 40 0 R")}40 0 obj\n${informationCopy}\nendobj\n`)),
            "a part of the store",
        ).toBe("signed");
    });
});

describe("the forms of common writers (R6-D02)", () => {
    /** The row of a number its writer reserved and never wrote, as Quartz and Skia write it. */
    const reserved = "0000000000 00000 n \n";

    /**
     * A revision's table written as given.
     * @param text Its subsections.
     * @returns The options of the revision.
     */
    const rows = (text: string): RevisionOptions => ({ table: () => `xref\n${text}` });

    /**
     * A document with a later table that lists the number 9, which the file does not hold.
     * @param row The row of 9.
     * @returns The builder, ready for a signer (who takes the numbers from 10 on).
     */
    const reserving = (row = reserved) => {
        const pdf = new PdfBuilder();
        pdf.size = 10;
        return pdf.update("", rows(`9 1\n${row}`));
    };

    /**
     * Reads the cross-reference of a file.
     * @param pdf The builder.
     * @returns The file.
     */
    const sectionsOf = (pdf: PdfBuilder) => PdfFile.read(pdf.bytes, pdf.bytes.length, new PdfBudget());

    it("signs a document whose object stream names another in /Extends, and holds nothing through it", async () => {
        const extending = () => compressedDocument({ objectStream: " /Extends 40 0 R" });
        expect(await verdict(extending().sign()), "the document").toBe("signed");
        expect(await verdict(extending().sign().validationData()), "its validation data").toBe("signed");

        // The number it names counts like every other reference of the file: an update that defines it adds no new object.
        const copyAt40 = (pdf: PdfBuilder) => verdict(pdf.update(`${storeObjects(pdf)}40 0 obj\n${informationCopy}\nendobj\n`));
        expect(await copyAt40(extending().sign()), "the number /Extends names, defined later").toBe("changed");
        expect(await copyAt40(compressedDocument().sign()), "without /Extends (the control)").toBe("signed");

        // And it names the generation of its object (R6-Z01): the object stream 6 itself here.
        expect(await verdict(compressedDocument({ objectStream: " /Extends 6 0 R" }).sign().validationData()), "its generation").toBe(
            "signed",
        );
        expect(await verdict(compressedDocument({ objectStream: " /Extends 6 1 R" }).sign().validationData()), "another generation").toBe(
            "unreadable",
        );
    });

    it("takes the row of a reserved number for a free one, wherever the reading asks", async () => {
        const file = await sectionsOf(reserving());
        expect(file.inUse(9)).toBe(false);
        expect(file.everUsed(9)).toBe(false);
        expect(file.lastDefinition(9)).toBeUndefined();
        expect(await verdict(reserving().sign()), "the document").toBe("signed");
        expect(await verdict(reserving().sign().validationData()), "its validation data").toBe("signed");
        expect(await verdict(reserving().sign().sign()), "signed again").toBe("signed");

        // Under it an older definition is kept like under any free row (R3-X01, R6-Z05): defined again after the
        // signature, it is a change of the object PDFium may still show.
        const over = () => formDocument(null).update("", rows(`16 1\n${reserved}`));
        const kept = await sectionsOf(over());
        expect(kept.inUse(16)).toBe(false);
        expect(kept.everUsed(16)).toBe(true);
        expect(kept.lastDefinition(16)?.value.kind, "the definition before the row").toBe("dictionary");
        expect(await verdict(over().sign().validationData()), "over a definition, validation data alone").toBe("signed");
        expect(await verdict(regenerated(over().sign(), 16, "<< /X1 10 0 R /X2 40 0 R >>", 0)), "defined again").toBe("changed");
    });

    it("takes only that very row", async () => {
        // Object 0 in use, or a subsection that begins at 1 with a free row: pdf.js rebuilds the file, or counts the rows
        // in use from 0 (R6-Z01). A generation above 0 PDFium would remember.
        const zero = new PdfBuilder();
        zero.text = zero.text.replace("0000000000 65535 f \n", reserved);
        expect(await verdict(zero.sign()), "object 0").toBe("unreadable");
        // The catalog and the page tree are written again after the table, so only its form refuses the file.
        const again = "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n";
        const shifted = (table: string) => verdict(new PdfBuilder().update("", rows(table)).update(again).sign());
        expect(await shifted(`1 2\n0000000000 00001 f \n${reserved}`), "a shifted table").toBe("unreadable");
        expect(await shifted(`1 1\n0000000000 00001 f \n2 1\n${reserved}`), "the same rows apart (the control)").toBe("signed");
        expect(await verdict(reserving("0000000000 00001 n \n").sign()), "generation 1").toBe("unreadable");

        // Not the number of the file's first object: poppler reads on from offset 0 past the header and takes that object.
        const first = new PdfBuilder("");
        first.size = 10;
        const objects =
            "9 0 obj\n<< /Unused true >>\nendobj\n" +
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>\nendobj\n" +
            "4 0 obj\n<< /Length 16 >>\nstream\nBT (order) Tj ET\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n";
        first.revise(objects, { entries: new Map(offsetsOf(objects, first.text.length)).set(9, 0) });
        expect((await sectionsOf(first)).inUse(9), "the number of the file's first object stays in use").toBe(true);
    });

    it("takes no such row in an update", async () => {
        // There it stays an entry in use that names no object: over a number ever used it would end an object PDFium
        // still shows, and no writer of an update reserves numbers.
        const after = (pdf: PdfBuilder, number: number) => {
            const signed = pdf.sign();
            return verdict(signed.update("", { ...rows(`${number} 1\n${reserved}`), size: `/Size ${Math.max(signed.size, number + 1)}` }));
        };
        expect(await after(new PdfBuilder(), 20), "a number nobody used").toBe("unreadable");
        expect(await after(reserving(), 9), "a number the document reserved").toBe("unreadable");
        expect(await after(formDocument(null), 16), "a number in use").toBe("unreadable");
        expect(await after(formDocument(0), 16), "a number the document freed").toBe("unreadable");
    });

    it("takes no such row in a hybrid file's table", async () => {
        // pdf.js and PDFium keep the table's row over the stream's entry; a free row would leave the number to the stream.
        const hybrid = (row: string) => {
            const pdf = compressedDocument({ hybrid: true, freed: new Map([[30, 0]]) });
            const free = "30 1\n0000000000 00000 f \n";
            expect(pdf.text, "the table's free row").toContain(free);
            pdf.text = pdf.text.replace(free, `30 1\n${row}`);
            return verdict(pdf.sign().validationData());
        };
        expect(await hybrid("0000000000 00000 f \n"), "a free row (the control)").toBe("signed");
        expect(await hybrid(reserved), "the row of a reserved number").toBe("unreadable");
    });

    it("takes generation 65536 only for the free row of object 0", async () => {
        // MuPDF writes the head of the free list so; nothing refers to object 0.
        const head = (row: string) => {
            const pdf = new PdfBuilder();
            pdf.text = pdf.text.replace("0000000000 65535 f \n", row);
            return verdict(pdf.sign().validationData());
        };
        expect(await head("0000000000 65536 f \n"), "object 0, free").toBe("signed");
        expect(await head("0000000000 65537 f \n"), "one more").toBe("unreadable");
        expect(await head("0000000000 65536 n \n"), "object 0, in use").toBe("unreadable");
        expect(await verdict(reserving("0000000000 65535 f \n").sign()), "another number, 65535 (the control)").toBe("signed");
        expect(await verdict(reserving("0000000000 65536 f \n").sign()), "another number, free").toBe("unreadable");
        expect(await verdict(reserving("0000000000 65536 n \n").sign()), "another number, in use").toBe("unreadable");
    });
});
