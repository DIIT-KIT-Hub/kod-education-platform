import {
    checkFileEndsAsViewersRead,
    collectReferences,
    entryOf,
    integerOf,
    latin1,
    malformed,
    nameAt,
    nullValue,
    PdfBudget,
    PdfFile,
    pdfLimits,
    PdfParser,
    pdfTailLength,
    same,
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
 * limits), is not known to be read alike. The checks of this module add what programs are known to read in two ways in a
 * whole cross-reference: the page tree and the filters of a stream (review R6-D03). They are a list of known
 * disagreements, not a proof that there are no others (`docs/threat-model.md`).
 * @param pdf The file.
 * @param limits The limits of the reading.
 * @returns Whether the structure of the file holds nothing known to be read in two ways.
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
        checkPageTree(file, budget);
        checkStreams(pdf, file, budget);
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

/**
 * A node of the page tree whose kids are being gone through.
 */
interface PageNode {
    /** Its dictionary. */
    readonly value: PdfValue;
    /** Whether it is the root of the tree. */
    readonly isRoot: boolean;
    /** The numbers its kids may name as their parent: its own, and those of exact copies of the root met so far. */
    readonly names: Set<number>;
    /** How many pages it says stand under it. */
    readonly count: number;
    /** Its kids. */
    readonly kids: readonly PdfValue[];
    /** The place of the kid to read next. */
    next: number;
    /** How many pages were found under it so far. */
    pages: number;
}

/**
 * Refuses a page tree programs walk in different ways (review R6-D03). Some pass over a node by its /Count, others open
 * its /Kids; some know a page by its /Type, others by the lack of /Kids: a node with `/Count 0`, or a `/Page` with kids,
 * showed one sum here and another in PDFium. So a node with kids is a `/Pages` whose /Count is the number of pages under
 * it, any other a `/Page`; each names the node that holds it as its /Parent, from which it inherits its size and its
 * resources; and no node with kids stands in the tree twice, itself under itself least of all. A page may: every program
 * shows it once more (review R6-E06). One other parent is taken: an exact copy of the root, from which a page
 * inherits the same. The library that signs PDF files here (IIT) writes the root again under a new number and names that
 * one in the catalog, while the pages keep naming the former.
 * @param file The file.
 * @param budget The budget of the reading.
 */
function checkPageTree(file: PdfFile, budget: PdfBudget): void {
    const seen = new Set<number>();
    const open: PageNode[] = [];
    const enter = (value: PdfValue | undefined, above: PageNode | null) => {
        const node = readPageNode(file, value, above, seen, budget);
        if (node !== null) {
            open.push(node);
        }

        return node === null;
    };
    if (enter(entryOf(file.resolve(entryOf(file.trailer, "Root")), "Pages"), null)) {
        throw malformed("The root of the page tree is a page.");
    }

    for (let node = open.at(-1); node !== undefined; node = open.at(-1)) {
        budget.step();
        if (node.next < node.kids.length) {
            node.pages += enter(node.kids[node.next++], node) ? 1 : 0;
            continue;
        }

        if (node.pages !== node.count) {
            throw malformed("A node of the page tree counts other pages than stand under it.");
        }

        open.pop();
        const above = open.at(-1);
        if (above !== undefined) {
            above.pages += node.pages;
        }
    }
}

/**
 * Reads a node of the page tree and checks what it says of itself ({@link checkPageTree}).
 * @param file The file.
 * @param value What names it.
 * @param above The node that holds it; null for the root.
 * @param seen The numbers of the nodes with kids read so far; its own is added.
 * @param budget The budget of the reading.
 * @returns The node, or null for a page.
 */
function readPageNode(
    file: PdfFile,
    value: PdfValue | undefined,
    above: PageNode | null,
    seen: Set<number>,
    budget: PdfBudget,
): PageNode | null {
    if (value?.kind !== "reference" || seen.has(value.number)) {
        throw malformed("The page tree names a node otherwise than by a reference, or names one with kids twice.");
    }

    const node = file.resolve(value);
    if (node?.kind !== "dictionary" || file.get(value.number)?.isStream === true) {
        throw malformed("A node of the page tree is no dictionary.");
    }

    const parent = node.entries.get("Parent");
    if (above === null ? parent !== undefined && parent.kind !== "null" : !namesParent(file, parent, above, budget)) {
        throw malformed("A node of the page tree names another parent than the node that holds it.");
    }

    const type = nameAt(node, "Type");
    if (!node.entries.has("Kids") && type === "Page") {
        return null;
    }

    const kids = file.resolve(node.entries.get("Kids"));
    const count = integerOf(file.resolve(node.entries.get("Count")));
    if (type !== "Pages" || kids?.kind !== "array" || count === null) {
        throw malformed("A node of the page tree is neither a page nor a node with kids and their count.");
    }

    seen.add(value.number);
    return { value: node, isRoot: above === null, names: new Set([value.number]), count, kids: kids.items, next: 0, pages: 0 };
}

/**
 * Tells whether a node names the one that holds it as its parent: that very node or, for the root, an exact copy of it.
 * @param file The file.
 * @param parent What it names.
 * @param above The node that holds it.
 * @param budget The budget of the reading.
 * @returns Whether it does.
 */
function namesParent(file: PdfFile, parent: PdfValue | undefined, above: PageNode, budget: PdfBudget): boolean {
    if (parent?.kind !== "reference") {
        return false;
    }

    if (!above.names.has(parent.number)) {
        if (!above.isRoot || !same(file.resolve(parent), above.value, budget)) {
            return false;
        }

        // Compared once, however many pages name it.
        above.names.add(parent.number);
    }

    return true;
}

/**
 * Refuses a stream with /F or /DP in its dictionary (review R6-D03): pdf.js takes them for the short names of /Filter and
 * /DecodeParms, which only an inline image has, while in a stream /F names a file outside and other programs pass both
 * over, so each decodes another content. Only the dictionaries of streams are built, for the limits of the reading.
 * @param pdf The file.
 * @param file Its cross-reference.
 * @param budget The budget of the reading.
 */
function checkStreams(pdf: Uint8Array, file: PdfFile, budget: PdfBudget): void {
    for (const number of file.numbers()) {
        budget.step();
        const entry = file.entry(number);
        // An object stream holds no streams.
        if (entry?.type !== 1) {
            continue;
        }

        const parser = new PdfParser(pdf, entry.value, pdf.length, budget);
        parser.tryReadObjectHeader();
        parser.readValue(false);
        const dictionary = parser.tryReadKeyword("stream") ? file.get(number)?.value : undefined;
        if (entryOf(dictionary, "F") !== undefined || entryOf(dictionary, "DP") !== undefined) {
            throw malformed("A stream has /F or /DP, which programs read in two ways.");
        }
    }
}
