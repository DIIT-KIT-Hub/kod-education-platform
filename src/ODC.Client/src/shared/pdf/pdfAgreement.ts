import {
    checkFileEndsAsViewersRead,
    collectReferences,
    entryOf,
    latin1,
    malformed,
    nullValue,
    PdfBudget,
    PdfFile,
    pdfLimits,
    PdfParser,
    pdfTailLength,
    type PdfLimits,
    type PdfValue,
} from "@/shared/signing/pdfStructure";

/**
 * The limits of the check before a file is shown: those of the signed files, but it works in the page and must not hold
 * it for long. A file that needs more is not said to be read alike.
 */
export const agreementLimits: PdfLimits = { ...pdfLimits, deadline: 3000 };

/** Where pdf.js looks for the end of the linearization dictionary: the first bytes of the file. */
const linearizationHead = 1024;

/**
 * Tells whether every program reads the same document in a file (review R6-C01). pdf.js says nothing when the
 * cross-reference of a file is damaged: it rebuilds it from whatever the raw bytes hold, so a crafted file shows one
 * sum here and another one in PDFium or poppler. The strict reader of the signed files (`shared/signing/pdfStructure.ts`)
 * refuses every structure known to do that; what it refuses, and what it cannot read (an encrypted file, one beyond the
 * limits), is not known to be read alike.
 * @param pdf The file.
 * @param limits The limits of the reading.
 * @returns Whether nothing in the structure of the file is read in two ways.
 */
export async function readsAlike(pdf: Uint8Array, limits: PdfLimits = agreementLimits): Promise<boolean> {
    try {
        const budget = new PdfBudget(limits);
        const file = await PdfFile.read(pdf, pdf.length, budget);
        if (entryOf(file.trailer, "Encrypt") !== undefined) {
            // The object streams of an encrypted file cannot be read without its key.
            return false;
        }

        checkEnd(pdf, budget);
        checkLinearization(pdf, file, budget);
        await file.openLastDefinitions();
        file.checkObjects();
        checkFreedObjects(file, budget);
        return true;
    } catch {
        // Refused by the reader, or a failure of the reader itself: either way nothing vouches for the file.
        return false;
    }
}

/**
 * Checks that every viewer finds the last `startxref`. Only the end of the file is handed on: a linearized file has a
 * rule of its own here ({@link checkLinearization}).
 * @param pdf The file.
 * @param budget The budget of the reading.
 */
function checkEnd(pdf: Uint8Array, budget: PdfBudget): void {
    const from = Math.max(0, pdf.length - pdfTailLength);
    const keyword = latin1(pdf.subarray(from)).lastIndexOf("startxref");
    if (keyword < 0) {
        throw malformed("The last startxref is too far from the end of the file.");
    }

    checkFileEndsAsViewersRead(pdf.subarray(from + keyword), budget);
}

/**
 * Checks a file saved for fast web view. pdf.js reads the cross-reference after the linearization dictionary of such a
 * file in place of the one its last `startxref` names. A signed file is never one (its updates make /L stale), so the
 * reader of signed files refuses it; an original often is, and is read alike when both are the same section, as the
 * specification has it.
 * @param pdf The file.
 * @param file Its cross-reference.
 * @param budget The budget of the reading.
 */
function checkLinearization(pdf: Uint8Array, file: PdfFile, budget: PdfBudget): void {
    const parser = new PdfParser(pdf, 0, pdf.length, budget);
    parser.skipBlank();
    // The numbers of the header count in any form, as pdf.js takes them.
    const headed = parser.tryReadNumber() !== null && parser.tryReadNumber() !== null && parser.tryReadKeyword("obj");
    const first = headed ? parser.readValue(true) : nullValue;
    const length = entryOf(first, "L");
    if (entryOf(first, "Linearized") === undefined || length === undefined) {
        return;
    }

    if (length.kind !== "number" || !Number.isInteger(length.value)) {
        throw malformed("The file's linearization dictionary names its length otherwise than by a whole number.");
    }

    if (length.value !== pdf.length) {
        // Stale after an update: every viewer ignores it.
        return;
    }

    const end = latin1(pdf.subarray(0, linearizationHead)).indexOf("endobj");
    if (end < 0 || skipWhite(pdf, end + "endobj".length) !== skipWhite(pdf, file.startXref)) {
        throw malformed("The first cross-reference of a linearized file is not the one its last startxref names.");
    }
}

/**
 * Skips the white space pdf.js skips before a cross-reference.
 * @param pdf The file.
 * @param from Where to start.
 * @returns The offset of the first other byte.
 */
function skipWhite(pdf: Uint8Array, from: number): number {
    let at = from;
    while ([0x09, 0x0a, 0x0d, 0x20].includes(pdf[at] ?? -1)) {
        at++;
    }

    return at;
}

/**
 * Refuses a file whose pages or form refer to an object a newer section freed: PDFium still shows the former definition
 * behind the free row of a table, pdf.js shows nothing. A freed object nothing shown refers to is an ordinary trace of
 * editing.
 * @param file The file.
 * @param budget The budget of the reading.
 */
function checkFreedObjects(file: PdfFile, budget: PdfBudget): void {
    const catalog = file.resolve(entryOf(file.trailer, "Root"));
    const pending: PdfValue[] = [];
    for (const key of ["Pages", "AcroForm", "OCProperties"]) {
        pending.push(entryOf(catalog, key) ?? nullValue);
    }

    const seen = new Set<number>();
    for (let value = pending.pop(); value !== undefined; value = pending.pop()) {
        const references = new Set<number>();
        collectReferences(value, references);
        for (const number of references) {
            budget.step();
            if (seen.has(number)) {
                continue;
            }

            seen.add(number);
            if (file.inUse(number)) {
                pending.push(file.get(number)?.value ?? nullValue);
            } else if (file.everUsed(number)) {
                throw malformed("The pages refer to an object a newer section freed.");
            }
        }
    }
}
