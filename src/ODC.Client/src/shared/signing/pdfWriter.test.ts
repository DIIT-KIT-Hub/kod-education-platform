import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { entryOf, nameAt, PdfBudget, PdfFile } from "@/shared/signing/pdfStructure";
import {
    bodyHeight,
    bodyWidth,
    buildTextPdf,
    layoutLines,
    paginate,
    type PdfFontFiles,
    type PlacedLine,
    type TextDocument,
    type TextLine,
} from "./pdfWriter";
import { TrueTypeFont } from "./trueType";

/** The folder of the protocol's fonts (the tests run in src/ODC.Client). */
const fontFolder = join(process.cwd(), "src", "shared", "signing", "fonts");

/**
 * Reads a font file of the protocol.
 * @param name The file name.
 * @returns Its bytes, in a buffer of their own.
 */
function fontFile(name: string): ArrayBuffer {
    return new Uint8Array(readFileSync(join(fontFolder, name))).buffer;
}

/** The font files, passed explicitly so nothing is fetched. */
const files: PdfFontFiles = { regular: fontFile("Manrope-Regular.ttf"), bold: fontFile("Manrope-Bold.ttf") };

/** The parsed fonts, to measure and to find glyphs. */
const fonts = { regular: TrueTypeFont.parse(files.regular), bold: TrueTypeFont.parse(files.bold) };

/** A line with nothing on it, for a line a test expected but did not get. */
const noLine: PlacedLine = { size: 0, height: 0, baseline: 0, runs: [] };

/** A fixed moment of creation. */
const createdAt = new Date(Date.UTC(2026, 11, 11, 9, 5, 7));

/** A protocol like the one made after signing. */
const protocol: TextDocument = {
    title: "Протокол створення та перевірки КЕП — №1 😀",
    author: "КОД",
    footer: "КОД 1.0",
    lines: [
        { kind: "title", text: "Протокол створення та перевірки кваліфікованого електронного підпису" },
        { kind: "blank" },
        { kind: "text", text: "Дата та час формування протоколу: 11.12.2026 11:05:07", bold: true },
        { kind: "field", label: "Назва файлу", value: "Наказ про відпустку.pdf" },
        { kind: "field", label: "Підписувач", value: "Шевченко Тарас Григорович" },
        { kind: "field", label: "Ґатунок", value: "Їжак, єнот, ґудзик" },
    ],
};

/**
 * Reads bytes one character per byte.
 * @param bytes The bytes.
 * @returns The text.
 */
function latin1(bytes: Uint8Array): string {
    return Buffer.from(bytes).toString("latin1");
}

/**
 * The glyph ids of a text in hexadecimal, as the writer shows them.
 * @param font The font.
 * @param text The text.
 * @returns Four digits per character.
 */
function glyphHex(font: TrueTypeFont, text: string): string {
    return Array.from(text, (character) =>
        font
            .glyphOf(character.codePointAt(0) ?? 0)
            .toString(16)
            .toUpperCase()
            .padStart(4, "0"),
    ).join("");
}

/**
 * Decodes a hexadecimal UTF-16BE string with its byte order mark.
 * @param hex The digits after `FEFF`.
 * @returns The text.
 */
function fromUtf16Hex(hex: string): string {
    const units: number[] = [];
    for (let i = 0; i < hex.length; i += 4) {
        units.push(Number.parseInt(hex.slice(i, i + 4), 16));
    }

    return String.fromCharCode(...units);
}

/**
 * Reads the cross-reference table the last `startxref` names and checks that every entry is 20 bytes.
 * @param text The PDF, one character per byte.
 * @returns The offset of every object, by number.
 */
function crossReference(text: string): Map<number, number> {
    const start = Number(/startxref\n(\d+)\n%%EOF\n$/.exec(text)?.[1]);
    expect(text.startsWith("xref\n", start)).toBe(true);
    const header = /^xref\n0 (\d+)\n/.exec(text.slice(start));
    const size = Number(header?.[1]);
    let at = start + (header?.[0].length ?? 0);
    expect(text.slice(at, at + 20)).toBe("0000000000 65535 f \n");
    const offsets = new Map<number, number>();
    for (let number = 1; number < size; number++) {
        at += 20;
        const entry = text.slice(at, at + 20);
        expect(entry).toMatch(/^\d{10} 00000 n \n$/);
        offsets.set(number, Number(entry.slice(0, 10)));
    }

    expect(text.slice(at + 20).startsWith("trailer\n")).toBe(true);
    expect(text).toContain(`/Size ${size} `);
    return offsets;
}

/**
 * One object of the PDF: its dictionary and, for a stream, its data.
 * @param pdf The PDF.
 * @param offset The offset of its header.
 * @returns The dictionary text and the stream data (empty for no stream).
 */
function objectAt(pdf: Uint8Array, offset: number): { readonly dictionary: string; readonly data: Uint8Array } {
    const text = latin1(pdf);
    const end = text.indexOf("\nendobj\n", offset);
    const streamAt = text.indexOf("\nstream\n", offset);
    if (streamAt < 0 || streamAt > end) {
        return { dictionary: text.slice(offset, end), data: new Uint8Array() };
    }

    const dictionary = text.slice(offset, streamAt);
    const length = Number(/\/Length (\d+)/.exec(dictionary)?.[1]);
    const dataStart = streamAt + "\nstream\n".length;
    expect(text.slice(dataStart + length, dataStart + length + "\nendstream\nendobj\n".length)).toBe("\nendstream\nendobj\n");
    return { dictionary, data: pdf.slice(dataStart, dataStart + length) };
}

/**
 * Inflates zlib data with the platform's `DecompressionStream`.
 * @param data The compressed data.
 * @returns The inflated data.
 */
async function inflate(data: Uint8Array<ArrayBuffer>): Promise<Uint8Array> {
    const decompression = new DecompressionStream("deflate");
    const writer = decompression.writable.getWriter();
    const writing = writer.write(data).then(() => writer.close());
    void writing.catch(() => undefined);
    const reader = decompression.readable.getReader();
    const chunks: Uint8Array[] = [];
    for (;;) {
        const chunk = await reader.read();
        if (chunk.done) {
            break;
        }

        chunks.push(chunk.value);
    }

    await writing;
    return new Uint8Array(Buffer.concat(chunks));
}

/**
 * Builds many fields, enough for several pages.
 * @param count How many.
 * @returns The lines.
 */
function manyFields(count: number): TextLine[] {
    return Array.from({ length: count }, (_, i) => ({ kind: "field", label: `Поле ${i + 1}`, value: `Значення ${i + 1}` }));
}

describe("buildTextPdf", () => {
    it("writes a PDF 1.7 file with a binary comment, ending with %%EOF", async () => {
        const pdf = await buildTextPdf(protocol, files, { compress: false, createdAt });
        expect(pdf).toBeInstanceOf(Uint8Array);
        expect(pdf.buffer).toBeInstanceOf(ArrayBuffer);
        expect(pdf.byteOffset).toBe(0);
        expect(pdf.buffer.byteLength).toBe(pdf.length);

        const text = latin1(pdf);
        expect(text.startsWith("%PDF-1.7\n")).toBe(true);
        expect([...pdf.slice(9, 15)]).toEqual([0x25, 0xe2, 0xe3, 0xcf, 0xd3, 0x0a]);
        expect(text.endsWith("%%EOF\n")).toBe(true);
    });

    it("points every cross-reference entry exactly at its object", async () => {
        const pdf = await buildTextPdf(protocol, files, { compress: false, createdAt });
        const text = latin1(pdf);
        const offsets = crossReference(text);
        expect(offsets.size).toBeGreaterThan(10);
        for (const [number, offset] of offsets) {
            expect(text.startsWith(`${number} 0 obj\n`, offset), `object ${number}`).toBe(true);
            objectAt(pdf, offset); // a stream's /Length ends exactly at endstream
        }

        expect(text).toMatch(/trailer\n<< \/Size \d+ \/Root 1 0 R \/Info 3 0 R \/ID \[<([0-9A-F]{32})> <\1>\] >>/);
    });

    it("writes the catalog, the pages and two embedded Type 0 fonts with their Unicode maps", async () => {
        const pdf = await buildTextPdf(protocol, files, { compress: false, createdAt });
        const text = latin1(pdf);
        expect(text).toContain("/Type /Catalog");
        expect(text).toContain("/Type /Pages");
        expect(text).toContain("/MediaBox [0 0 595.28 841.89]");
        expect(text.match(/\/Subtype \/Type0/g)).toHaveLength(2);
        expect(text.match(/\/Subtype \/CIDFontType2/g)).toHaveLength(2);
        expect(text.match(/\/Encoding \/Identity-H/g)).toHaveLength(2);
        expect(text.match(/\/CIDToGIDMap \/Identity/g)).toHaveLength(2);
        expect(text.match(/\/ToUnicode \d+ 0 R/g)).toHaveLength(2);
        expect(text.match(/\/FontFile2 \d+ 0 R/g)).toHaveLength(2);
        expect(text).toContain("/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>");
        expect(text).toContain(`/BaseFont /${fonts.regular.postScriptName} `);
        expect(text).toContain(`/BaseFont /${fonts.bold.postScriptName} `);
        expect(text).toContain(`/Length1 ${fonts.regular.bytes.length}`);
        expect(text).toContain(`/Length1 ${fonts.bold.bytes.length}`);
        expect(text).toMatch(/\/StemV 80 /);
        expect(text).toMatch(/\/StemV 140 /);
    });

    it("shows the text as glyph ids and maps every glyph back to its character", async () => {
        const pdf = await buildTextPdf(protocol, files, { compress: false, createdAt });
        const text = latin1(pdf);
        expect(text).toContain(`<${glyphHex(fonts.regular, "Підписувач: Шевченко Тарас Григорович")}> Tj`);
        expect(text).toContain(`<${glyphHex(fonts.bold, "Протокол")}`);
        expect(text).toContain("/F1 10 Tf");
        expect(text).toContain("/F2 11 Tf");

        for (const [character, unicode] of [
            ["Ї", "0407"],
            ["ж", "0436"],
            ["є", "0454"],
            ["ґ", "0491"],
            ["Ґ", "0490"],
            [" ", "0020"],
        ] as const) {
            expect(text, character).toContain(`<${glyphHex(fonts.regular, character)}> <${unicode}>`);
        }

        expect(text).toContain("/CMapName /Adobe-Identity-UCS def");
        expect(text).toContain("<0000> <FFFF>");
    });

    it("lists the widths of the glyphs used, in thousandths of an em", async () => {
        const pdf = await buildTextPdf({ title: "W", lines: [{ kind: "text", text: "Ж" }] }, files, { compress: false, createdAt });
        const text = latin1(pdf);
        const glyph = fonts.regular.glyphOf("Ж".codePointAt(0) ?? 0);
        const width = (fonts.regular.advanceOf(glyph) * 1000) / fonts.regular.unitsPerEm;
        expect(text).toContain(`/W [${glyph} [${width}]]`);
        // Only the regular font is used: the bold one is not embedded.
        expect(text.match(/\/Subtype \/Type0/g)).toHaveLength(1);
    });

    it("writes the document information as UTF-16BE strings", async () => {
        const pdf = await buildTextPdf(protocol, files, { compress: false, createdAt });
        const text = latin1(pdf);
        const title = /\/Title <FEFF([0-9A-F]*)>/.exec(text)?.[1] ?? "";
        expect(fromUtf16Hex(title)).toBe(protocol.title);
        expect(title).toContain("D83DDE00"); // the emoji as a surrogate pair
        expect(fromUtf16Hex(/\/Author <FEFF([0-9A-F]*)>/.exec(text)?.[1] ?? "")).toBe("КОД");
        expect(fromUtf16Hex(/\/Producer <FEFF([0-9A-F]*)>/.exec(text)?.[1] ?? "")).toBe("ODC");
        expect(text).toContain("/CreationDate (D:20261211090507Z)");
    });

    it("leaves out the author when there is none", async () => {
        const pdf = await buildTextPdf({ title: "Без автора", lines: [] }, files, { compress: false, createdAt });
        const text = latin1(pdf);
        expect(text).not.toContain("/Author");
        expect(text).toContain("/Count 1");
    });

    it("breaks many lines into pages numbered N / M", async () => {
        const pdf = await buildTextPdf({ ...protocol, lines: manyFields(200) }, files, { compress: false, createdAt });
        const text = latin1(pdf);
        const count = Number(/\/Count (\d+)/.exec(text)?.[1]);
        expect(count).toBeGreaterThan(1);
        expect(text.match(/\/Type \/Page\b(?!s)/g)).toHaveLength(count);
        expect(text).toContain(`<${glyphHex(fonts.regular, `1 / ${count}`)}> Tj`);
        expect(text).toContain(`<${glyphHex(fonts.regular, `${count} / ${count}`)}> Tj`);
        expect(text).toContain(`<${glyphHex(fonts.regular, "Поле 200: Значення 200")}> Tj`);
        expect(text.match(new RegExp(`<${glyphHex(fonts.regular, "КОД 1.0")}> Tj`, "g"))).toHaveLength(count);
    });

    it("numbers no page when there is only one", async () => {
        const pdf = await buildTextPdf(protocol, files, { compress: false, createdAt });
        const text = latin1(pdf);
        expect(text).toContain("/Count 1");
        expect(text).not.toContain(glyphHex(fonts.regular, "1 / 1"));
    });

    it("maps a character the font lacks to .notdef and back to the replacement character", async () => {
        const pdf = await buildTextPdf({ title: "中", lines: [{ kind: "text", text: "中" }] }, files, { compress: false, createdAt });
        const text = latin1(pdf);
        expect(text).toContain("<0000> Tj");
        expect(text).toContain("<0000> <FFFD>");
    });

    it.runIf(typeof CompressionStream === "function")("compresses the streams in the zlib format FlateDecode reads", async () => {
        const plain = await buildTextPdf(protocol, files, { compress: false, createdAt });
        const pdf = await buildTextPdf(protocol, files, { createdAt });
        expect(pdf.length).toBeLessThan(plain.length);

        const text = latin1(pdf);
        const offsets = crossReference(text);
        const streams = [...offsets].map(([, offset]) => objectAt(pdf, offset)).filter((object) => object.data.length > 0);
        expect(streams.length).toBeGreaterThan(0);
        for (const stream of streams) {
            expect(stream.dictionary).toContain("/Filter /FlateDecode");
            expect((stream.data[0] ?? 0) & 0x0f).toBe(8); // zlib: the deflate method in the first byte
        }

        const fontFiles = streams.filter((stream) => stream.dictionary.includes("/Length1"));
        expect(fontFiles).toHaveLength(2);
        const inflated = await Promise.all(fontFiles.map((stream) => inflate(new Uint8Array(stream.data))));
        expect(inflated.map((data) => data.length).sort()).toEqual([fonts.regular.bytes.length, fonts.bold.bytes.length].sort());
        const regularFile = inflated.find((data) => data.length === fonts.regular.bytes.length);
        expect(regularFile).toEqual(fonts.regular.bytes);

        const contents = await Promise.all(
            streams
                .filter((stream) => !stream.dictionary.includes("/Length1"))
                .map(async (stream) => latin1(await inflate(new Uint8Array(stream.data)))),
        );
        expect(contents.some((content) => content.startsWith("BT\n0 g\n") && content.endsWith("ET\n"))).toBe(true);
        expect(contents.some((content) => content.includes("beginbfchar"))).toBe(true);
    });

    it.runIf(typeof DecompressionStream === "function")("is read by the cabinet's own PDF reader, object by object", async () => {
        const pdf = await buildTextPdf({ ...protocol, lines: manyFields(120) }, files, { createdAt });
        const file = await PdfFile.read(pdf, pdf.length, new PdfBudget());
        const numbers = file.numbers();
        expect(numbers[0]).toBe(1);
        expect(numbers).toHaveLength(numbers.at(-1) ?? 0);
        for (const number of numbers) {
            expect(file.read(number), `object ${number}`).toBeDefined();
        }

        expect(nameAt(file.resolve(entryOf(file.trailer, "Root")), "Type")).toBe("Catalog");
        const pages = file.resolve(entryOf(file.resolve(entryOf(file.trailer, "Root")), "Pages"));
        expect(nameAt(pages, "Type")).toBe("Pages");
    });

    it("returns different identifiers for two documents", async () => {
        const first = latin1(await buildTextPdf(protocol, files, { compress: false, createdAt }));
        const second = latin1(await buildTextPdf(protocol, files, { compress: false, createdAt }));
        const id = (text: string) => /\/ID \[<([0-9A-F]{32})>/.exec(text)?.[1];
        expect(id(first)).toBeDefined();
        expect(id(first)).not.toBe(id(second));
    });
});

describe("layoutLines", () => {
    /**
     * Checks that no run of a line passes the right edge of the column.
     * @param lines The lines.
     * @param width The width of the column.
     */
    function expectWithin(lines: readonly PlacedLine[], width = bodyWidth): void {
        for (const line of lines) {
            for (const run of line.runs) {
                expect(run.x).toBeGreaterThanOrEqual(0);
                expect(run.x + run.width).toBeLessThanOrEqual(width + 1e-6);
            }
        }
    }

    /**
     * The text of a line.
     * @param line The line.
     * @returns Its runs joined.
     */
    const textOf = (line: PlacedLine) => line.runs.map((run) => run.text).join("");

    it("breaks a word too long for a line by characters, without passing the margin", () => {
        const word = "Ж".repeat(150);
        const lines = layoutLines([{ kind: "text", text: word }], fonts);
        expect(lines.length).toBeGreaterThan(1);
        expectWithin(lines);
        expect(lines.map(textOf).join("")).toBe(word);
    });

    it("breaks a long unbroken value of a field, the label first", () => {
        const value = "MIIB".repeat(80);
        const lines = layoutLines([{ kind: "field", label: "Серійний номер", value }], fonts);
        expect(lines.length).toBeGreaterThan(2);
        expectWithin(lines);
        expect(textOf(lines[0] ?? noLine)).toBe("Серійний номер:");
        expect(lines.slice(1).map(textOf).join("")).toBe(value);
    });

    it("wraps words of a field with the value continuing at the left margin", () => {
        const value = "слово ".repeat(60).trim();
        const lines = layoutLines([{ kind: "field", label: "Призначення", value }], fonts);
        expect(lines.length).toBeGreaterThan(1);
        expectWithin(lines);
        expect(textOf(lines[0] ?? noLine)).toMatch(/^Призначення: слово/);
        for (const line of lines.slice(1)) {
            expect(line.runs[0]?.x).toBe(0);
            expect(textOf(line)).toMatch(/^слово( слово)*$/);
        }

        expect(lines.map(textOf).join(" ")).toBe(`Призначення: ${value}`);
    });

    it("fits each wrapped line to the width, and wraps more in a narrower column", () => {
        const text = "Кваліфікований електронний підпис створено засобом КЕП у браузері. ".repeat(10);
        const wide = layoutLines([{ kind: "text", text }], fonts);
        const narrow = layoutLines([{ kind: "text", text }], fonts, 200);
        expectWithin(wide);
        expectWithin(narrow, 200);
        expect(narrow.length).toBeGreaterThan(wide.length);
        // A line that broke could not take the next word.
        for (let i = 0; i + 1 < wide.length; i++) {
            const next = textOf(wide[i + 1] ?? noLine).split(" ")[0] ?? "";
            expect(fonts.regular.widthOf(`${textOf(wide[i] ?? noLine)} ${next}`, 10)).toBeGreaterThan(bodyWidth);
        }
    });

    it("centers a title in bold, 11 pt", () => {
        const [line] = layoutLines([{ kind: "title", text: "Протокол" }], fonts);
        expect(line?.size).toBe(11);
        expect(line?.height).toBeCloseTo(13.75, 10);
        expect(line?.runs).toHaveLength(1);
        const run = line?.runs[0];
        expect(run?.font).toBe("bold");
        expect((run?.x ?? 0) + (run?.width ?? 0) / 2).toBeCloseTo(bodyWidth / 2, 6);
    });

    it("sets bold text in the bold font and plain text in the regular one", () => {
        const lines = layoutLines(
            [
                { kind: "text", text: "Жирний", bold: true },
                { kind: "text", text: "Звичайний" },
            ],
            fonts,
        );
        expect(lines.map((line) => line.runs[0]?.font)).toEqual(["bold", "regular"]);
        expect(lines[0]?.runs[0]?.width).toBeCloseTo(fonts.bold.widthOf("Жирний", 10), 10);
    });

    it("keeps empty lines, breaks at line feeds and collapses spaces", () => {
        const lines = layoutLines(
            [
                { kind: "blank" },
                { kind: "text", text: "Перший\r\nдругий\n\nчетвертий" },
                { kind: "text", text: "  кілька    пробілів\tі табуляція  " },
                { kind: "text", text: "" },
            ],
            fonts,
        );
        expect(lines.map(textOf)).toEqual(["", "Перший", "другий", "", "четвертий", "кілька пробілів і табуляція", ""]);
        expect(lines[0]?.height).toBe(12.5);
        expect(lines[0]?.baseline).toBeGreaterThan(0);
        expect(lines[0]?.baseline).toBeLessThan(12.5);
    });

    it("keeps a no-break space inside a word and composes decomposed letters", () => {
        const lines = layoutLines([{ kind: "text", text: "№ 1 ï" }], fonts);
        expect(lines.map(textOf)).toEqual(["№ 1 ï"]);
    });
});

describe("paginate", () => {
    it("starts a new page when a line does not fit and drops empty lines at its top", () => {
        // 58 lines of 12.5 pt fill the first page (728.5 pt), so the two empty lines would open the second one.
        const lines = layoutLines([...manyFields(58), { kind: "blank" }, { kind: "blank" }, ...manyFields(60)], fonts);
        const pages = paginate(lines);
        expect(pages.length).toBeGreaterThan(1);
        for (const page of pages) {
            expect(page.reduce((sum, line) => sum + line.height, 0)).toBeLessThanOrEqual(bodyHeight + 1e-6);
        }

        for (const page of pages.slice(1)) {
            expect(page[0]?.runs.length).toBeGreaterThan(0);
        }

        expect(pages[0]).toHaveLength(58);
        expect(pages.flat()).toHaveLength(lines.length - 2);
    });

    it("gives one empty page for no lines", () => {
        expect(paginate([])).toEqual([[]]);
    });
});
