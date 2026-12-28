import { bytes, helvetica, offsetsOf, pad, PdfBuilder } from "./pdf";

/**
 * Writes unsigned PDFs for the tests of the check before a file is shown (`shared/pdf/pdfAgreement.ts`, reviews R6-C01, R6-D03).
 */

/** The sum the cross-reference of the files names: what PDFium, poppler and pypdf show. */
export const namedSum = "Pay 900 UAH";

/** The sum only the raw bytes hold: what a program that rebuilds the cross-reference shows. */
export const hiddenSum = "Pay 100 UAH";

/**
 * The content of the page, object 4.
 * @param sum The sum on it.
 * @returns The object.
 */
function content(sum: string): string {
    const text = `BT /F1 24 Tf 72 700 Td (${sum}) Tj ET`;
    return `4 0 obj\n<< /Length ${text.length} >>\nstream\n${text}\nendstream\nendobj\n`;
}

/** A document of one page: the catalog, the page tree, the page and its content with the {@link namedSum}. */
const objects =
    "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
    `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R >>\nendobj\n${content(namedSum)}`;

/**
 * Writes the rows of a cross-reference table for the objects 0 to 4.
 * @param at Where the objects start in the file.
 * @param first The row of object 0.
 * @returns The table.
 */
function table(at: number, first = "0000000000 65535 f "): string {
    const offsets = offsetsOf(objects, at);
    const rows = [1, 2, 3, 4].map((number) => `${pad(offsets.get(number) ?? 0)} 00000 n \n`);
    return `xref\n0 5\n${first}\n${rows.join("")}`;
}

/**
 * A file that holds two sums: its cross-reference names {@link namedSum}, and another definition of the same content, which
 * no cross-reference names, stands after it with {@link hiddenSum}.
 * @param damaged Whether object 0 is listed in use: pdf.js then gives the cross-reference up, rebuilds it from the raw
 * bytes and shows the hidden sum without a word, while other programs show the named one. Else every program shows the
 * named one.
 * @returns The file.
 */
export function twoSums(damaged: boolean): Uint8Array<ArrayBuffer> {
    const header = "%PDF-1.7\n";
    const body = header + objects + content(hiddenSum);
    const rows = table(header.length, damaged ? "0000000009 00000 n " : undefined);
    return bytes(`${body}${rows}trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n${body.length}\n%%EOF\n`);
}

/**
 * A file saved for fast web view: a linearization dictionary and the first cross-reference at its beginning, the other
 * objects and the main cross-reference after them.
 * @param named The section the last `startxref` names: the first one, as the specification has it, or the main one, which
 * pdf.js passes over for the first.
 * @returns The file.
 */
export function linearized(named: "first" | "main"): Uint8Array<ArrayBuffer> {
    // Every number has ten digits, so the parts are as long with zeros as with the offsets.
    const write = (length: number, main: number) => {
        const dictionary =
            `%PDF-1.7\n5 0 obj\n<< /Linearized 1 /L ${pad(length)} /H [${pad(main)} ${pad(1)}] /O 3 /E ${pad(main)} /N 1 ` +
            `/T ${pad(main)} >>\nendobj\n`;
        const first = `xref\n5 1\n${pad(9)} 00000 n \ntrailer\n<< /Size 6 /Root 1 0 R /Prev ${pad(main)} >>\nstartxref\n0\n%%EOF\n`;
        const start = dictionary.length + first.length;
        const end = start + objects.length;
        const text =
            `${dictionary}${first}${objects}${table(start)}trailer\n<< /Size 5 /Root 1 0 R >>\n` +
            `startxref\n${pad(named === "first" ? dictionary.length : end)}\n%%EOF\n`;
        return { text, end };
    };
    const draft = write(0, 0);
    return bytes(write(draft.text.length, draft.end).text);
}

/**
 * What differs from a sound page tree in {@link pageTree}: the entries of its dictionaries.
 */
export interface PageTree {
    /** The root, object 2, with the page 3 and the node 6. */
    readonly root?: string;
    /** The first page, object 3. */
    readonly first?: string;
    /** The node between the root and the second page, object 6. */
    readonly node?: string;
    /** The second page, object 7. */
    readonly second?: string;
    /** More entries of the content of both pages, object 4. */
    readonly content?: string;
    /** Another root, object 8, which the catalog then names instead of object 2. */
    readonly otherRoot?: string;
}

/**
 * A file of two pages, the second one under a node of its own (review R6-D03).
 * @param tree What differs from a sound tree.
 * @returns The file.
 */
export function pageTree(tree: PageTree = {}): Uint8Array<ArrayBuffer> {
    const text = "BT /F1 24 Tf 72 700 Td (order) Tj ET";
    const page = ` /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R`;
    return new PdfBuilder("").revise(
        [
            `1 0 obj\n<< /Type /Catalog /Pages ${tree.otherRoot === undefined ? 2 : 8} 0 R >>\nendobj\n`,
            `2 0 obj\n<< ${tree.root ?? "/Type /Pages /Kids [3 0 R 6 0 R] /Count 2"} >>\nendobj\n`,
            `3 0 obj\n<< ${tree.first ?? "/Type /Page /Parent 2 0 R"}${page} >>\nendobj\n`,
            `4 0 obj\n<< /Length ${text.length}${tree.content ?? ""} >>\nstream\n${text}\nendstream\nendobj\n`,
            "5 0 obj\n<< /Producer (Word) >>\nendobj\n",
            `6 0 obj\n<< ${tree.node ?? "/Type /Pages /Parent 2 0 R /Kids [7 0 R] /Count 1"} >>\nendobj\n`,
            `7 0 obj\n<< ${tree.second ?? "/Type /Page /Parent 6 0 R"}${page} >>\nendobj\n`,
            tree.otherRoot === undefined ? "" : `8 0 obj\n<< ${tree.otherRoot} >>\nendobj\n`,
        ].join(""),
    ).bytes;
}
