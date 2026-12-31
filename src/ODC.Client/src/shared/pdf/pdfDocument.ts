import type { PDFDocumentLoadingTask, PDFDocumentProxy, PDFPageProxy } from "pdfjs-dist";
import type { OptionalContentConfig } from "pdfjs-dist/types/src/display/optional_content_config";
import type { PDFObjects } from "pdfjs-dist/types/src/display/pdf_objects";
import { readPagePixels } from "./pageImages";
import { PixelRoom } from "./pixelRoom";
import { readsAlike } from "./pdfAgreement";

/**
 * Why a file cannot be shown: its bytes are not the registered ones (`changed`), it needs a password, it cannot be read
 * as a PDF (`broken`), it has more pages than the viewer shows (`long`), or the viewer itself did not start
 * (`unavailable`: its code or its worker did not load, or the worker died).
 */
export type PdfProblem = "changed" | "password" | "broken" | "long" | "unavailable";

/**
 * A file the viewer does not show, with the reason.
 */
export class PdfError extends Error {
    /**
     * Creates the error.
     * @param problem The reason.
     */
    constructor(readonly problem: PdfProblem) {
        super(`The PDF cannot be shown: ${problem}`);
        this.name = "PdfError";
    }
}

/**
 * The size of a page in PDF points (1/72 inch), as it is turned for reading.
 */
export interface PageSize {
    readonly width: number;
    readonly height: number;
}

/**
 * A page drawn for the screen.
 */
export interface DrawnPage {
    /** The picture of the page. */
    readonly canvas: HTMLCanvasElement;
    /** Its text, invisible over the picture: for selecting and for screen readers. */
    readonly text: HTMLDivElement;
    /** Whether the page has any text (a scan has none). */
    readonly hasText: boolean;
    /** Whether everything of the page was drawn: false when an image, a font, a form value or another part of it could not be. */
    readonly complete: boolean;
    /**
     * Whether a layer hides something of the page: one that is off, or a rule about layers that are all on, of which the file
     * as a whole says nothing (review R6-E06).
     */
    readonly hidesLayers: boolean;
}

/**
 * An open PDF.
 */
export interface PdfDocument {
    /** The sizes of its pages, in order. */
    readonly pages: readonly PageSize[];
    /** Whether the file, a page or a form field of it holds scripts. They never run here, so another program may show it differently. */
    readonly scripted: boolean;
    /** Whether the file is an XFA form, whose content only some programs build. */
    readonly dynamicForm: boolean;
    /** Whether the file has layers that are switched off: other programs can show or print them (review R3-C06). */
    readonly layered: boolean;
    /** Whether a page has something that is printed but not shown on a screen (review R3-C06). */
    readonly printOnly: boolean;
    /** Whether other files are embedded in the file (review R3-C06). */
    readonly attached: boolean;
    /**
     * Whether nothing vouches that other programs read the same document in the file (`readsAlike`): its structure is
     * damaged, encrypted or beyond what the cabinet checks.
     */
    readonly doubtful: boolean;
    /**
     * Draws a page.
     * @param number The page number, from 1.
     * @param width The width on the screen, in CSS pixels.
     * @param signal Stops the drawing.
     * @returns The drawn page.
     */
    readonly draw: (number: number, width: number, signal: AbortSignal) => Promise<DrawnPage>;
}

/** The most pages the viewer shows: each is an element of the page, and a longer file is easier to read elsewhere. */
export const maxPages = 2000;

/** The most pixels of one canvas: iOS draws nothing on a larger one. */
const maxCanvasPixels = 16_777_216;

/**
 * The most pixels of one image of a file (review R6-D04): a few kilobytes may hold an image of 35 000 by 35 000 pixels, and
 * decoding it closed the tab. pdf.js refuses a larger one before decoding it, like any other part of a page it cannot
 * read: the page is shown without it and named as not whole.
 */
const maxImagePixels = 100_000_000;

/**
 * The most pixels of all the images of one page together (review R6-E04): pdf.js decodes every image of a page before it
 * draws, and three images just under the limit above took 2.2 GB. A page beyond it is not drawn and is named as not whole.
 */
export const maxPagePixels = 200_000_000;

/** How many pages are asked for their size, or for their scripts, at once. */
const pagesAtOnce = 50;

/** How long the worker may take to let go of a file before it is stopped anyway, in milliseconds. */
const farewell = 1000;

/** The module of pdf.js. */
type PdfJs = typeof import("pdfjs-dist");

/**
 * What the viewer reads of an annotation: a form field, a comment, a stamp (pdf.js gives them without types).
 */
interface Annotation {
    readonly id: string;
    readonly annotationType: number;
    readonly annotationFlags?: number;
    readonly rect?: readonly number[];
    readonly fieldType?: string | null;
    readonly fieldValue?: unknown;
    readonly hasAppearance?: boolean;
    readonly combo?: boolean;
    readonly checkBox?: boolean;
    readonly radioButton?: boolean;
    readonly exportValue?: unknown;
    readonly buttonValue?: unknown;
}

/**
 * What was drawn of an annotation.
 */
interface Drawn {
    /** How many commands its drawing has. */
    commands: number;
    /** Whether they show a text or an image. */
    content: boolean;
}

/**
 * What pdf.js calls with each part of a page's commands as the worker sends it.
 */
interface CommandReceiver {
    _renderPageChunk?: (part: { readonly lastChunk: boolean }, state: unknown) => void;
}

/**
 * The text a page with layers writes.
 */
interface LayeredText {
    /** Its letters without the white space, in the order the page writes them. */
    readonly letters: string;
    /** Whether each of them stands on a layer that is not shown. */
    readonly hidden: readonly boolean[];
    /** Whether the page has anything, a text or not, that its layers do not show. */
    readonly hides: boolean;
}

/** The text of a page, as pdf.js gives it. */
type TextContent = Awaited<ReturnType<PDFPageProxy["getTextContent"]>>;

/**
 * How many letters ahead a piece of a page's text is looked for: far more than a page writes without giving them as text,
 * and few enough for a page of many pieces that are not there.
 */
const lettersAhead = 10_000;

/** The flag of an annotation nobody sees, on a screen or on paper. */
const hiddenFlag = 2;

/** The flag of an annotation that is printed. */
const printFlag = 4;

/** The flag of an annotation (a form field too) that is not shown on a screen, by any program. */
const noView = 32;

/** The pages whose commands came to the end ({@link watchEnd}). */
const readToEnd = new WeakSet<PDFPageProxy>();

/**
 * Opens a PDF with pdf.js. The file is parsed in a Web Worker of its own under a Content-Security-Policy that gives it no
 * network and no scripts (`SecurityHeadersMiddleware.PdfWorkerContentSecurityPolicy`): the page hands it the bytes, the
 * fonts and the decoders. pdf.js draws the pages on canvases; it never runs the scripts of a PDF, since its script
 * sandbox is neither shipped nor asked for. The library is loaded only when the first file is opened.
 *
 * Left to itself, pdf.js skips what it cannot read and says nothing, but a signer must know of it. So the file is read
 * strictly (`stopAtErrors`), and a page that fails so, or lacks something (`isComplete`), is drawn once more from a
 * tolerant reading, which shows what can be shown, and is reported as incomplete. Neither does pdf.js tell that it
 * rebuilt a damaged file, and may show another document than the programs others open it with: the structure is read by
 * the cabinet's strict reader too, once per file, and a file that one refuses is reported as doubtful (review R6-C01). What
 * the file holds beside what a screen shows — scripts, layers that are off, parts only for printing, embedded files — is
 * told too (reviews R6-C03, R3-C06).
 * @param bytes The file; the caller keeps its bytes (the worker gets a copy).
 * @param signal Closes the file: its worker is stopped and its memory is given back.
 * @returns The open file.
 */
export async function openPdf(bytes: ArrayBuffer, signal: AbortSignal): Promise<PdfDocument> {
    const pdfjs = await import("pdfjs-dist").catch(() => {
        throw new PdfError("unavailable");
    });
    signal.throwIfAborted();

    // The build puts the worker, the fonts, the character maps and the decoders there (vite.config.ts).
    const folder = `/assets/pdf/${pdfjs.version}/`;
    const port = new Worker(`${folder}pdf.worker.min.js`, { type: "module", name: "pdf" });
    const died = new Promise<never>((_, reject) => {
        port.addEventListener("error", () => reject(new PdfError("unavailable")));
    });
    // Whoever waits for the worker sees the failure; with nobody waiting it is no error of the page.
    died.catch(() => undefined);

    // The types of pdf.js know no other port than its default, null.
    const worker = new pdfjs.PDFWorker({ port: port as unknown as null });
    const tasks: PDFDocumentLoadingTask[] = [];
    const read = (strict: boolean) => {
        signal.throwIfAborted();
        const task = pdfjs.getDocument({
            // pdf.js moves the buffer to the worker and leaves it empty here: the caller still signs these bytes.
            data: new Uint8Array(bytes.slice(0)),
            worker,
            stopAtErrors: strict,
            maxImageSize: maxImagePixels,
            useWorkerFetch: false,
            cMapUrl: `${folder}cmaps/`,
            standardFontDataUrl: `${folder}standard_fonts/`,
            wasmUrl: `${folder}wasm/`,
            enableXfa: false,
            verbosity: pdfjs.VerbosityLevel.ERRORS,
        });
        tasks.push(task);
        return task.promise;
    };
    signal.addEventListener("abort", () => close(tasks, port), { once: true });

    const file = await Promise.race([read(true), died]).catch((error: unknown) => {
        signal.throwIfAborted();
        throw asPdfError(pdfjs, error);
    });
    if (file.numPages > maxPages) {
        throw new PdfError("long");
    }

    const [pages, scripted, dynamicForm, layered, unseen, alike, pagePixels] = await Promise.race([
        Promise.all([
            sizesOf(file),
            isScripted(file),
            isDynamicForm(file),
            file.getOptionalContentConfig().then(hasLayersOff, () => false),
            findUnseen(pdfjs, file),
            readsAlike(new Uint8Array(bytes)),
            readPagePixels(new Uint8Array(bytes), maxImagePixels),
        ]),
        died,
    ]);
    signal.throwIfAborted();

    /** The pages the strict reading did not draw whole. */
    const damaged = new Set<number>();
    let tolerant: Promise<PDFDocumentProxy> | undefined;
    const room = new PixelRoom(maxPagePixels);
    const draw = async (number: number, width: number, stop: AbortSignal): Promise<DrawnPage> => {
        // Before either reading is asked for the page: asking for its commands decodes its images.
        const pixels = await pagePixels(number);
        if (pixels > maxPagePixels) {
            throw new Error("The images of the page are too large together.");
        }

        stop.throwIfAborted();
        return room.run(pixels, stop, () => drawIn(number, width, stop));
    };
    const drawIn = async (number: number, width: number, stop: AbortSignal): Promise<DrawnPage> => {
        if (!damaged.has(number)) {
            const drawn = await drawPage(pdfjs, file, number, width, stop).catch(() => null);
            stop.throwIfAborted();
            if (drawn?.complete) {
                return drawn;
            }

            damaged.add(number);
        }

        tolerant ??= read(false);
        return { ...(await drawPage(pdfjs, await tolerant, number, width, stop)), complete: false };
    };
    return {
        pages,
        scripted,
        dynamicForm,
        layered,
        ...unseen,
        doubtful: !alike,
        draw: (number, width, stop) => Promise.race([draw(number, width, stop), died]),
    };
}

/**
 * Closes a file: pdf.js lets go of its fonts and pages, then the worker is stopped (one busy with a file it cannot
 * finish does not answer, so it is not waited for long).
 * @param tasks The readings of the file.
 * @param port The worker.
 */
function close(tasks: readonly PDFDocumentLoadingTask[], port: Worker): void {
    const stop = () => port.terminate();
    const timer = setTimeout(stop, farewell);
    void Promise.allSettled(tasks.map((task) => task.destroy())).then(() => {
        clearTimeout(timer);
        stop();
    });
}

/**
 * Names the reason pdf.js refused a file.
 * @param pdfjs The library.
 * @param error What it threw.
 * @returns The error for the viewer.
 */
function asPdfError(pdfjs: PdfJs, error: unknown): PdfError {
    if (error instanceof PdfError) {
        return error;
    }

    return new PdfError(error instanceof pdfjs.PasswordException ? "password" : "broken");
}

/**
 * Tells whether a file is an XFA form.
 * @param file The file.
 * @returns Whether it is; false when its description cannot be read.
 */
async function isDynamicForm(file: PDFDocumentProxy): Promise<boolean> {
    try {
        const { info } = await file.getMetadata();
        return (info as { readonly IsXFAPresent?: unknown }).IsXFAPresent === true;
    } catch {
        return false;
    }
}

/**
 * Tells whether a file holds scripts (review R6-C03): of the document (its opening, its other events, its named scripts),
 * of a form field or of a page. pdf.js has an answer of its own (`hasJSActions`), but it takes every signature field for
 * a script and does not look at the pages.
 * @param file The file.
 * @returns Whether it does; a part that cannot be read counts for none.
 */
async function isScripted(file: PDFDocumentProxy): Promise<boolean> {
    if (hasActions(await file.getJSActions().catch(() => null))) {
        return true;
    }

    const fields = await file.getFieldObjects().catch(() => null);
    for (const widgets of fields?.values() ?? []) {
        if (widgets.some((widget) => "actions" in widget && hasActions(widget.actions))) {
            return true;
        }
    }

    for (let from = 1; from <= file.numPages; from += pagesAtOnce) {
        const found = await Promise.all(
            pagesFrom(file, from).map(async (number) => {
                try {
                    return hasActions(await (await file.getPage(number)).getJSActions());
                } catch {
                    return false;
                }
            }),
        );
        if (found.includes(true)) {
            return true;
        }
    }

    return false;
}

/**
 * Tells whether pdf.js found scripts: it gives them by the event that runs them. A field without scripts has null, and a
 * signature field nothing at all.
 * @param actions What it gave.
 * @returns Whether there is any.
 */
function hasActions(actions: unknown): boolean {
    return actions instanceof Map && actions.size > 0;
}

/**
 * Tells whether a layer of a file is switched off (review R3-C06).
 * @param layers The layers, as they are when the file opens.
 * @returns Whether one is.
 */
function hasLayersOff(layers: OptionalContentConfig): boolean {
    return [...layers].some(([, layer]) => !(layer as { readonly visible: boolean }).visible);
}

/**
 * Looks for what a file holds and no screen shows (review R3-C06): annotations that are only printed (a stamp or a field
 * that comes out on paper alone) and embedded files, of the document or of an annotation. pdf.js leaves the first out of
 * the annotations of a page unless it is asked for all of them.
 * @param pdfjs The library.
 * @param file The file.
 * @returns What was found; a part that cannot be read counts for none.
 */
async function findUnseen(pdfjs: PdfJs, file: PDFDocumentProxy): Promise<Pick<PdfDocument, "printOnly" | "attached">> {
    const embedded = await file.getAttachments().catch(() => null);
    let attached = embedded !== null && embedded.size > 0;
    let printOnly = false;
    for (let from = 1; from <= file.numPages && !(attached && printOnly); from += pagesAtOnce) {
        const found = await Promise.all(
            pagesFrom(file, from).map(async (number) => {
                try {
                    return (await (await file.getPage(number)).getAnnotations({ intent: "any" })) as Annotation[];
                } catch {
                    return [];
                }
            }),
        );
        const annotations = found.flat();
        attached ||= annotations.some(({ annotationType }) => annotationType === pdfjs.AnnotationType.FILEATTACHMENT);
        printOnly ||= annotations.some((annotation) => isPrintOnly(pdfjs, annotation));
    }

    return { printOnly, attached };
}

/**
 * The numbers of the pages asked for together.
 * @param file The file.
 * @param from The first of them.
 * @returns At most {@link pagesAtOnce} numbers.
 */
function pagesFrom(file: PDFDocumentProxy, from: number): number[] {
    return Array.from({ length: Math.min(pagesAtOnce, file.numPages - from + 1) }, (_, index) => from + index);
}

/**
 * Reads the sizes of all pages, so every page has its place before it is drawn. A page that cannot be read takes the size
 * of the one before it: its place then says that it cannot be shown.
 * @param file The file.
 * @returns The sizes, in page order.
 */
async function sizesOf(file: PDFDocumentProxy): Promise<PageSize[]> {
    const sizes: PageSize[] = [];
    let last: PageSize = { width: 595, height: 842 };
    for (let from = 1; from <= file.numPages; from += pagesAtOnce) {
        const found = await Promise.all(
            pagesFrom(file, from).map(async (number) => {
                try {
                    const { width, height } = (await file.getPage(number)).getViewport({ scale: 1 });
                    return width > 0 && height > 0 ? { width, height } : null;
                } catch {
                    return null;
                }
            }),
        );
        for (const size of found) {
            last = size ?? last;
            sizes.push(last);
        }
    }

    return sizes;
}

/**
 * Draws a page and lays its text over it.
 * @param pdfjs The library.
 * @param file The file.
 * @param number The page number, from 1.
 * @param width The width on the screen, in CSS pixels.
 * @param signal Stops the drawing.
 * @returns The drawn page.
 */
async function drawPage(pdfjs: PdfJs, file: PDFDocumentProxy, number: number, width: number, signal: AbortSignal): Promise<DrawnPage> {
    const page = await file.getPage(number);
    watchEnd(page);
    const annotations = (await page.getAnnotations()) as Annotation[];
    keepFormValues(pdfjs, file, annotations);
    const layers = await file.getOptionalContentConfig();
    const layeredText = [...layers].length > 0 ? await readLayeredText(pdfjs, page, layers) : null;
    const shown = layeredText?.hides ? await shownTextOf(page, layeredText) : null;
    signal.throwIfAborted();

    const viewport = page.getViewport({ scale: width / page.getViewport({ scale: 1 }).width });
    const density = Math.min(window.devicePixelRatio || 1, Math.sqrt(maxCanvasPixels / (viewport.width * viewport.height)));
    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.floor(viewport.width * density));
    canvas.height = Math.max(1, Math.floor(viewport.height * density));
    const text = document.createElement("div");

    const picture = page.render({
        canvas,
        viewport,
        transform: [density, 0, 0, density, 0, 0],
        annotationMode: pdfjs.AnnotationMode.ENABLE_STORAGE,
    });
    const layer = new pdfjs.TextLayer({ textContentSource: shown ?? page.streamTextContent(), container: text, viewport });
    const stop = () => {
        picture.cancel();
        layer.cancel();
    };
    signal.addEventListener("abort", stop, { once: true });
    try {
        await Promise.all([picture.promise, layer.render()]);
    } finally {
        signal.removeEventListener("abort", stop);
    }

    const complete = await isComplete(pdfjs, page, annotations);
    // The decoded images of the page are not needed any more: its canvas stays.
    page.cleanup();
    return {
        canvas,
        text,
        hasText: layer.textContentItemsStr.some((item) => item.trim() !== ""),
        complete,
        // A rule may hide a part of the page while every layer is on: the file says nothing of it, so the page does.
        hidesLayers: layeredText?.hides === true,
    };
}

/**
 * Makes pdf.js tell whether the commands of a page came to the end (review R6-D01). A strict reading stops at the first
 * error of a page, but pdf.js draws what came before it, reports nothing and gives the commands it has as if they were
 * all: `/Nope sh` before a line left the line out without a word. The one thing that differs is that the last part, marked
 * as such, never comes from the worker. (Comparing the number of commands with a tolerant reading misses an error in the
 * last command of a page, when nothing after it is missing but what that very command draws.) The method is pdf.js's own
 * and not in its documentation: were it gone after an update, no page would count as whole and every one be named to the
 * person, which the end-to-end tests notice at once.
 * @param page The page, before its commands are asked for.
 */
function watchEnd(page: PDFPageProxy): void {
    const receiver = page as unknown as CommandReceiver;
    const receive = receiver._renderPageChunk?.bind(page);
    if (receive === undefined || Object.hasOwn(page, "_renderPageChunk")) {
        return;
    }

    receiver._renderPageChunk = (part, state) => {
        if (part.lastChunk) {
            readToEnd.add(page);
        }

        receive(part, state);
    };
}

/**
 * Reads the text a page writes and which of it its layers do not show, from the commands that draw it.
 * @param pdfjs The library.
 * @param page The page.
 * @param layers The layers of the file.
 * @returns The text.
 */
async function readLayeredText(pdfjs: PdfJs, page: PDFPageProxy, layers: OptionalContentConfig): Promise<LayeredText> {
    const { beginMarkedContent, beginMarkedContentProps, endMarkedContent, showText } = pdfjs.OPS;
    const { fnArray, argsArray } = await page.getOperatorList({ annotationMode: pdfjs.AnnotationMode.ENABLE_STORAGE });
    const sections: boolean[] = [];
    const hidden: boolean[] = [];
    let letters = "";
    let hides = false;
    fnArray.forEach((command, index) => {
        const args = (argsArray as unknown[])[index];
        if (command === beginMarkedContent) {
            sections.push(true);
        } else if (command === beginMarkedContentProps) {
            const [tag, properties] = args as readonly [string, unknown];
            const shown = tag !== "OC" || layers.isVisible(properties) === true;
            sections.push(shown);
            hides ||= !shown;
        } else if (command === endMarkedContent) {
            sections.pop();
        } else if (command === showText) {
            // Glyphs with numbers between them, which move the place of the next one.
            const glyphs = (args as readonly [readonly (number | { readonly unicode?: string })[]])[0];
            const text = withoutSpaces(glyphs.map((glyph) => (typeof glyph === "number" ? "" : (glyph.unicode ?? ""))).join(""));
            const unseen = sections.includes(false);
            letters += text;
            for (let at = 0; at < text.length; at++) {
                hidden.push(unseen);
            }
        }
    });
    return { letters, hidden, hides };
}

/**
 * Reads the text of a page without what its layers do not show (review R3-C06): pdf.js gives the text of every layer, and a
 * screen reader would read aloud what nobody sees. Each piece of the text is found among the letters the page writes, in
 * their order; one that is not found there is left out, since nothing says that it is shown.
 * @param page The page.
 * @param written The letters the page writes.
 * @returns The text for the layer over the picture.
 */
async function shownTextOf(page: PDFPageProxy, written: LayeredText): Promise<TextContent> {
    // As the page writes it: the ligatures stay what they are among its letters.
    const content = await page.getTextContent({ disableNormalization: true });
    let at = 0;
    const items = content.items.filter((item) => {
        const letters = "str" in item ? withoutSpaces(item.str) : "";
        const ahead = written.letters.slice(at, at + lettersAhead + letters.length).indexOf(letters);
        if (letters === "" || ahead < 0) {
            return letters === "";
        }

        const from = at + ahead;
        at = from + letters.length;
        return !written.hidden.slice(from, at).includes(true);
    });
    return { ...content, items };
}

/**
 * Takes the white space out of a text: pdf.js adds some between the pieces of a text and leaves some out.
 * @param text The text.
 * @returns The rest.
 */
function withoutSpaces(text: string): string {
    return text.replace(/\s+/g, "");
}

/**
 * Makes pdf.js draw the values of form fields that come without a drawn appearance: it would leave such a field empty,
 * while the programs people open the file with show its value, and a signer must see it.
 * @param pdfjs The library.
 * @param file The file.
 * @param annotations The annotations of the page.
 */
function keepFormValues(pdfjs: PdfJs, file: PDFDocumentProxy, annotations: readonly Annotation[]): void {
    for (const field of annotations) {
        const value = field.fieldValue;
        const isText = typeof value === "string" && value !== "";
        const isChoice = Array.isArray(value) && value.length > 0 && (field.combo !== true || value.length === 1);
        if (
            field.annotationType === pdfjs.AnnotationType.WIDGET &&
            (field.fieldType === "Tx" || field.fieldType === "Ch") &&
            field.hasAppearance !== true &&
            (isText || isChoice)
        ) {
            file.annotationStorage.setValue(field.id, { value });
        }
    }
}

/**
 * Tells whether a page just drawn shows everything it holds. Three things fail in pdf.js without an error, in a strict
 * reading too: the rest of a page after an error in its commands ({@link watchEnd}), an image or a font that cannot be
 * decoded, which arrives empty, and the drawing of an annotation.
 * @param pdfjs The library.
 * @param page The page, before its cleanup.
 * @param annotations Its annotations.
 * @returns Whether nothing is missing.
 */
async function isComplete(pdfjs: PdfJs, page: PDFPageProxy, annotations: readonly Annotation[]): Promise<boolean> {
    if (!readToEnd.has(page) || failedObjects(page.objs).size > 0) {
        return false;
    }

    // The fonts and the images several pages share: the commands of this page say whether it uses a failed one.
    const failed = failedObjects(page.commonObjs);
    const visible = annotations.filter((annotation) => isVisible(pdfjs, annotation));
    if (failed.size === 0 && visible.length === 0) {
        return true;
    }

    const { fnArray, argsArray } = await page.getOperatorList({ annotationMode: pdfjs.AnnotationMode.ENABLE_STORAGE });
    if ((argsArray as unknown[]).some((args) => Array.isArray(args) && args.some((value) => failed.has(value)))) {
        return false;
    }

    const drawn = drawnAnnotations(pdfjs, fnArray, argsArray);
    return visible.every((annotation) => isDrawn(pdfjs, annotation, drawn.get(annotation.id)));
}

/**
 * Finds the images and the fonts pdf.js could not decode: it keeps nothing in place of such an image and the text of the
 * error in place of such a font.
 * @param objects The decoded objects.
 * @returns Their names.
 */
function failedObjects(objects: PDFObjects): ReadonlySet<unknown> {
    const all = [...(objects as unknown as Iterable<readonly [string, unknown]>)];
    return new Set(all.filter(([, data]) => data === null || typeof data === "string").map(([id]) => id));
}

/**
 * Tells whether an annotation is one a reader expects to see on the page.
 * @param pdfjs The library.
 * @param annotation The annotation.
 * @returns Whether it is; a link and the window of a comment show nothing of their own.
 */
function isVisible(pdfjs: PdfJs, { annotationType, annotationFlags = 0, rect = [] }: Annotation): boolean {
    const [left = 0, bottom = 0, right = 0, top = 0] = rect;
    const { LINK, POPUP } = pdfjs.AnnotationType;
    return right > left && top > bottom && (annotationFlags & noView) === 0 && annotationType !== LINK && annotationType !== POPUP;
}

/**
 * Tells whether an annotation is one a reader sees on paper alone (review R3-C06).
 * @param pdfjs The library.
 * @param annotation The annotation.
 * @returns Whether it is.
 */
function isPrintOnly(pdfjs: PdfJs, annotation: Annotation): boolean {
    const { annotationFlags = 0 } = annotation;
    const printed = (annotationFlags & (noView | printFlag | hiddenFlag)) === (noView | printFlag);
    return printed && isVisible(pdfjs, { ...annotation, annotationFlags: 0 });
}

/**
 * Reads what the commands of a page draw of each annotation.
 * @param pdfjs The library.
 * @param commands The commands.
 * @param args Their arguments.
 * @returns What was drawn, by the identifier of the annotation.
 */
function drawnAnnotations(pdfjs: PdfJs, commands: readonly number[], args: readonly unknown[]): ReadonlyMap<string, Drawn> {
    const { beginAnnotation, endAnnotation, showText, paintImageXObject, paintInlineImageXObject } = pdfjs.OPS;
    const found = new Map<string, Drawn>();
    let current: Drawn | null = null;
    commands.forEach((command, index) => {
        if (command === beginAnnotation) {
            current = { commands: 0, content: false };
            found.set((args[index] as readonly [string])[0], current);
        } else if (command === endAnnotation) {
            current = null;
        } else if (current) {
            current.commands++;
            current.content ||= command === showText || command === paintImageXObject || command === paintInlineImageXObject;
        }
    });
    return found;
}

/**
 * Tells whether an annotation was drawn as a signer must see it: a field with a value shows a text, a marked box its mark,
 * and anything with an appearance of its own that appearance. Empty fields, unmarked boxes and signature fields nobody
 * drew anything in have nothing to miss. A button without an appearance has: other programs may make one of its caption
 * and colours, which are not shown here (review R6-C03).
 * @param pdfjs The library.
 * @param annotation The annotation.
 * @param drawn What was drawn of it.
 * @returns Whether nothing of it is missing.
 */
function isDrawn(pdfjs: PdfJs, annotation: Annotation, drawn: Drawn | undefined): boolean {
    const { annotationType, fieldType, fieldValue, checkBox, exportValue, radioButton, buttonValue, hasAppearance } = annotation;
    const marks = (drawn?.commands ?? 0) > 0;
    if (annotationType !== pdfjs.AnnotationType.WIDGET) {
        return hasAppearance === true ? drawn !== undefined : marks;
    }

    if (fieldType === "Tx" || fieldType === "Ch") {
        const values: readonly unknown[] = Array.isArray(fieldValue) ? fieldValue : [fieldValue];
        const filled = values.some((value) => typeof value === "string" && value.trim() !== "");
        return !filled || drawn?.content === true;
    }

    if (checkBox === true || radioButton === true) {
        const own = checkBox === true ? exportValue : buttonValue;
        return typeof fieldValue !== "string" || fieldValue !== own || marks;
    }

    return hasAppearance === true ? drawn !== undefined : fieldType === "Sig";
}
