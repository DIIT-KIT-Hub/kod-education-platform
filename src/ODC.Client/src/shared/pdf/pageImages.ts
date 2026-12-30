import {
    decode,
    entryOf,
    latin1,
    nameAt,
    nullValue,
    PdfBudget,
    PdfFile,
    type PdfObject,
    type PdfValue,
} from "@/shared/signing/pdfStructure";
import { agreementLimits } from "./pdfAgreement";

/**
 * Tells how many pixels the images of a page have together.
 * @param number The page number, from 1.
 * @returns The pixels.
 */
export type PagePixels = (number: number) => Promise<number>;

/**
 * A page of the file.
 */
interface Page {
    /** Its dictionary. */
    readonly value: PdfValue;
    /** Its resources, its own or those of the node above it. */
    readonly resources: PdfValue;
}

/**
 * Something that is drawn by commands of its own: a page, a form, a pattern, a letter of a Type 3 font.
 */
interface Drawing {
    /** The streams with the commands, which count as one. */
    readonly content: readonly PdfObject[];
    /** Where the commands find what they name. */
    readonly resources: PdfValue;
}

/**
 * What the commands of a drawing say.
 */
interface Commands {
    /** Every name in them: what they use is among these. */
    readonly names: ReadonlySet<string>;
    /** The pixels of the images written among the commands themselves. */
    readonly pixels: number;
}

/** A name in the commands of a page. */
const namePattern = /\/([^\0\t\n\f\r ()<>[\]{}/%]+)/g;

/** The width or the height of an image written among the commands, and the word that ends its description. */
const inlinePattern = /\/(?:(W|Width)|H|Height)[\0\t\n\f\r ]*([+\d.]+)|\bID\b/g;

/**
 * Reads the pages of a file and finds how large the images of each are (review R6-E04). The limit pdf.js has is one for
 * every image, and it decodes all the images of a page before anything of it is drawn: a file of 37 KB with three
 * images just under the limit took 2.2 GB. Only their sizes are read here, nothing is decoded: of every image the page,
 * a form, a pattern or a letter in it, or an annotation on it uses, each counted once. An image pdf.js refuses by itself
 * is not counted, since it is never decoded.
 *
 * The strict reader of the signed files does the reading. A file it does not read counts for none: nothing is known of its
 * pages then, and the viewer already says that nothing vouches for the file.
 * @param pdf The file.
 * @param maxImage The most pixels of one image pdf.js decodes.
 * @returns What tells the pixels of a page.
 */
export async function readPagePixels(pdf: Uint8Array, maxImage: number): Promise<PagePixels> {
    // The deadline is that of the reading. A page is looked at later, when it is drawn: what is kept of the file is bounded by
    // the counts of the budget, and the commands of each page by a budget of their own.
    let stopped: number | null = null;
    const budget = new PdfBudget(agreementLimits, () => stopped ?? performance.now());
    let file: PdfFile;
    let pages: readonly Page[];
    try {
        file = await PdfFile.read(pdf, pdf.length, budget);
        pages = readPages(file, budget);
    } catch {
        return () => Promise.resolve(0);
    }

    stopped = performance.now();
    return async (number) => {
        const page = pages[number - 1];
        if (page === undefined) {
            return 0;
        }

        try {
            return await weigh(pdf, file, page, maxImage);
        } catch {
            return 0;
        }
    };
}

/**
 * Lists the pages of a file in their order.
 * @param file The file.
 * @param budget The budget of the reading.
 * @returns The pages.
 */
function readPages(file: PdfFile, budget: PdfBudget): Page[] {
    const pages: Page[] = [];
    // The nodes that hold the one being read: a node that holds itself is not gone into again.
    const above = new Set<number>();
    const enter = (value: PdfValue | undefined, inherited: PdfValue) => {
        budget.step();
        const node = file.resolve(value) ?? nullValue;
        const resources = file.resolve(entryOf(node, "Resources")) ?? inherited;
        const kids = file.resolve(entryOf(node, "Kids"));
        if (kids?.kind !== "array") {
            pages.push({ value: node, resources });
            if (pages.length > agreementLimits.maxContainerItems) {
                throw new Error("The page tree names too many pages.");
            }

            return;
        }

        const number = value?.kind === "reference" ? value.number : -1;
        if (above.has(number) || above.size >= agreementLimits.maxDepth) {
            throw new Error("The page tree holds itself.");
        }

        above.add(number);
        kids.items.forEach((kid) => enter(kid, resources));
        above.delete(number);
    };
    enter(entryOf(file.resolve(entryOf(file.trailer, "Root")), "Pages"), nullValue);
    return pages;
}

/**
 * Counts the pixels of the images a page uses.
 * @param pdf The file's bytes.
 * @param file The file.
 * @param page The page.
 * @param maxImage The most pixels of one image that is decoded.
 * @returns The pixels.
 */
async function weigh(pdf: Uint8Array, file: PdfFile, page: Page, maxImage: number): Promise<number> {
    const budget = new PdfBudget(agreementLimits);
    /** The objects met so far: an image used twice is decoded once, and a form that draws itself is read once. */
    const seen = new Set<number>();
    const pending: Drawing[] = [];
    let total = 0;
    const add = (width: number, height: number) => {
        const pixels = width * height;
        total += pixels > 0 && pixels <= maxImage ? pixels : 0;
    };

    /**
     * Follows a reference to a stream that was not met yet.
     * @param value The reference.
     * @returns The stream, or null.
     */
    const streamOf = (value: PdfValue | undefined): PdfObject | null => {
        budget.step();
        if (value?.kind !== "reference" || seen.has(value.number)) {
            return null;
        }

        const object = file.get(value.number);
        if (object?.isStream !== true) {
            return null;
        }

        seen.add(value.number);
        return object;
    };

    /**
     * Takes a stream a drawing uses: an image counts, whatever else has commands of its own is looked at later.
     * @param value The reference to it.
     * @param resources The resources of the drawing, for a form that names none.
     */
    const use = (value: PdfValue | undefined, resources: PdfValue): void => {
        const object = streamOf(value);
        if (object === null) {
            return;
        }

        if (nameAt(object.value, "Subtype") !== "Image") {
            pending.push({ content: [object], resources: file.resolve(entryOf(object.value, "Resources")) ?? resources });
            return;
        }

        const side = (short: string, long: string) => {
            const size = file.resolve(entryOf(object.value, short) ?? entryOf(object.value, long));
            return size?.kind === "number" ? size.value : 0;
        };
        add(side("W", "Width"), side("H", "Height"));
        use(entryOf(object.value, "SMask"), resources);
        use(entryOf(object.value, "Mask"), resources);
    };

    pending.push({ content: contentOf(file, page), resources: page.resources });
    for (const appearance of appearancesOf(file, page)) {
        use(appearance, page.resources);
    }

    for (let drawing = pending.pop(); drawing !== undefined; drawing = pending.pop()) {
        const { resources } = drawing;
        const commands = await readCommands(pdf, drawing.content, maxImage, budget);
        total += commands?.pixels ?? 0;
        const used = (category: string): PdfValue[] => {
            const all = file.resolve(entryOf(resources, category));
            // Commands that cannot be read may use anything.
            return all?.kind === "dictionary"
                ? [...all.entries].filter(([name]) => commands === null || commands.names.has(name)).map(([, value]) => value)
                : [];
        };
        for (const value of [...used("XObject"), ...used("Pattern")]) {
            use(value, resources);
        }

        for (const state of used("ExtGState")) {
            use(entryOf(file.resolve(entryOf(file.resolve(state), "SMask")), "G"), resources);
        }

        for (const value of used("Font")) {
            const font = file.resolve(value);
            const letters = file.resolve(entryOf(font, "CharProcs"));
            if (nameAt(font, "Subtype") === "Type3" && letters?.kind === "dictionary") {
                const own = file.resolve(entryOf(font, "Resources")) ?? resources;
                letters.entries.forEach((letter) => use(letter, own));
            }
        }
    }

    return total;
}

/**
 * Finds the streams with the commands of a page.
 * @param file The file.
 * @param page The page.
 * @returns The streams, in their order.
 */
function contentOf(file: PdfFile, page: Page): PdfObject[] {
    const given = entryOf(page.value, "Contents");
    const contents = file.resolve(given);
    const parts = contents?.kind === "array" ? contents.items : [given];
    return parts.flatMap((part) => {
        const object = part?.kind === "reference" ? file.get(part.number) : undefined;
        return object?.isStream === true ? [object] : [];
    });
}

/**
 * Finds how the annotations of a page look: their normal appearances, one or one per state.
 * @param file The file.
 * @param page The page.
 * @returns What names them.
 */
function appearancesOf(file: PdfFile, page: Page): (PdfValue | undefined)[] {
    const annotations = file.resolve(entryOf(page.value, "Annots"));
    if (annotations?.kind !== "array") {
        return [];
    }

    return annotations.items.flatMap((annotation) => {
        const normal = entryOf(file.resolve(entryOf(file.resolve(annotation), "AP")), "N");
        const states = file.resolve(normal);
        // A stream resolves to its dictionary: only the object tells them apart, so both ways are offered.
        return states?.kind === "dictionary" ? [normal, ...states.entries.values()] : [normal];
    });
}

/**
 * Reads what the commands of a drawing name.
 * @param pdf The file's bytes.
 * @param content The streams of the commands.
 * @param maxImage The most pixels of one image that is decoded.
 * @param budget The budget of the page.
 * @returns What they say, or null when they cannot be read.
 */
async function readCommands(
    pdf: Uint8Array,
    content: readonly PdfObject[],
    maxImage: number,
    budget: PdfBudget,
): Promise<Commands | null> {
    let text = "";
    try {
        for (const { dataStart, dataLength, value } of content) {
            // pdf.js reads the streams of a page as one, with nothing between them.
            text += latin1(await decode(pdf, dataStart, dataLength, value, budget));
        }
    } catch {
        return null;
    }

    const names = new Set<string>();
    for (const [, name = ""] of text.matchAll(namePattern)) {
        names.add(name.replace(/#([\da-fA-F]{2})/g, (_, code: string) => String.fromCharCode(Number.parseInt(code, 16))));
    }

    let pixels = 0;
    let [width, height] = [0, 0];
    for (const [word, isWidth, size] of text.matchAll(inlinePattern)) {
        if (word !== "ID") {
            [width, height] = isWidth === undefined ? [width, Number(size)] : [Number(size), height];
            continue;
        }

        pixels += width * height > 0 && width * height <= maxImage ? width * height : 0;
        [width, height] = [0, 0];
    }

    return { names, pixels };
}
