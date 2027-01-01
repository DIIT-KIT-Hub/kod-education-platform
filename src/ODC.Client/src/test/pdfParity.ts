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
 * A document whose table lists the objects 1 to 5 and, as its last row, the number 6, which the file does not hold
 * (review R6-D02).
 * @param row The row of 6 as written: `0000000000 00000 n ` is how Quartz and Skia write a number they reserved and
 * never wrote.
 * @returns The builder, ready for a signer.
 */
function reservingDocument(row: string): PdfBuilder {
    const pdf = new PdfBuilder("", "", helvetica);
    pdf.size = 7;
    const objects =
        "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
        `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n` +
        `4 0 obj\n<< /Length ${pay100.length} >>\nstream\n${pay100}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n`;
    return pdf.revise(objects, {
        table: (start) => {
            const rows = [...offsetsOf(objects, start)].map(([, offset]) => `${pad(offset)} 00000 n \n`).join("");
            return `xref\n0 7\n0000000000 65535 f \n${rows}${row}\n`;
        },
    });
}

/**
 * The document of {@link formDocument} with 16 in use, then an update whose table lists 16 in use at offset 0: the row
 * of a reserved number over an older definition, which PDFium may keep (review R6-D02).
 * @returns The builder, signed.
 */
function reservedOverDefinition(): PdfBuilder {
    return formDocument(null)
        .update("", { table: () => "xref\n16 1\n0000000000 00000 n \n" })
        .sign();
}

/**
 * A hybrid document whose table lists 30, a number nothing uses, in use at offset 0 (review R6-D02): the row of
 * {@link freedHybrid}'s control with `n` for `f`.
 * @returns The builder, signed, with validation data.
 */
function reservedInHybrid(): PdfBuilder {
    const pdf = compressedDocument({ plain: true, hybrid: true, freed: new Map([[30, 0]]) });
    const free = "30 1\n0000000000 00000 f \n";
    if (!pdf.text.includes(free)) {
        throw new Error("The hybrid document's table has no free row of 30.");
    }

    pdf.text = pdf.text.replace(free, "30 1\n0000000000 00000 n \n");
    return pdf.sign().validationData();
}

/**
 * A document whose head of the free list, the row of object 0, is written as given (review R6-D02).
 * @param generation The row's generation: MuPDF writes 65536.
 * @returns The builder, signed, with validation data.
 */
function headOfGeneration(generation: number): PdfBuilder {
    const pdf = payDocument();
    const head = "0000000000 65535 f \n";
    if (!pdf.text.includes(head)) {
        throw new Error("The document's table has no row of object 0.");
    }

    pdf.text = pdf.text.replace(head, `0000000000 ${generation} f \n`);
    return pdf.sign().validationData();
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
    return updateWithRow(pdf, storeObjects(pdf), generation === null ? "" : freeRow(30, 6, generation));
}

/**
 * A subsection of a table with one free row.
 * @param number The number it frees.
 * @param next The next free object it names.
 * @param generation Its generation.
 * @returns The subsection.
 */
const freeRow = (number: number, next: number, generation: number): string =>
    `${number} 1\n${pad(next)} ${String(generation).padStart(5, "0")} f \n`;

/**
 * Adds an update whose table lists its objects where they stand, and more rows.
 * @param pdf The builder.
 * @param objects The objects.
 * @param rows The rows as written.
 * @returns The builder.
 */
function updateWithRow(pdf: PdfBuilder, objects: string, rows: string): PdfBuilder {
    return pdf.update(objects, {
        table: (start) =>
            `xref\n${[...offsetsOf(objects, start)].map(([n, offset]) => `${n} 1\n${pad(offset)} 00000 n \n`).join("")}${rows}`,
    });
}

/**
 * A document whose catalog validation data write in an object stream, then the document information written again by a
 * table that also frees the number 60.
 * @param next The next free object its row names, given the object stream's number.
 * @returns The builder.
 */
function freedAfterStoredCatalog(next: (container: number) => number): PdfBuilder {
    const pdf = payDocument().sign().storedCatalog();
    return updateWithRow(pdf, "5 0 obj\n<< /Producer (Word) >>\nendobj\n", freeRow(60, next(pdf.size - 2), 5));
}

/**
 * A document whose object stream has a number of four digits, signed.
 * @param container The number.
 * @returns The builder.
 */
const numberedStream = (container: number): PdfBuilder => compressedDocument({ plain: true, container }).sign();

/**
 * The same document with the object stream's number being the length of the signed file, so the first object of the
 * validation data stands at that offset. Numbers of four digits give files of one length.
 * @returns The builder, with the validation data.
 */
function streamNumberedByTheLength(): PdfBuilder {
    const { length } = numberedStream(5000).text;
    const pdf = numberedStream(length);
    if (pdf.text.length !== length) {
        throw new Error("The number of the object stream changed the length of the file.");
    }

    return pdf.validationData();
}

/**
 * A document whose catalog, wherever it is written, is an array of the same length.
 * @returns The builder, signed, with validation data.
 */
function arrayCatalog(): PdfBuilder {
    const pdf = payDocument().sign().validationData();
    pdf.text = pdf.text.replace(/<< (\/Type \/Catalog [^\n]*) >>/g, "[  $1  ]");
    return pdf;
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

/**
 * A document without information, signed as the IIT library signs one (found with a real key on 2027-01-02): its
 * trailer names as /Info the number the document's /Size gave, which nobody writes, and the information stands under
 * another number nothing refers to.
 * @returns The builder, signed; its next objects start at 10.
 */
function signedWithoutInformation(): PdfBuilder {
    const pdf = new PdfBuilder("", "", helvetica);
    pdf.information = "";
    pdf.size = 5;
    pdf.revise(
        "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
            `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n` +
            `4 0 obj\n<< /Length ${pay100.length} >>\nstream\n${pay100}\nendstream\nendobj\n`,
    );
    // The signer's objects follow the number its trailers name.
    pdf.size = 6;
    pdf.information = " /Info 5 0 R";
    pdf.sign({ extra: `9 0 obj\n${informationCopy}\nendobj\n` });
    pdf.size = 10;
    return pdf;
}

/**
 * Adds validation data under a trailer with another /Info entry.
 * @param pdf The signed builder.
 * @param information The trailer's /Info entry.
 * @param extra More objects of the update.
 * @returns The builder.
 */
function validatedUnder(pdf: PdfBuilder, information: string, extra = ""): PdfBuilder {
    pdf.information = information;
    return pdf.validationData(extra);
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
    // Every other rule of the list, a file for each: the one it refuses, and a control where no case above is one.
    refused(
        "object-zero-in-a-stream",
        "validation data whose certificate is the object 0, listed by a cross-reference stream",
        () => {
            const pdf = payDocument().sign();
            return pdf.reviseWithStream(
                storeObjects(pdf, " 0 0 R") + "0 0 obj\n<< /Length 4 >>\nstream\nCERT\nendstream\nendobj\n",
                undefined,
                { plain: true },
            );
        },
        "R6-B01",
    ),
    refused(
        "held-at-an-offset",
        "the document's object stream has the number 9 and holds another content 4, which stands at the offset 9: pdf.js takes the one it holds",
        () =>
            compressedDocument({ plain: true, container: 9, more: [[4, "<< /A 1 >>"]] })
                .sign()
                .validationData(),
        "R6-B01",
    ),
    accepted(
        "held-at-an-offset-control",
        "the same object stream holding a number no entry names (the control)",
        () =>
            compressedDocument({ plain: true, container: 9, more: [[30, "<< /A 1 >>"]] })
                .sign()
                .validationData(),
        "R6-B01",
    ),
    ...([3, 2] as const).map((index) =>
        (index === 3 ? refused : accepted)(
            `free-row-of-the-document-${index}`,
            `the document frees 30, the next free object being the object stream 6 that holds 30 at the index 3, under the generation ${index}${index === 3 ? ": pdf.js takes it for the number" : " (the control)"}`,
            () =>
                updateWithRow(compressedDocument({ plain: true, more: [[30, "<< /A 1 >>"]] }), "", freeRow(30, 6, index))
                    .sign()
                    .validationData(),
            "R6-B01",
        ),
    ),
    refused(
        "free-row-of-an-updates-stream",
        "validation data with the catalog in an object stream, then an update whose free row names that stream as the next free object",
        () => freedAfterStoredCatalog((container) => container),
        "R6-B01",
    ),
    accepted(
        "free-row-of-an-updates-stream-control",
        "the same update whose free row names no next free object (the control)",
        () => freedAfterStoredCatalog(() => 0),
        "R6-B01",
    ),
    refused(
        "stream-number-used-again",
        "validation data with the catalog in an object stream, then an update that writes the catalog in the file and another object under the stream's number",
        () => {
            const pdf = payDocument().sign().storedCatalog();
            const container = pdf.size - 2;
            return pdf.update(`${storeObjects(pdf)}${container} 0 obj\n${informationCopy}\nendobj\n`);
        },
        "R6-B01",
    ),
    refused(
        "slot-of-another-object",
        "an entry places 40 where the document's object stream holds 30",
        () =>
            compressedDocument({ plain: true, more: [[30, "<< /A 1 >>"]], placed: new Map<number, StreamEntry>([[40, [2, 6, 3]]]) })
                .sign()
                .validationData(),
        "R6-B01",
    ),
    refused(
        "slot-outside",
        "an entry places 40 at an index the document's object stream does not have",
        () =>
            compressedDocument({ plain: true, placed: new Map<number, StreamEntry>([[40, [2, 6, 9]]]) })
                .sign()
                .validationData(),
        "R6-B01",
    ),
    refused(
        "slot-gap",
        "the catalog's object stream with a parenthesis between its header and its first object, which pdf.js reads with the header",
        () =>
            payDocument()
                .sign()
                .storedCatalog({ encode: (data) => data.replace("1 0 ", "1 0)") }),
        "R6-B01",
    ),
    refused("catalog-array", "the catalog is an array", arrayCatalog, "R6-B01"),
    refused(
        "page-tree-array",
        "the root of the page tree is an array",
        () => treeDocument("[ /Type /Pages /Kids [3 0 R] /Count 1 ]"),
        "R6-B01",
    ),
    refused(
        "page-tree-stream",
        "the root of the page tree is a stream",
        () => treeDocument("<< /Type /Pages /Kids [3 0 R] /Count 1 /Length 1 >>\nstream\nq\nendstream"),
        "R6-B01",
    ),
    accepted("page-tree-control", "the same document with a dictionary there (the control)", () => treeDocument(wholeTree), "R6-B01"),
    // The token pdf.js reads with an object, a cross-reference stream, a trailer.
    refused(
        "token-after-the-page-tree",
        "a closing parenthesis after the root of the page tree: pdf.js gives it up",
        () => treeDocument(wholeTree, ")\n"),
        "R6-B01",
    ),
    refused(
        "long-word-after-the-page-tree",
        "a word of 129 characters after the root of the page tree",
        () => treeDocument(wholeTree, `${"x".repeat(129)}\n`),
        "R6-B01",
    ),
    accepted(
        "long-word-control",
        "a word of 128 characters there (the control)",
        () => treeDocument(wholeTree, `${"x".repeat(128)}\n`),
        "R6-B01",
    ),
    refused(
        "token-after-an-object-stream",
        "a closing parenthesis after the document's object stream",
        () => compressedDocument({ plain: true, after: ")\n" }).sign().validationData(),
        "R6-B01",
    ),
    refused(
        "token-after-a-cross-reference-stream",
        "a closing parenthesis after the document's cross-reference stream",
        () => followed(compressedDocument({ plain: true }), ")"),
        "R6-B01",
    ),
    refused(
        "token-after-a-trailer",
        "a closing parenthesis as the second token after the document's trailer",
        () => followed(payDocument(), "null )"),
        "R6-B01",
    ),
    accepted(
        "token-after-a-trailer-control",
        "a closing parenthesis as the third token there, which pdf.js does not read (the control)",
        () => followed(payDocument(), "null null )"),
        "R6-B01",
    ),
    refused(
        "offset-of-the-documents-object-stream",
        "the store stands at the offset that is the number of the signed document's object stream",
        streamNumberedByTheLength,
        "R6-B01",
    ),
    accepted(
        "offset-of-the-documents-object-stream-control",
        "the same document whose object stream has another number (the control)",
        () => numberedStream(5000).validationData(),
        "R6-B01",
    ),
    ...(
        [
            ["alias", "names another file's data with /F", " /F (other.bin)"],
            ["parameters", "has its parameters under /DP", " /DP << /Predictor 12 /Columns 7 >>"],
        ] as const
    ).map(([name, what, trailer]) =>
        refused(
            `cross-reference-stream-${name}`,
            `the document's cross-reference stream ${what}`,
            () => compressedDocument({ plain: true, trailer }).sign().validationData(),
            "R6-B01",
        ),
    ),
    ...(
        [
            ["end", "the end of an object alone", "\nendobj\n"],
            ["header-nul", "the header of an object with a NUL for white space", "\n4\u0000 0 obj\n"],
            [
                "trailer-after-a-table",
                "the word trailer after xref, nothing but a comment behind it",
                "\nxref 0 0 trailer%\n<< /Root 1 0 R >>\n",
            ],
            ["trailer-comment", "the word trailer before a comment and a dictionary", "\ntrailer\n% a comment\n<< /Root 1 0 R >>\n"],
        ] as const
    ).map(([name, what, certificate]) =>
        refused(
            `hidden-${name}`,
            `validation data whose certificate hides ${what}`,
            () => payDocument().sign().validationData("", certificate, false),
            "R6-B01",
        ),
    ),
    refused(
        "hidden-type",
        "validation data whose document information holds /XRef in a string: pdf.js takes the object for a cross-reference stream when it rebuilds the file",
        () => payDocument().sign().validationData("5 0 obj\n<< /Producer (/XRef ) >>\nendobj\n"),
        "R6-B01",
    ),
    accepted(
        "hidden-type-control",
        "the same with /XRefStm, another name (the control)",
        () => payDocument().sign().validationData("5 0 obj\n<< /Producer (/XRefStm) >>\nendobj\n"),
        "R6-B01",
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
    // The forms of common writers every viewer reads alike (R6-D02), each with what must stay refused beside it.
    accepted(
        "extends",
        "the document's object stream names 40 in /Extends, as the Adobe PDF Library writes it: no viewer follows it",
        () => compressedDocument({ plain: true, objectStream: " /Extends 40 0 R" }).sign().validationData(),
        "R6-D02",
    ),
    {
        name: "r6-d02-extends-defined-later",
        review: "R6-D02",
        description:
            "the same document; validation data with a copy of the document information at 40, the number /Extends names: no new object",
        client: "changed",
        server: "signature_coverage",
        build: () => {
            const pdf = compressedDocument({ plain: true, objectStream: " /Extends 40 0 R" }).sign();
            return pdf.update(storeObjects(pdf) + `40 0 obj\n${informationCopy}\nendobj\n`);
        },
    },
    accepted(
        "reserved-row",
        "the document's table lists 6 in use at offset 0 under generation 0, a number its writer reserved and never wrote (Quartz, Skia): free for every viewer",
        () => reservingDocument("0000000000 00000 n ").sign().validationData(),
        "R6-D02",
    ),
    refused(
        "reserved-row-generation-1",
        "the same row under generation 1: an entry in use that names no object",
        () => reservingDocument("0000000000 00001 n ").sign().validationData(),
        "R6-D02",
    ),
    refused(
        "reserved-row-in-an-update",
        "validation data whose table lists 6, which the document reserved, in use at offset 0: an update reserves nothing",
        () => {
            const pdf = reservingDocument("0000000000 00000 n ").sign();
            return updateWithRow(pdf, storeObjects(pdf), "6 1\n0000000000 00000 n \n");
        },
        "R6-D02",
    ),
    refused(
        "reserved-row-in-a-hybrid-table",
        "a hybrid file whose table lists 30 in use at offset 0: pdf.js and PDFium keep the row over the stream's entry (the control: r6-a02-freed-control)",
        reservedInHybrid,
        "R6-D02",
    ),
    {
        name: "r6-d02-reserved-row-over-a-definition",
        review: "R6-D02",
        description:
            "16 in use, then a table that lists it in use at offset 0; validation data defining it again: a change of the object PDFium may still show",
        client: "changed",
        server: "signature_coverage",
        build: () => regenerated(reservedOverDefinition(), 16, "<< /X1 10 0 R /X2 40 0 R >>", 0),
    },
    accepted(
        "reserved-row-over-a-definition-control",
        "the same document with validation data alone (the control)",
        () => reservedOverDefinition().validationData(),
        "R6-D02",
    ),
    accepted(
        "generation-65536",
        "the row of object 0, the head of the free list, under generation 65536, as MuPDF writes it",
        () => headOfGeneration(65536),
        "R6-D02",
    ),
    refused("generation-65537", "the row of object 0 under generation 65537", () => headOfGeneration(65537), "R6-D02"),
    refused(
        "generation-65536-of-another-number",
        "the free row of 6 under generation 65536: only object 0 may carry it",
        () => reservingDocument("0000000000 65536 f ").sign().validationData(),
        "R6-D02",
    ),
    accepted(
        "generation-65535-of-another-number",
        "the free row of 6 under generation 65535 (the control)",
        () => reservingDocument("0000000000 65535 f ").sign().validationData(),
        "R6-D02",
    ),
    {
        name: "information-never-written",
        review: "IIT-INFO",
        description:
            "a document without information: the signer's trailer names /Info 5 0 R, the validation data's /Info 5 1 R, and nobody writes 5",
        client: "signed",
        server: null,
        build: () => validatedUnder(signedWithoutInformation(), " /Info 5 1 R", `12 0 obj\n${informationCopy}\nendobj\n`),
    },
    {
        name: "information-never-written-then-defined",
        review: "IIT-INFO",
        description: "the same document whose validation data write the number 5 its trailers name",
        client: "changed",
        server: "signature_coverage",
        build: () =>
            validatedUnder(signedWithoutInformation(), " /Info 5 0 R", "5 0 obj\n<< /Producer (IIT) /Title (Pay 900) >>\nendobj\n"),
    },
    {
        name: "information-dropped",
        review: "IIT-INFO",
        description: "a document with information; validation data whose trailer names a number nobody wrote instead",
        client: "changed",
        server: "signature_coverage",
        build: () => validatedUnder(payDocument().sign(), " /Info 30 0 R"),
    },
];
