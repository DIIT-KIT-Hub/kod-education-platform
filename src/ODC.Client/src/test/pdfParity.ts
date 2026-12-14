import { offsetsOf, PdfBuilder } from "@/test/pdf";

/**
 * The cases the two PDF readers must decide alike (review R6-Y01): the client's `shared/signing/pdfSignatures.ts` and
 * the server's `PdfIncrement`. `pdfParity.test.ts` writes them into `tests/fixtures/pdf-parity` with their manifest
 * (`ODC_UPDATE_PDF_PARITY=1`) and checks the client's verdicts; the server's `PdfParityTests` reads the same files and
 * checks its own. Every file is a signed document followed by long-term data, written without compression, so its
 * bytes never depend on the version of zlib.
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

/** A form XObject that paints white over the page and writes another sum. */
const pay900 = "1 g 0 0 595 842 re f BT (Pay 900) Tj ET";

/**
 * The form 40, which paints "Pay 900" over the page.
 * @returns The object.
 */
export const form40 = (): string =>
    `40 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 595 842] /Length ${pay900.length} >>\nstream\n${pay900}\nendstream\nendobj\n`;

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
    const form = "BT (Pay 100) Tj ET";
    pdf.revise(
        "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
            `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${pdf.pageEntries} /Contents 4 0 R >>\nendobj\n` +
            `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
            `10 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 595 842] /Length ${form.length} >>\nstream\n${form}\nendstream\nendobj\n` +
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
        build: () => catalogOfGeneration(new PdfBuilder().sign(), 1),
    },
    {
        name: "r6-y02-catalog-generation-0",
        review: "R6-Y02",
        description: "validation data writing the catalog again as 1 0 obj, its table entry of generation 0 (the control)",
        client: "signed",
        server: null,
        build: () => catalogOfGeneration(new PdfBuilder().sign(), 0),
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
        build: () => sized(new PdfBuilder().sign(), (highest) => `/Size ${highest}`),
    },
    {
        name: "r6-y03-size-missing",
        review: "R6-Y03",
        description: "validation data whose trailer names no /Size",
        client: "changed",
        server: "signature_coverage",
        build: () => sized(new PdfBuilder().sign(), () => ""),
    },
    {
        name: "r6-y03-size-real",
        review: "R6-Y03",
        description: "validation data whose trailer's /Size is a real number",
        client: "changed",
        server: "signature_coverage",
        build: () => sized(new PdfBuilder().sign(), (highest) => `/Size ${highest + 1}.0`),
    },
    {
        name: "r6-y03-size-above",
        review: "R6-Y03",
        description: "validation data whose trailer's /Size is above their highest number (the control)",
        client: "signed",
        server: null,
        build: () => sized(new PdfBuilder().sign(), (highest) => `/Size ${highest + 1}`),
    },
    {
        name: "r7-y05-copy",
        review: "R7-Y05",
        description: "validation data with a copy of the document information nothing refers to, as IIT writes it",
        client: "signed",
        server: null,
        build: () => {
            const pdf = new PdfBuilder().sign();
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
            const pdf = new PdfBuilder().sign();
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
            const pdf = new PdfBuilder().sign();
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
            const pdf = new PdfBuilder(undefined, " /Names 40 0 R").sign();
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
];
