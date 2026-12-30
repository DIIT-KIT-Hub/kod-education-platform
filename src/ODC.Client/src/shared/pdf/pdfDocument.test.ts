import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PdfBuilder } from "@/test/pdf";
import { twoSums } from "@/test/pdfViewerFiles";
import { maxPagePixels, maxPages, openPdf, PdfError } from "./pdfDocument";

/** A form field, as pdf.js describes it. */
type Field = Readonly<Record<string, unknown>>;

/** What the stand-in of pdf.js answers and what it was asked for. */
const pdf = vi.hoisted(() => {
    class PasswordException extends Error {}
    return {
        PasswordException,
        /** The document, or what opening it fails with. */
        opened: (): Promise<unknown> => Promise.reject(new Error("not set")),
        /** The options of every reading: the strict one, then a tolerant one when a page needs it. */
        readings: [] as Record<string, unknown>[],
        destroy: vi.fn(() => Promise.resolve()),
        text: [] as string[],
        layerCancelled: vi.fn(),
        /** The text given to the layer over every page drawn. */
        sources: [] as unknown[],
    };
});

vi.mock("pdfjs-dist", () => ({
    version: "1.2.3",
    PasswordException: pdf.PasswordException,
    VerbosityLevel: { ERRORS: 0 },
    AnnotationMode: { ENABLE_STORAGE: 3 },
    AnnotationType: { TEXT: 1, LINK: 2, POPUP: 16, FILEATTACHMENT: 17, WIDGET: 20 },
    OPS: {
        beginAnnotation: 1,
        endAnnotation: 2,
        showText: 3,
        paintImageXObject: 4,
        paintInlineImageXObject: 5,
        beginMarkedContent: 10,
        beginMarkedContentProps: 11,
        endMarkedContent: 12,
    },
    PDFWorker: class {
        constructor(readonly options: unknown) {}
    },
    TextLayer: class {
        constructor({ textContentSource }: { textContentSource: unknown }) {
            pdf.sources.push(textContentSource);
        }
        textContentItemsStr: string[] = pdf.text;
        cancel = pdf.layerCancelled;
        render = () => Promise.resolve();
    },
    getDocument: (options: Record<string, unknown>) => {
        pdf.readings.push(options);
        return { promise: pdf.opened(), destroy: pdf.destroy };
    },
}));

/** The stand-in of the Web Worker: it remembers how it was started and whether it was stopped. */
class FakeWorker extends EventTarget {
    static last: FakeWorker;
    readonly terminate = vi.fn();
    constructor(
        readonly url: string,
        readonly options: WorkerOptions,
    ) {
        super();
        FakeWorker.last = this;
    }
}

/** How a page is drawn: settled by a test, or cancelled. */
interface Picture {
    readonly options: { readonly canvas: HTMLCanvasElement; readonly transform: number[]; readonly annotationMode: number };
    readonly finish: () => void;
    readonly cancel: () => void;
}

/** The pictures the document was asked for. */
let pictures: Picture[] = [];

/** The values given to form fields. */
let stored: Record<string, unknown> = {};

/**
 * What a page holds beside its text.
 */
interface Content {
    /** Its annotations. */
    readonly fields?: readonly Field[];
    /** Its images; null for one that could not be decoded. */
    readonly objs?: readonly (readonly [string, unknown])[];
    /** The fonts and images the pages share; the text of an error for a font that could not be read. */
    readonly commonObjs?: readonly (readonly [string, unknown])[];
    /** The commands that draw it, with their arguments. */
    readonly commands?: readonly (readonly [number, unknown])[];
    /** Whether an error ends the commands: the last part of them never comes, and pdf.js says nothing. */
    readonly cut?: boolean;
    /** The pieces of its text, as pdf.js gives them. */
    readonly text?: readonly string[];
}

/**
 * The layers of a file.
 * @param visible Whether each of them is shown, by its identifier.
 * @returns What pdf.js answers.
 */
function layersOf(visible: Readonly<Record<string, boolean>> = {}) {
    return {
        [Symbol.iterator]: () =>
            Object.entries(visible)
                .map(([id, shown]) => [id, { visible: shown }] as const)
                .values(),
        // A rule names its answer itself.
        isVisible: (group: { readonly id: string; readonly shown?: boolean }) => group.shown ?? visible[group.id] ?? true,
    };
}

/**
 * A document of pdf.js.
 * @param overrides What differs from two A4 pages without fields and scripts.
 * @param content What every page holds.
 * @returns The document.
 */
function makeDocument(overrides: Record<string, unknown> = {}, content: Content = {}) {
    const { fields = [], objs = [], commonObjs = [], commands = [], cut = false, text = [] } = content;
    // The method pdf.js calls with every part of the commands stands in the prototype of its pages.
    const page = Object.assign(Object.create({ _renderPageChunk: () => undefined }) as { _renderPageChunk: (...part: unknown[]) => void }, {
        objs,
        commonObjs,
        getOperatorList: () => Promise.resolve({ fnArray: commands.map(([name]) => name), argsArray: commands.map(([, args]) => args) }),
        getViewport: ({ scale }: { scale: number }) => ({ width: 600 * scale, height: 800 * scale }),
        getAnnotations: () => Promise.resolve(fields),
        streamTextContent: () => "every piece",
        getTextContent: () => Promise.resolve({ items: text.map((str) => ({ str })), styles: {}, lang: "uk" }),
        cleanup: vi.fn(),
        getJSActions: (): Promise<unknown> => Promise.resolve(null),
        render: (options: Picture["options"]): { promise: Promise<void>; cancel: () => void } => {
            page._renderPageChunk({ lastChunk: false }, {});
            if (!cut) {
                page._renderPageChunk({ lastChunk: true }, {});
            }

            let finish: () => void = () => undefined;
            let cancel: () => void = () => undefined;
            const promise = new Promise<void>((resolve, reject) => {
                finish = resolve;
                cancel = () => reject(new Error("cancelled"));
            });
            pictures.push({ options, finish, cancel });
            return { promise, cancel };
        },
    });
    return {
        numPages: 2,
        getPage: () => Promise.resolve(page),
        // What pdf.js answers of any file with a signature field: it is not asked.
        hasJSActions: () => Promise.resolve(true),
        getJSActions: () => Promise.resolve(null),
        getFieldObjects: () => Promise.resolve(null),
        getMetadata: () => Promise.resolve({ info: { IsXFAPresent: false } }),
        getOptionalContentConfig: () => Promise.resolve(layersOf()),
        getAttachments: (): Promise<unknown> => Promise.resolve(null),
        annotationStorage: {
            setValue: (id: string, value: unknown) => {
                stored[id] = value;
            },
        },
        ...overrides,
    };
}

/**
 * Lets the promises under way settle.
 */
async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve, 0));
}

beforeEach(() => {
    pictures = [];
    stored = {};
    pdf.text = ["Наказ"];
    pdf.readings = [];
    pdf.sources = [];
    pdf.destroy.mockReset().mockResolvedValue(undefined);
    pdf.layerCancelled.mockReset();
    pdf.opened = () => Promise.resolve(makeDocument());
    vi.stubGlobal("Worker", FakeWorker);
});

afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
});

describe("openPdf", () => {
    it("reads a copy of the bytes in a worker of its own that gets everything from the page", async () => {
        const bytes = new TextEncoder().encode("%PDF-1.7").buffer;

        const file = await openPdf(bytes, new AbortController().signal);

        expect(file.pages).toEqual([
            { width: 600, height: 800 },
            { width: 600, height: 800 },
        ]);
        expect(file).toMatchObject({ scripted: false, dynamicForm: false });
        expect(FakeWorker.last.url).toBe("/assets/pdf/1.2.3/pdf.worker.min.js");
        expect(FakeWorker.last.options.type).toBe("module");
        expect(pdf.readings).toHaveLength(1);
        expect(pdf.readings[0]).toMatchObject({
            stopAtErrors: true,
            // An image of 35 000 by 35 000 pixels closed the tab (review R6-D04).
            maxImageSize: 100_000_000,
            useWorkerFetch: false,
            enableXfa: false,
            cMapUrl: "/assets/pdf/1.2.3/cmaps/",
            standardFontDataUrl: "/assets/pdf/1.2.3/standard_fonts/",
            wasmUrl: "/assets/pdf/1.2.3/wasm/",
        });
        // pdf.js empties the buffer it gets: the signer still signs the caller's.
        const given = pdf.readings[0]?.data as Uint8Array;
        expect([...given]).toEqual([...new Uint8Array(bytes)]);
        expect(given.buffer).not.toBe(bytes);
    });

    it("tells of a dynamic form", async () => {
        pdf.opened = () => Promise.resolve(makeDocument({ getMetadata: () => Promise.resolve({ info: { IsXFAPresent: true } }) }));

        expect(await openPdf(new ArrayBuffer(1), new AbortController().signal)).toMatchObject({ scripted: false, dynamicForm: true });
    });

    /** Scripts by the event that runs them, as pdf.js gives them. */
    const actions = new Map([["OpenAction", ["app.alert('1');"]]]);

    /**
     * Gives a file one form field.
     * @param widgets What pdf.js says of its places on the pages.
     * @returns What differs from a plain file.
     */
    function withField(...widgets: Field[]): Record<string, unknown> {
        return { getFieldObjects: () => Promise.resolve(new Map([["field", widgets]])) };
    }

    /**
     * A file of sixty pages, whose last one alone has a script.
     * @returns What differs from a plain file.
     */
    function withScriptedPage(): Record<string, unknown> {
        const plain = makeDocument();
        return {
            numPages: 60,
            getPage: async (number: number) => ({
                ...(await plain.getPage()),
                getJSActions: () => Promise.resolve(number === 60 ? actions : null),
            }),
        };
    }

    it.each<[string, boolean, Record<string, unknown>]>([
        ["a script of the document", true, { getJSActions: () => Promise.resolve(actions) }],
        ["a script of a form field", true, withField({ type: "text", actions: null }, { type: "text", actions })],
        ["a script of the last page", true, withScriptedPage()],
        ["a signature field", false, withField({ type: "signature", value: null })],
        ["a field without scripts", false, withField({ type: "text", actions: null }, { type: "text", actions: new Map() })],
        [
            "scripts that cannot be read",
            false,
            { getJSActions: () => Promise.reject(new Error("broken")), getFieldObjects: () => Promise.reject(new Error("broken")) },
        ],
    ])("tells of scripts only where there are any: %s", async (_, scripted, overrides) => {
        pdf.opened = () => Promise.resolve(makeDocument(overrides));

        expect((await openPdf(new ArrayBuffer(1), new AbortController().signal)).scripted).toBe(scripted);
    });

    /** A stamp that comes out on paper alone. */
    const stamp = { annotationType: 13, annotationFlags: 36, rect: [10, 10, 200, 40] };

    it.each<[string, Record<string, boolean>, Record<string, unknown>, Field[]]>([
        ["nothing", {}, {}, []],
        [
            "a layer that is off",
            { layered: true },
            { getOptionalContentConfig: () => Promise.resolve(layersOf({ a: true, b: false })) },
            [],
        ],
        ["layers that are all shown", {}, { getOptionalContentConfig: () => Promise.resolve(layersOf({ a: true })) }, []],
        ["a stamp that is only printed", { printOnly: true }, {}, [stamp]],
        ["a stamp nobody sees at all", {}, {}, [{ ...stamp, annotationFlags: 38 }]],
        ["a stamp that is neither shown nor printed", {}, {}, [{ ...stamp, annotationFlags: 32 }]],
        ["a stamp shown and printed", {}, {}, [{ ...stamp, annotationFlags: 4 }]],
        [
            "a link and a stamp without a size",
            {},
            {},
            [
                { ...stamp, annotationType: 2 },
                { ...stamp, rect: [0, 0, 0, 0] },
            ],
        ],
        ["a file in the document", { attached: true }, { getAttachments: () => Promise.resolve(new Map([["a.xml", {}]])) }, []],
        ["no file in an empty list", {}, { getAttachments: () => Promise.resolve(new Map()) }, []],
        ["a file pinned to a page", { attached: true }, {}, [{ annotationType: 17, annotationFlags: 4, rect: [0, 0, 9, 9] }]],
        [
            "layers and files that cannot be read",
            {},
            {
                getOptionalContentConfig: () => Promise.reject(new Error("broken")),
                getAttachments: () => Promise.reject(new Error("broken")),
            },
            [],
        ],
    ])("tells what a file holds beside what the screen shows: %s (R3-C06)", async (_, told, overrides, fields) => {
        pdf.opened = () => Promise.resolve(makeDocument(overrides, { fields }));

        const file = await openPdf(new ArrayBuffer(1), new AbortController().signal);

        expect(file).toMatchObject({ layered: false, printOnly: false, attached: false, ...told });
    });

    it("says that other programs may show a file differently when the cabinet's own reader refuses its structure", async () => {
        const damaged = twoSums(true);
        const whole = twoSums(false);
        const { signal } = new AbortController();

        expect((await openPdf(damaged.buffer, signal)).doubtful).toBe(true);
        expect((await openPdf(whole.buffer, signal)).doubtful).toBe(false);
        // The bytes are still the caller's: they are signed after they were read.
        expect(damaged).toEqual(twoSums(true));
    });

    it("opens a file whose description and one page cannot be read, that page as large as the one before it", async () => {
        const whole = makeDocument();
        const sizes = [{ width: 300, height: 200 }, null, { width: 0, height: 0 }];
        pdf.opened = () =>
            Promise.resolve({
                ...whole,
                numPages: 3,
                getPage: (number: number) => {
                    const size = sizes[number - 1];
                    return size ? Promise.resolve({ getViewport: () => size }) : Promise.reject(new Error("broken page"));
                },
                getMetadata: () => Promise.reject(new Error("broken")),
            });

        const file = await openPdf(new ArrayBuffer(1), new AbortController().signal);

        expect(file.pages).toEqual([
            { width: 300, height: 200 },
            { width: 300, height: 200 },
            { width: 300, height: 200 },
        ]);
        expect(file).toMatchObject({ scripted: false, dynamicForm: false });
    });

    it.each([
        ["password", () => Promise.reject(new pdf.PasswordException())],
        ["broken", () => Promise.reject(new Error("Invalid PDF structure"))],
        ["long", () => Promise.resolve(makeDocument({ numPages: maxPages + 1 }))],
    ])("refuses a file: %s", async (problem, opened) => {
        pdf.opened = opened;

        const failure = await openPdf(new ArrayBuffer(1), new AbortController().signal).catch((error: unknown) => error);

        expect(failure).toBeInstanceOf(PdfError);
        expect(failure).toMatchObject({ problem });
    });

    it("says that the viewer did not start when its worker does not load", async () => {
        pdf.opened = () => new Promise(() => undefined);
        const opening = openPdf(new ArrayBuffer(1), new AbortController().signal).catch((error: unknown) => error);
        await settle();

        FakeWorker.last.dispatchEvent(new Event("error"));

        expect(await opening).toMatchObject({ problem: "unavailable" });
    });

    it("stops the worker once pdf.js let go of the closed file", async () => {
        const reading = new AbortController();
        await openPdf(new ArrayBuffer(1), reading.signal);

        reading.abort();
        expect(pdf.destroy).toHaveBeenCalledTimes(1);
        await settle();

        expect(FakeWorker.last.terminate).toHaveBeenCalled();
    });

    it("stops a worker that does not answer after a second", async () => {
        const reading = new AbortController();
        await openPdf(new ArrayBuffer(1), reading.signal);
        pdf.destroy.mockReturnValue(new Promise<void>(() => undefined));
        vi.useFakeTimers();

        reading.abort();
        expect(FakeWorker.last.terminate).not.toHaveBeenCalled();
        vi.advanceTimersByTime(1000);

        expect(FakeWorker.last.terminate).toHaveBeenCalledTimes(1);
    });

    it("starts no worker for a window closed before the library came", async () => {
        const reading = new AbortController();
        const opening = openPdf(new ArrayBuffer(1), reading.signal);
        reading.abort(new Error("closed"));

        await expect(opening).rejects.toThrow("closed");
    });

    it("fails with the reason of the closing, not as a broken file, when it is closed while the file is parsed", async () => {
        let refuse: (error: Error) => void = () => undefined;
        pdf.opened = () =>
            new Promise((_, reject) => {
                refuse = reject;
            });
        const reading = new AbortController();
        const opening = openPdf(new ArrayBuffer(1), reading.signal);
        await settle();

        reading.abort(new Error("closed"));
        refuse(new Error("Worker was destroyed"));

        await expect(opening).rejects.toThrow("closed");
    });
});

describe("drawing a page", () => {
    /**
     * Opens a document and starts drawing its first page.
     * @param width The width on the screen.
     * @param content What the page holds.
     * @param overrides What differs in the document.
     * @returns The file, the drawing and what stops it.
     */
    async function draw(width: number, content: Content = {}, overrides: Record<string, unknown> = {}) {
        pdf.opened = () => Promise.resolve(makeDocument(overrides, content));
        const file = await openPdf(new ArrayBuffer(1), new AbortController().signal);
        const drawing = new AbortController();
        const drawn = file.draw(1, width, drawing.signal);
        drawn.catch(() => undefined);
        await settle();
        return { file, drawn, drawing };
    }

    it("draws it as sharp as the screen, with its text", async () => {
        vi.stubGlobal("devicePixelRatio", 2);
        const { drawn } = await draw(300);
        pictures[0]?.finish();

        const { canvas, hasText } = await drawn;

        expect([canvas.width, canvas.height]).toEqual([600, 800]);
        expect(pictures[0]?.options.transform).toEqual([2, 0, 0, 2, 0, 0]);
        expect(hasText).toBe(true);
    });

    it("says that a scan has no text", async () => {
        pdf.text = ["", "  "];
        const { drawn } = await draw(300);
        pictures[0]?.finish();

        expect((await drawn).hasText).toBe(false);
    });

    it("keeps a very large page within what a browser can draw", async () => {
        vi.stubGlobal("devicePixelRatio", 3);
        const { drawn } = await draw(6000);
        pictures[0]?.finish();

        const { canvas } = await drawn;

        expect(canvas.width * canvas.height).toBeLessThanOrEqual(16_777_216);
        expect(canvas.width).toBeGreaterThan(3000);
    });

    it("stops the picture and the text of a page that is not needed any more", async () => {
        const { drawn, drawing } = await draw(300);

        drawing.abort();

        await expect(drawn).rejects.toThrow("aborted");
        expect(pdf.readings).toHaveLength(1);
        expect(pdf.layerCancelled).toHaveBeenCalledTimes(1);
    });

    it("fails when the worker dies", async () => {
        const { drawn } = await draw(300);

        FakeWorker.last.dispatchEvent(new Event("error"));

        await expect(drawn).rejects.toMatchObject({ problem: "unavailable" });
    });

    it("gives pdf.js the values of the fields that have no drawn appearance, and no others", async () => {
        const text = { annotationType: 20, fieldType: "Tx" };
        const choice = { annotationType: 20, fieldType: "Ch" };
        await draw(300, {
            fields: [
                { ...text, id: "sum", fieldValue: "1000 грн", hasAppearance: false },
                { ...choice, id: "one", fieldValue: ["а"], combo: true, hasAppearance: false },
                { ...choice, id: "many", fieldValue: ["а", "б"], combo: false, hasAppearance: false },
                { ...text, id: "drawn", fieldValue: "є", hasAppearance: true },
                { ...text, id: "empty", fieldValue: "", hasAppearance: false },
                { ...choice, id: "none", fieldValue: [], hasAppearance: false },
                { ...choice, id: "odd", fieldValue: ["а", "б"], combo: true, hasAppearance: false },
                { annotationType: 20, fieldType: "Btn", id: "button", fieldValue: "Off", hasAppearance: false },
                { annotationType: 1, id: "note" },
            ],
        });

        expect(stored).toEqual({ sum: { value: "1000 грн" }, one: { value: ["а"] }, many: { value: ["а", "б"] } });
        expect(pictures[0]?.options.annotationMode).toBe(3);
    });

    /** Where the annotations of the tests below are. */
    const rect = [10, 10, 200, 40];
    const filled = { id: "sum", annotationType: 20, fieldType: "Tx", fieldValue: "1000 грн", hasAppearance: false, rect };
    const box = { id: "box", annotationType: 20, fieldType: "Btn", checkBox: true, exportValue: "Yes", hasAppearance: false, rect };
    const radio = { id: "box", annotationType: 20, fieldType: "Btn", radioButton: true, buttonValue: "1", hasAppearance: false, rect };
    const choice = { id: "sum", annotationType: 20, fieldType: "Ch", hasAppearance: false, rect };
    const note = { id: "note", annotationType: 1, hasAppearance: false, rect };
    const drawnField = [
        [1, ["sum"]],
        [3, [[]]],
        [2, []],
    ] as const;

    it.each<[string, Content]>([
        ["a value that is drawn", { fields: [filled], commands: drawnField }],
        [
            "an empty field and a list without a choice",
            {
                fields: [
                    { ...filled, fieldValue: " " },
                    { ...choice, fieldValue: [] },
                ],
            },
        ],
        ["a value shown on no screen by any program", { fields: [{ ...filled, annotationFlags: 32 }] }],
        [
            "a field without a size",
            {
                fields: [
                    { ...filled, rect: [0, 0, 0, 0] },
                    { ...filled, rect: undefined },
                ],
            },
        ],
        [
            "a link and the window of a comment",
            {
                fields: [
                    { ...note, annotationType: 2 },
                    { ...note, annotationType: 16 },
                ],
            },
        ],
        [
            "an empty check box and radio button",
            {
                fields: [
                    { ...box, fieldValue: "Off" },
                    { ...radio, fieldValue: null },
                ],
            },
        ],
        ["an unmarked box whose appearance the program has to make", { fields: [{ ...box, fieldValue: "Off", hasAppearance: true }] }],
        ["a signature field without an appearance", { fields: [{ ...filled, fieldType: "Sig" }] }],
        [
            "a marked box",
            {
                fields: [{ ...box, fieldValue: "Yes" }],
                commands: [
                    [1, ["box"]],
                    [7, []],
                    [2, []],
                ],
            },
        ],
        [
            "a comment with an empty appearance of its own",
            {
                fields: [{ ...note, hasAppearance: true }],
                commands: [
                    [1, ["note"]],
                    [2, []],
                ],
            },
        ],
        [
            "a font that failed on another page",
            {
                commonObjs: [
                    ["f1", "broken"],
                    ["f2", {}],
                ],
                commands: [
                    [6, ["f2", 12]],
                    [8, null],
                ],
            },
        ],
    ])("takes a page for whole: %s", async (_, content) => {
        const { drawn } = await draw(300, content);
        pictures[0]?.finish();

        expect((await drawn).complete).toBe(true);
        expect(pdf.readings).toHaveLength(1);
    });

    it.each<[string, Content]>([
        ["commands an error cut off (R6-D01)", { cut: true }],
        ["an image that could not be decoded", { objs: [["img_1", null]] }],
        ["a font that could not be read", { commonObjs: [["f1", "broken"]], commands: [[6, ["f1", 12]]] }],
        ["a value that is not drawn", { fields: [filled] }],
        [
            "a value whose own appearance is empty",
            {
                fields: [{ ...filled, hasAppearance: true }],
                commands: [
                    [1, ["sum"]],
                    [2, []],
                ],
            },
        ],
        ["two choices in a field of one", { fields: [{ ...choice, combo: true, fieldValue: ["а", "б"] }] }],
        ["a marked box without its mark", { fields: [{ ...box, fieldValue: "Yes" }] }],
        ["a chosen radio button without its mark", { fields: [{ ...radio, fieldValue: "1" }] }],
        ["a button without an appearance", { fields: [{ ...box, checkBox: false, fieldValue: null }] }],
        ["a field of an unknown kind without an appearance", { fields: [{ ...filled, fieldType: null }] }],
        ["a comment without an appearance", { fields: [note] }],
        ["the appearance of a comment that failed", { fields: [{ ...note, hasAppearance: true }] }],
        ["the appearance of a signature field that failed", { fields: [{ ...filled, fieldType: "Sig", hasAppearance: true }] }],
    ])("says that something is missing and shows the rest: %s", async (_, content) => {
        const { drawn } = await draw(300, content);
        pictures[0]?.finish();
        await settle();
        pictures[1]?.finish();

        expect(await drawn).toMatchObject({ complete: false, hasText: true });
        expect(pdf.readings.map((reading) => reading.stopAtErrors)).toEqual([true, false]);
    });

    it("shows what it can of a page the strict reading refuses, and does not try that again", async () => {
        const { file, drawn } = await draw(300);
        pictures[0]?.cancel();
        await settle();
        pictures[1]?.finish();
        expect((await drawn).complete).toBe(false);

        const again = file.draw(1, 600, new AbortController().signal);
        await settle();
        pictures[2]?.finish();

        expect((await again).complete).toBe(false);
        expect(pictures).toHaveLength(3);
        expect(pdf.readings).toHaveLength(2);
    });

    /**
     * The command that writes a text, as pdf.js gives it: its glyphs with the moves between them.
     * @param text The text.
     * @returns The command.
     */
    const show = (text: string) => [3, [[...text].flatMap((unicode) => [{ unicode }, -20])]] as const;

    it("keeps the text of a layer that is not shown out of the text over the page (R3-C06)", async () => {
        const { drawn } = await draw(
            300,
            {
                commands: [
                    show("Сума 100"),
                    [11, ["OC", { id: "off" }]],
                    [10, ["Span"]],
                    show("Сума 900"),
                    [12, null],
                    show("приховано"),
                    [12, null],
                    [11, ["OC", { id: "on" }]],
                    show("Підпис"),
                    [12, null],
                    [11, ["Span", { id: "off" }]],
                    show("Дата"),
                    [12, null],
                ],
                text: ["Сума", " ", "100", "Сума 900", "приховано", "Під пис", "", "Дата", "нізвідки"],
            },
            { getOptionalContentConfig: () => Promise.resolve(layersOf({ off: false, on: true })) },
        );
        pictures[0]?.finish();

        expect((await drawn).complete).toBe(true);
        expect(pdf.sources).toEqual([
            { items: ["Сума", " ", "100", "Під пис", "", "Дата"].map((str) => ({ str })), styles: {}, lang: "uk" },
        ]);
    });

    it("gives the whole text of a page whose layers are all shown", async () => {
        const { drawn } = await draw(
            300,
            { commands: [[11, ["OC", { id: "on" }]], show("Підпис"), [12, null]] },
            { getOptionalContentConfig: () => Promise.resolve(layersOf({ on: true, off: false })) },
        );
        pictures[0]?.finish();

        expect((await drawn).complete).toBe(true);
        expect(pdf.sources).toEqual(["every piece"]);
    });

    it("tells of a rule that hides a part of a page though every layer is on, and takes the page for whole (R3-C06, R6-E06)", async () => {
        const { drawn } = await draw(
            300,
            { commands: [[11, ["OC", { id: "rule", shown: false }]], show("Пеня 900"), [12, null]], text: ["Пеня 900"] },
            { getOptionalContentConfig: () => Promise.resolve(layersOf({ on: true })) },
        );
        pictures[0]?.finish();

        expect(await drawn).toMatchObject({ complete: true, hidesLayers: true });
        expect(pdf.readings).toHaveLength(1);
    });

    it("does not draw a page whose images are too large together, in either reading (R6-E04)", async () => {
        const image = (number: number, side: number) =>
            `${number} 0 obj\n<< /Subtype /Image /Width ${side} /Height ${side} /Length 1 >>\nstream\nx\nendstream\nendobj\n`;
        const file = (side: number) =>
            new PdfBuilder("/A Do /B Do /C Do", "", " /Resources << /XObject << /A 10 0 R /B 11 0 R /C 12 0 R >> >>").update(
                image(10, side) + image(11, side) + image(12, side),
            ).bytes;
        const drawFirst = async (side: number) => {
            pdf.opened = () => Promise.resolve(makeDocument());
            const open = await openPdf(file(side).buffer, new AbortController().signal);
            const drawn = open.draw(1, 300, new AbortController().signal);
            drawn.catch(() => undefined);
            await settle();
            pictures[0]?.finish();
            return drawn;
        };

        // Each image alone is under the limit of one.
        expect(3 * 9000 * 9000).toBeGreaterThan(maxPagePixels);
        await expect(drawFirst(9000)).rejects.toThrow("too large together");
        expect(pictures).toHaveLength(0);
        expect(pdf.readings).toHaveLength(1);

        expect((await drawFirst(8000)).complete).toBe(true);
    });

    it("fails when the tolerant reading draws nothing either", async () => {
        const { drawn } = await draw(300);
        pictures[0]?.cancel();
        await settle();
        pictures[1]?.cancel();

        await expect(drawn).rejects.toThrow("cancelled");
    });
});
