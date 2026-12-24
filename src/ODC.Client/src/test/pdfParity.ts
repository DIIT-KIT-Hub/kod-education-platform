import { compressedDocument, helvetica, offsetsOf, pad, PdfBuilder, storedFlate, type StreamEntry } from "@/test/pdf";

/**
 * The cases the two PDF readers must decide alike (review R6-Y01): the client's `shared/signing/pdfSignatures.ts` and
 * the server's `PdfIncrement`. `pdfParity.test.ts` writes them into `tests/fixtures/pdf-parity` with their manifest
 * (`ODC_UPDATE_PDF_PARITY=1`) and checks the client's verdicts; the server's `PdfParityTests` reads the same files and
 * checks its own. Every file is a signed document followed by long-term data, written without compression, so its
 * bytes never depend on the version of zlib. The pages really draw their text (review R6-Z06: with a font), so a file
 * opened in a viewer shows what the case is about: "Pay 100", and "Pay 900" where an attack succeeds.
 */

/** What the client's reading says of a file. */
export type ParityVerdict = "signed" | "changed" | "unreadable";

/** One case: how to write the file and what each reader says. */
export interface ParityCase {
    /** The file's name without its extension. */
    readonly name: string;
    /** The review item it is about. */
    readonly review: string;
    /** What the file holds. */
    readonly description: string;
    /** The client's verdict. */
    readonly client: ParityVerdict;
    /** The error the server answers (`DocumentSignatureVerifier.PdfRefusal`), or null when it accepts the structure. */
    readonly server: string | null;
    /**
     * Writes the file.
     * @returns The builder.
     */
    readonly build: () => PdfBuilder;
}

/** The page content that writes the signed sum. */
const pay100 = "BT /F1 24 Tf 72 700 Td (Pay 100) Tj ET";

/** A form XObject that paints white over the page and writes another sum. */
const pay900 = "1 g 0 0 595 842 re f 0 g BT /F1 24 Tf 72 700 Td (Pay 900) Tj ET";

/** The text of the page's content 4 written again with another sum, hidden where no cross-reference names it. */
const hidden900 = `\nendobj\n4 0 obj\n<< /Length ${pay900.length} >>\nstream\n${pay900}\nendstream\nendobj\n`;

/**
 * A document that says "Pay 100".
 * @param catalogEntries More entries of the catalog.
 * @returns The builder, ready for a signer.
 */
export const payDocument = (catalogEntries = ""): PdfBuilder => new PdfBuilder(pay100, catalogEntries, helvetica);

/**
 * The form 40, which paints "Pay 900" over the page.
 * @returns The object.
 */
export const form40 = (): string =>
    `40 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 595 842]${helvetica} /Length ${pay900.length} >>\nstream\n${pay900}\nendstream\nendobj\n`;

/** A copy of the document information as the IIT library writes it beside its store: producer, creator and dates. */
export const informationCopy =
    "<< /Producer (IIT) /Creator (IIT) /CreationDate (D:20261213120000+02'00') /ModDate (D:20261213120000+02'00') >>";

/**
 * A document whose page draws through the XObject dictionary 16: the form 10 ("Pay 100") as /X1, and as /X2 the number
 * 40, which the document does not define, so it draws nothing (review R6-Y01).
 * @param free The generation of the free row a later update writes for 16, or null to keep 16 in use.
 * @param dictionary The dictionary 16.
 * @returns The builder, ready for a signer.
 */
export function formDocument(free: number | null, dictionary = "<< /X1 10 0 R /X2 40 0 R >>"): PdfBuilder {
    const pdf = new PdfBuilder("");
    pdf.size = 18;
    pdf.pageEntries = " /Resources << /XObject 16 0 R >>";
    const content = "/X1 Do /X2 Do";
    const form = pay100;
    pdf.revise(
        "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
            `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${pdf.pageEntries} /Contents 4 0 R >>\nendobj\n` +
            `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
            `10 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 595 842]${helvetica} /Length ${form.length} >>\nstream\n${form}\nendstream\nendobj\n` +
            `16 0 obj\n${dictionary}\nendobj\n`,
    );
    return free === null ? pdf : pdf.update("", { entries: new Map(), free: new Map([[16, free]]) });
}

/**
 * The objects of validation data: a new document security store with a certificate (and more entries), the catalog
 * written again with it.
 * @param pdf The signed builder (its store and size move on).
 * @param certificates More references of the store's certificates.
 * @param extra More entries of the store.
 * @returns The objects.
 */
export function storeObjects(pdf: PdfBuilder, certificates = "", extra = ""): string {
    const n = pdf.size;
    pdf.store = n;
    pdf.size = n + 2;
    return (
        `${n} 0 obj\n<< /Type /DSS /Certs [${n + 1} 0 R${certificates}]${extra} >>\nendobj\n` +
        `${n + 1} 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n${pdf.catalog()}`
    );
}

/**
 * Adds validation data that write an object again under a generation, its table entry with it (review R6-Y02).
 * @param pdf The signed builder.
 * @param number The object written again.
 * @param body Its new definition.
 * @param generation Its generation.
 * @returns The builder.
 */
export function regenerated(pdf: PdfBuilder, number: number, body: string, generation: number): PdfBuilder {
    const objects = storeObjects(pdf) + `${number} ${generation} obj\n${body}\nendobj\n`;
    const start = pdf.text.length;
    const entries = offsetsOf(objects, start);
    entries.set(number, start + objects.lastIndexOf(`${number} ${generation} obj`));
    return pdf.update(objects, { entries, generations: new Map([[number, generation]]) });
}

/**
 * Adds validation data whose catalog is written again under a generation (the reviewer's file of R6-Y02: the trailer
 * still names it 1 0 R).
 * @param pdf The signed builder.
 * @param generation The catalog's generation.
 * @returns The builder.
 */
function catalogOfGeneration(pdf: PdfBuilder, generation: number): PdfBuilder {
    const objects = storeObjects(pdf).replace("\n1 0 obj\n", `\n1 ${generation} obj\n`);
    const start = pdf.text.length;
    const entries = offsetsOf(objects, start);
    entries.set(1, start + objects.indexOf(`1 ${generation} obj`));
    return pdf.update(objects, { entries, generations: new Map([[1, generation]]) });
}

/**
 * Adds validation data whose trailer names a /Size, the store written as {@link storeObjects} does.
 * @param pdf The signed builder.
 * @param size The /Size, given the highest number in use after the update.
 * @returns The builder.
 */
function sized(pdf: PdfBuilder, size: (highest: number) => string): PdfBuilder {
    const objects = storeObjects(pdf);
    return pdf.update(objects, { size: size(pdf.size - 1) });
}

/**
 * A document whose oldest table lists the objects 1 to 5 as one subsection that begins with 1 free (pdf.js counts such a
 * subsection from 0), a later one the catalog 1.
 * @param first Where the subsection begins: 1, or 0 with the head of the free list before (the control).
 * @returns The builder, signed.
 */
function shiftedDocument(first: 0 | 1): PdfBuilder {
    const pdf = new PdfBuilder("", "", helvetica);
    const objects =
        "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
        `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n` +
        `4 0 obj\n<< /Length ${pay100.length} >>\nstream\n${pay100}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n`;
    pdf.revise(objects, {
        table: (start) => {
            const rows = [...offsetsOf(objects, start)].map(([, offset]) => `${pad(offset)} 00000 n \n`).join("");
            const free = "0000000000 65535 f \n";
            return first === 1 ? `xref\n1 5\n${free}${rows}` : `xref\n0 6\n${free}${free}${rows}`;
        },
    });
    return pdf.revise("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n").sign();
}

/**
 * A document whose content takes its length from the integer object 6.
 * @param generation The generation its /Length names (the object's is 0).
 * @returns The builder, signed.
 */
function lengthDocument(generation: number): PdfBuilder {
    const pdf = new PdfBuilder("", "", helvetica);
    pdf.size = 7;
    return pdf
        .revise(
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n` +
                `4 0 obj\n<< /Length 6 ${generation} R >>\nstream\n${pay100}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
                `6 0 obj\n${pay100.length}\nendobj\n`,
        )
        .sign();
}

/**
 * A hybrid file as Word writes it (review R6-A02): a table that lists the objects in the file and frees the numbers 8 and
 * 9, which stand in the object stream 6, then an empty table whose trailer names the older one and the cross-reference
 * stream 7 that places them. Every viewer reads the stream before the older table, so for none of them they are free.
 * @returns The builder, ready for a signer.
 */
function wordDocument(): PdfBuilder {
    const pdf = new PdfBuilder("", " /StructTreeRoot 8 0 R", helvetica);
    const tree = "<< /Type /StructTreeRoot /K 9 0 R >>\n";
    const header = `8 0 9 ${tree.length} `;
    const data = `${header}${tree}<< /Type /StructElem /S /Document /P 8 0 R >>`;
    const objects =
        "1 0 obj\n<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 8 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
        `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n` +
        `4 0 obj\n<< /Length ${pay100.length} >>\nstream\n${pay100}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
        `6 0 obj\n<< /Type /ObjStm /N 2 /First ${header.length} /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n`;
    pdf.size = 10;
    const at = pdf.text.length + objects.length;
    const stream = pdf.xrefStream(
        7,
        at,
        new Map<number, StreamEntry>([
            [8, [2, 6, 0]],
            [9, [2, 6, 1]],
        ]),
        { plain: true },
    );
    pdf.revise(objects + stream, {
        table: (start) => {
            const rows = [...offsetsOf(objects + stream, start)].map(([, offset]) => `${pad(offset)} 00000 n \n`).join("");
            return `xref\n0 10\n0000000008 65535 f \n${rows}0000000009 65535 f \n0000000000 65535 f \n`;
        },
    });
    return pdf.revise("", { table: () => "xref\n0 0\n", trailer: ` /XRefStm ${at}` });
}

/**
 * A document whose page takes its resources from 30, a number no entry names though the object stream 6 holds it at index
 * 3: the form 10 ("Pay 900"), which the page's content draws once the resources are there (review R6-A01).
 * @param generation The generation of the free row validation data write for 30, its next free object 6, or null for no
 * row: pdf.js takes the object for the number when the generation is the index.
 * @returns The builder, signed, with the validation data.
 */
function freeRowDocument(generation: number | null): PdfBuilder {
    const pdf = compressedDocument({
        plain: true,
        page: " /Resources 30 0 R",
        more: [[30, `<< ${helvetica.slice(" /Resources << ".length, -" >>".length)} /XObject << /X2 10 0 R >> >>`]],
    });
    const content = "/X2 Do";
    pdf.size = 11;
    pdf.update(
        `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n${form40().replace("40 0 obj", "10 0 obj")}`,
    ).sign();
    const row = `30 1\n0000000006 ${String(generation).padStart(5, "0")} f \n`;
    const objects = storeObjects(pdf);
    return pdf.update(objects, {
        table: (start) =>
            `xref\n${[...offsetsOf(objects, start)].map(([n, offset]) => `${n} 1\n${pad(offset)} 00000 n \n`).join("")}${generation === null ? "" : row}`,
    });
}

/**
 * A hybrid document whose table frees numbers its cross-reference stream places, with validation data that hide
 * "Pay 900" in the certificate (review R6-A02).
 * @param freed The numbers and their generations.
 * @param certificate The certificate's bytes.
 * @param more More objects of the object stream.
 * @returns The builder.
 */
const freedHybrid = (
    freed: ReadonlyMap<number, number>,
    certificate?: string,
    more: readonly (readonly [number, string])[] = [],
): PdfBuilder => compressedDocument({ plain: true, hybrid: true, freed, more }).sign().validationData("", certificate, false);

/**
 * Puts tokens after the only cross-reference section of a document: after its trailer, where pdf.js reads two of them with
 * the dictionary, or after its cross-reference stream, where it reads one (review R6-A01).
 * @param pdf The document, not signed yet.
 * @param tokens The tokens.
 * @returns The builder, signed, with validation data.
 */
function followed(pdf: PdfBuilder, tokens: string): PdfBuilder {
    pdf.text = pdf.text.replace("\nstartxref\n", `\n${tokens}\nstartxref\n`);
    return pdf.sign().validationData();
}

/**
 * A document whose root of the page tree is written as given.
 * @param tree The object 2.
 * @param after What stands after its `endobj`.
 * @returns The builder, signed, with validation data.
 */
function treeDocument(tree: string, after = ""): PdfBuilder {
    return new PdfBuilder("", "", helvetica)
        .revise(
            `1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n${tree}\nendobj\n${after}` +
                `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n` +
                `4 0 obj\n<< /Length ${pay100.length} >>\nstream\n${pay100}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n`,
        )
        .sign()
        .validationData();
}

/** The root of the page tree as {@link treeDocument} takes it, whole. */
const wholeTree = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";

/**
 * A case of the reviews of the structures that send pdf.js to rebuild a file (R6-Z01, R6-A01 to R6-A03, R6-B01, R6-B03)
 * both readers refuse to read.
 * @param name What the file's name adds to the review item.
 * @param description What the file holds.
 * @param build Writes the file.
 * @param review The review item.
 * @returns The case.
 */
const refused = (name: string, description: string, build: () => PdfBuilder, review = "R6-Z01"): ParityCase => ({
    name: `${review.toLowerCase()}-${name}`,
    review,
    description,
    client: "unreadable",
    server: "signature_unreadable",
    build,
});

/**
 * A control of those reviews both readers accept.
 * @param name What the file's name adds to the review item.
 * @param description What the file holds.
 * @param build Writes the file.
 * @param review The review item.
 * @returns The case.
 */
const accepted = (name: string, description: string, build: () => PdfBuilder, review = "R6-Z01"): ParityCase => ({
    ...refused(name, description, build, review),
    client: "signed",
    server: null,
});

/** The cases. */
export const parityCases: readonly ParityCase[] = [
    {
        name: "r6-y01-control",
        review: "R6-Y01",
        description: "16 in use names 40; validation data whose store names 40, a form painting Pay 900",
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = formDocument(null).sign();
            return pdf.update(storeObjects(pdf, " 40 0 R") + form40());
        },
    },
    ...[0, 1].map((generation): ParityCase => ({
        name: `r6-y01-free-generation-${generation}`,
        review: "R6-Y01",
        description: `16, which names 40, freed by a table row of generation ${generation}; validation data whose store names 40, a form painting Pay 900`,
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = formDocument(generation).sign();
            return pdf.update(storeObjects(pdf, " 40 0 R") + form40());
        },
    })),
    {
        name: "r6-y01-free-history",
        review: "R6-Y01",
        description: "16 freed by a table row of generation 0; validation data alone",
        client: "signed",
        server: null,
        build: () => formDocument(0).sign().validationData(),
    },
    {
        name: "r6-y01-time-stamp",
        review: "R6-Y01",
        description: "16, which names 40, freed; a document time-stamp whose update adds 40, a form painting Pay 900",
        client: "changed",
        server: "signature_pdf_changed",
        build: () => formDocument(0).sign().validationData().stamp({ extra: form40() }),
    },
    {
        name: "r6-y01-time-stamp-control",
        review: "R6-Y01",
        description: "16 freed; validation data and a document time-stamp",
        client: "signed",
        server: null,
        build: () => formDocument(0).sign().validationData().stamp(),
    },
    {
        name: "r6-y02-catalog-generation-1",
        review: "R6-Y02",
        description: "validation data writing the catalog again as 1 1 obj while the trailer names 1 0 R",
        client: "unreadable",
        server: "signature_unreadable",
        build: () => catalogOfGeneration(payDocument().sign(), 1),
    },
    {
        name: "r6-y02-catalog-generation-0",
        review: "R6-Y02",
        description: "validation data writing the catalog again as 1 0 obj, its table entry of generation 0 (the control)",
        client: "signed",
        server: null,
        build: () => catalogOfGeneration(payDocument().sign(), 0),
    },
    {
        name: "r6-y02-freed-generation-1",
        review: "R6-Y02",
        description: "16 freed; validation data defining it again as 16 1 obj, the page naming 16 0 R",
        client: "unreadable",
        server: "signature_unreadable",
        build: () => regenerated(formDocument(0).sign(), 16, "<< /X1 10 0 R /X2 40 0 R >>", 1),
    },
    {
        name: "r6-y02-freed-generation-0",
        review: "R6-Y02",
        description: "16 freed; validation data defining it again as 16 0 obj (a change of the object, the control)",
        client: "changed",
        server: "signature_coverage",
        build: () => regenerated(formDocument(0).sign(), 16, "<< /X1 10 0 R /X2 40 0 R >>", 0),
    },
    {
        name: "r6-y03-size-at-the-highest",
        review: "R6-Y03",
        description: "validation data whose trailer's /Size is their highest number, which a reader would leave out",
        client: "changed",
        server: "signature_coverage",
        build: () => sized(payDocument().sign(), (highest) => `/Size ${highest}`),
    },
    {
        name: "r6-y03-size-missing",
        review: "R6-Y03",
        description: "validation data whose trailer names no /Size",
        client: "changed",
        server: "signature_coverage",
        build: () => sized(payDocument().sign(), () => ""),
    },
    {
        name: "r6-y03-size-real",
        review: "R6-Y03",
        description: "validation data whose trailer's /Size is a real number",
        client: "changed",
        server: "signature_coverage",
        build: () => sized(payDocument().sign(), (highest) => `/Size ${highest + 1}.0`),
    },
    {
        name: "r6-y03-size-above",
        review: "R6-Y03",
        description: "validation data whose trailer's /Size is above their highest number (the control)",
        client: "signed",
        server: null,
        build: () => sized(payDocument().sign(), (highest) => `/Size ${highest + 1}`),
    },
    {
        name: "r7-y05-copy",
        review: "R7-Y05",
        description: "validation data with a copy of the document information nothing refers to, as IIT writes it",
        client: "signed",
        server: null,
        build: () => {
            const pdf = payDocument().sign();
            return pdf.update(storeObjects(pdf) + `40 0 obj\n${informationCopy}\nendobj\n`);
        },
    },
    {
        name: "r7-y05-copy-named-by-a-trailer",
        review: "R7-Y05",
        description: "the copy named by the update's trailer under a key of its own",
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = payDocument().sign();
            return pdf.update(storeObjects(pdf) + `40 0 obj\n${informationCopy}\nendobj\n`, { trailer: " /Copy 40 0 R" });
        },
    },
    {
        name: "r7-y05-copy-named-by-the-update",
        review: "R7-Y05",
        description: "the copy named by another new object of the update",
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = payDocument().sign();
            return pdf.update(storeObjects(pdf) + `40 0 obj\n${informationCopy}\nendobj\n41 0 obj\n<< /Copy 40 0 R >>\nendobj\n`);
        },
    },
    {
        name: "r7-y05-copy-named-by-the-signed-version",
        review: "R7-Y05",
        description: "the copy at a number the signed version's catalog names",
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = payDocument(" /Names 40 0 R").sign();
            return pdf.update(storeObjects(pdf) + `40 0 obj\n${informationCopy}\nendobj\n`);
        },
    },
    {
        name: "r7-y05-copy-named-by-a-freed-definition",
        review: "R7-Y05",
        description: "the copy at a number the last definition of a freed number names (16 names 40)",
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = formDocument(0).sign();
            return pdf.update(storeObjects(pdf) + `40 0 obj\n${informationCopy}\nendobj\n`);
        },
    },
    // The structures known to send pdf.js to rebuild the cross-reference from the text of the file, with their controls.
    refused(
        "object-stream-generation-1",
        "the catalog in an object stream of generation 1 (the reviewer's file): pdf.js rebuilds the file and shows the Pay 900 hidden in the certificate",
        () => payDocument().sign().storedCatalog({ generation: 1, certificate: hidden900 }),
    ),
    refused("object-stream-generation-1-alone", "the catalog in an object stream of generation 1, nothing hidden", () =>
        payDocument().sign().storedCatalog({ generation: 1 }),
    ),
    accepted("object-stream-generation-0", "the catalog in an object stream of generation 0, nothing hidden (the control)", () =>
        payDocument().sign().storedCatalog(),
    ),
    refused("object-zero", "validation data whose certificate is the object 0", () => {
        const pdf = payDocument().sign();
        return pdf.update(storeObjects(pdf, " 0 0 R") + "0 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n");
    }),
    refused("shifted-table", "the document's oldest table begins at 1 with a free entry: pdf.js counts it from 0", () =>
        shiftedDocument(1).validationData(),
    ),
    accepted("shifted-table-control", "the same table beginning at 0", () => shiftedDocument(0).validationData()),
    refused("length-generation", "the page's content names its length 6 1 R, the object is 6 0", () => lengthDocument(1).validationData()),
    accepted("length-generation-control", "the page's content names its length 6 0 R", () => lengthDocument(0).validationData()),
    refused("reference-generation", "the signed page's XObject dictionary 16 names the form 10 1 R, the object is 10 0", () =>
        formDocument(null, "<< /X1 10 1 R >>").sign().validationData(),
    ),
    refused("reference-generation-in-the-update", "the store of the validation data names its certificate under generation 1", () => {
        const pdf = payDocument().sign();
        return pdf.update(storeObjects(pdf).replace(/\/Certs \[(\d+) 0 R\]/, "/Certs [$1 1 R]"));
    }),
    refused("stream-alias", "the object stream of the catalog names another file's data with /F", () =>
        payDocument().sign().storedCatalog({ entries: " /F (other.bin)" }),
    ),
    refused("stream-parameters", "the object stream's parameters under /DP, which pdf.js takes before /DecodeParms", () =>
        payDocument().sign().storedCatalog({ entries: " /DP << /Predictor 12 /Columns 4 >>" }),
    ),
    refused("hybrid-previous", "a hybrid file whose cross-reference stream names a /Prev of its own", () =>
        compressedDocument({ plain: true, hybrid: true, trailer: " /Prev 9" }).sign().validationData(),
    ),
    accepted("hybrid-control", "a hybrid file (the control)", () =>
        compressedDocument({ plain: true, hybrid: true }).sign().validationData(),
    ),
    accepted("held-control", "the document's object stream holds a number no entry names (the control)", () =>
        compressedDocument({ plain: true, more: [[30, "<< /Type /Page >>"]] })
            .sign()
            .validationData(),
    ),
    refused("offset-of-an-object-stream", "the store stands at the offset that is the number of the catalog's object stream", () =>
        payDocument()
            .sign()
            .storedCatalog({ container: (start) => start }),
    ),
    // pdf.js reads every slot of an object stream it opens, also one no entry names.
    refused(
        "slot",
        "the object stream of the catalog holds an array without its end at a number no entry names (the reviewer's file): pdf.js rebuilds the file and shows the Pay 900 hidden in the certificate",
        () =>
            compressedDocument({ plain: true, more: [[30, "<< /A ["]] })
                .sign()
                .validationData("", hidden900, false),
        "R6-A01",
    ),
    refused(
        "slot-alone",
        "the same object stream, nothing hidden",
        () =>
            compressedDocument({ plain: true, more: [[30, "<< /A ["]] })
                .sign()
                .validationData(),
        "R6-A01",
    ),
    refused(
        "slot-of-two-values",
        "the object stream of the catalog holds two values at a number no entry names",
        () =>
            compressedDocument({ plain: true, more: [[30, "<< >> )"]] })
                .sign()
                .validationData(),
        "R6-A01",
    ),
    accepted(
        "slot-control",
        "the object stream of the catalog holds a whole dictionary at a number no entry names (the control)",
        () =>
            compressedDocument({ plain: true, more: [[30, "<< /A [ ] >>"]] })
                .sign()
                .validationData(),
        "R6-A01",
    ),
    refused(
        "free-row",
        "validation data that free 30, which the page names for its resources, the next free object being the object stream 6 that holds 30 at the index 3: pdf.js takes it for the number and shows Pay 900",
        () => freeRowDocument(3),
        "R6-A01",
    ),
    accepted(
        "free-row-control",
        "the same file without the free row (the control): 30 is no object, the page shows nothing",
        () => freeRowDocument(null),
        "R6-A01",
    ),
    // The defence in depth: whatever makes a viewer rebuild the file, the update hides nothing for it to find.
    refused(
        "hidden-object",
        "validation data whose certificate hides the content 4 written again (Pay 900), nothing else amiss",
        () => payDocument().sign().validationData("", hidden900, false),
        "R6-A01",
    ),
    refused(
        "hidden-trailer",
        "validation data whose certificate hides a trailer",
        () => payDocument().sign().validationData("", "\ntrailer\n<< /Root 1 0 R >>\n", false),
        "R6-A01",
    ),
    refused(
        "hidden-trailer-nul",
        "validation data whose certificate hides a trailer, a NUL between the word and its dictionary: white space for a PDF, not for a regular expression (the reviewer's file of R3-B01)",
        () => payDocument().sign().validationData("", "\ntrailer \u0000<< /Root 1 0 R >>\n", false),
        "R6-A01",
    ),
    refused(
        "hidden-in-a-comment",
        "validation data with the header of an object in a comment after their last object",
        () => payDocument().sign().validationData("% 4 0 obj\n"),
        "R6-A01",
    ),
    accepted(
        "hidden-control",
        "validation data whose certificate holds words that only begin like an object, its end or a trailer, and xref (the control)",
        () => payDocument().sign().validationData("", "\n4 0 objects endobjects trailers <x> xref 10 objects"),
        "R6-A01",
    ),
    // A hybrid file's table and stream: pdf.js keeps the table's entry.
    ...[0, 1].map((generation) =>
        refused(
            `freed-page-tree-generation-${generation}`,
            `a hybrid file whose table frees the page tree 2 (generation ${generation}) its stream places (the reviewer's file): pdf.js rebuilds it and shows the Pay 900 hidden in the certificate`,
            () => freedHybrid(new Map([[2, generation]]), hidden900),
            "R6-A02",
        ),
    ),
    refused("freed-page-tree-alone", "the same hybrid file, nothing hidden", () => freedHybrid(new Map([[2, 0]])), "R6-A02"),
    accepted(
        "freed-control",
        "a hybrid file whose table frees a number nothing uses (the control)",
        () => freedHybrid(new Map([[30, 0]])),
        "R6-A02",
    ),
    accepted(
        "word",
        "a hybrid file as Word writes it: an older table frees the numbers the newest section's stream places",
        () => wordDocument().sign().validationData(),
        "R6-A02",
    ),
    // Three rules no file held.
    refused(
        "held-twice",
        "the document's object stream holds the page tree 2 a second time, with the page twice: pdf.js shows two pages",
        () =>
            compressedDocument({ plain: true, more: [[2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>"]] })
                .sign()
                .validationData(),
        "R6-A03",
    ),
    refused(
        "trailer-generation",
        "a trailer of the signed version names the information 5 under generation 1",
        () =>
            payDocument()
                .update("", { table: () => "xref\n0 0\n", trailer: " /Copy 5 1 R" })
                .sign()
                .validationData(),
        "R6-A03",
    ),
    accepted(
        "trailer-generation-control",
        "the same trailer naming it under generation 0 (the control)",
        () =>
            payDocument()
                .update("", { table: () => "xref\n0 0\n", trailer: " /Copy 5 0 R" })
                .sign()
                .validationData(),
        "R6-A03",
    ),
    ...(
        [
            [
                refused,
                "bits-per-component",
                "the catalog's object stream with the parameter /BPC, which pdf.js takes before /BitsPerComponent",
                "/Filter /FlateDecode /DecodeParms << /BPC 8 >>",
            ],
            [
                refused,
                "parameters-in-an-array",
                "the catalog's object stream with one filter but its parameters in an array, which pdf.js ignores",
                "/Filter /FlateDecode /DecodeParms [<< /Predictor 1 >>]",
            ],
            [
                refused,
                "filter-in-an-array",
                "the catalog's object stream with its filter in an array but not its parameters, which pdf.js ignores",
                "/Filter [/FlateDecode] /DecodeParms << /Predictor 1 >>",
            ],
            [
                accepted,
                "parameters-control",
                "the catalog's object stream with its filter and parameters in arrays (the control)",
                "/Filter [/FlateDecode] /DecodeParms [<< /Predictor 1 >>]",
            ],
        ] as const
    ).map(([verdict, name, description, entries]) =>
        verdict(
            name,
            description,
            () =>
                payDocument()
                    .sign()
                    .storedCatalog({ entries: ` ${entries}`, encode: storedFlate }),
            "R6-A03",
        ),
    ),
    // The tokens pdf.js reads ahead, by its own idea of a number: a lone sign or point is 0 before white space.
    accepted(
        "lone-sign-after-a-trailer",
        "a lone sign and a lone point after the document's trailer: pdf.js reads both as 0",
        () => followed(payDocument(), "- ."),
        "R6-B03",
    ),
    accepted(
        "lone-point-after-the-page-tree",
        "a lone point after the root of the page tree: pdf.js reads it as 0",
        () => treeDocument(wholeTree, ".\n"),
        "R6-B03",
    ),
    refused(
        "broken-number-after-a-trailer",
        "a sign before a letter after the document's trailer: pdf.js gives up the trailer",
        () => followed(payDocument(), "-x"),
        "R6-B03",
    ),
    refused(
        "second-point-after-a-trailer",
        "1.2.x after the document's trailer: pdf.js reads 1.2 and gives up at .x, the second token",
        () => followed(payDocument(), "1.2.x"),
        "R6-B03",
    ),
];
