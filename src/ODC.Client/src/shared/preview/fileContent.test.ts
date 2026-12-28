import { describe, expect, it } from "vitest";
import {
    imagePixels,
    imageType,
    maxImagePixels,
    maxTableColumns,
    maxTableRows,
    maxTextBytes,
    previewKind,
    readTable,
    readText,
} from "./fileContent";

/**
 * A file with the given bytes.
 * @param bytes The bytes.
 * @returns The buffer.
 */
function bufferOf(bytes: ArrayLike<number>): ArrayBuffer {
    return Uint8Array.from(bytes).buffer;
}

/**
 * A text file in UTF-8.
 * @param text The text.
 * @returns The buffer.
 */
function utf8(text: string): ArrayBuffer {
    return bufferOf(new TextEncoder().encode(text));
}

describe("previewKind", () => {
    it.each([
        ["order.pdf", true, "pdf"],
        ["order.pdf", false, null],
        ["scan.PNG", false, "image"],
        ["scan.jpeg", false, "image"],
        ["drawing.svg", false, null],
        ["page.html", false, null],
        ["note.txt", false, "text"],
        ["data.xml", false, "text"],
        ["data.json", false, "text"],
        ["list.csv", false, "csv"],
        ["order.docx", false, null],
        ["txt", false, null],
    ])("shows %s (a PDF: %s) as %s", (name, isPdf, kind) => {
        expect(previewKind(name, isPdf)).toBe(kind);
    });

    it("gives an image its own type and nothing else a type a browser draws", () => {
        expect(imageType("scan.png")).toBe("image/png");
        expect(imageType("scan.JPG")).toBe("image/jpeg");
        expect(imageType("drawing.svg")).toBe("application/octet-stream");
    });
});

/**
 * The beginning of a PNG of the given size: the signature and the header chunk.
 * @param width The width in pixels.
 * @param height The height in pixels.
 * @returns The file.
 */
function png(width: number, height: number): ArrayBuffer {
    const bytes = new Uint8Array(33);
    bytes.set([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52]);
    const view = new DataView(bytes.buffer);
    view.setUint32(16, width);
    view.setUint32(20, height);
    return bytes.buffer;
}

/**
 * A JPEG of the given size up to its frame header, after an application segment and a fill byte.
 * @param width The width in pixels.
 * @param height The height in pixels.
 * @param frame The marker of the frame header.
 * @returns The file.
 */
function jpeg(width: number, height: number, frame = 0xc2): ArrayBuffer {
    const start = [0xff, 0xd8, 0xff, 0xe0, 0x00, 0x04, 0x4a, 0x46, 0xff, 0xff, frame, 0x00, 0x11, 0x08];
    return bufferOf([...start, height >> 8, height & 0xff, width >> 8, width & 0xff, 0x03, 0, 0, 0]);
}

describe("imagePixels", () => {
    it("reads the size a PNG declares", () => {
        expect(imagePixels(png(1200, 800))).toBe(960_000);
        expect(imagePixels(png(30_000, 30_000))).toBe(900_000_000);
        expect(900_000_000).toBeGreaterThan(maxImagePixels);
    });

    it("reads the size of a JPEG from its frame header, baseline or progressive", () => {
        expect(imagePixels(jpeg(4000, 3000))).toBe(12_000_000);
        expect(imagePixels(jpeg(65_535, 65_535, 0xc0))).toBe(65_535 * 65_535);
    });

    it("tells no size of a file whose header gives none", () => {
        expect(imagePixels(bufferOf([137, 80, 78, 71]))).toBeNull();
        expect(imagePixels(bufferOf([]))).toBeNull();
        expect(imagePixels(utf8("not a picture at all, only a text of some length"))).toBeNull();
        // A table of Huffman codes is no frame header, and the picture's data ends the search.
        expect(imagePixels(bufferOf([0xff, 0xd8, 0xff, 0xc4, 0x00, 0x02, 0xff, 0xda, 0x00, 0x02, 0, 0, 0, 0]))).toBeNull();
        // A segment that claims to be longer than the file.
        expect(imagePixels(bufferOf([0xff, 0xd8, 0xff, 0xe0, 0xff, 0xff, 0, 0, 0, 0, 0, 0]))).toBeNull();
    });
});

describe("readText", () => {
    it("reads UTF-8, without its byte order mark", () => {
        expect(readText(utf8("Наказ № 5"))).toEqual({ text: "Наказ № 5", cut: false });
        expect(readText(bufferOf([0xef, 0xbb, 0xbf, 0x41])).text).toBe("A");
    });

    it("reads a text that is no UTF-8 as Windows-1251", () => {
        expect(readText(bufferOf([0xcd, 0xe0, 0xea, 0xe0, 0xe7, 0x20, 0xbf])).text).toBe("Наказ ї");
    });

    it("reads UTF-16 by its byte order mark", () => {
        expect(readText(bufferOf([0xff, 0xfe, 0x1d, 0x04])).text).toBe("Н");
        expect(readText(bufferOf([0xfe, 0xff, 0x04, 0x1d])).text).toBe("Н");
    });

    it("cuts a long text at a whole character", () => {
        // One Latin letter first, so the limit falls into the middle of a two-byte letter.
        const { text, cut } = readText(utf8(`a${"ї".repeat(maxTextBytes)}`));

        expect(cut).toBe(true);
        expect(text).toBe(`a${"ї".repeat(maxTextBytes / 2 - 1)}`);
    });

    it("decides the encoding by the whole file, not by the part that is shown", () => {
        const bytes = new Uint8Array(maxTextBytes + 1).fill(0x61);
        bytes[0] = 0xcd;
        bytes[maxTextBytes] = 0xcd;

        expect(readText(bytes.buffer).text.startsWith("Н")).toBe(true);
    });
});

describe("readTable", () => {
    /**
     * Reads a whole text as a table.
     * @param text The text.
     * @returns The rows.
     */
    const rowsOf = (text: string) => readTable({ text, cut: false }).rows;

    it.each([
        ["commas", "a,b\r\n1,2\r\n"],
        ["semicolons", "a;b\n1;2"],
        ["tabs", "a\tb\r1\t2"],
    ])("reads cells separated by %s", (_, text) => {
        expect(rowsOf(text)).toEqual([
            ["a", "b"],
            ["1", "2"],
        ]);
    });

    it("keeps separators, line breaks and quotes of a quoted cell", () => {
        expect(rowsOf('"a;b";"рядок 1\nрядок 2";"ТОВ ""Ромашка"""')).toEqual([["a;b", "рядок 1\nрядок 2", 'ТОВ "Ромашка"']]);
    });

    it("fills short rows, so every row has the same cells", () => {
        expect(rowsOf("a,b,c\n1")).toEqual([
            ["a", "b", "c"],
            ["1", "", ""],
        ]);
    });

    it("shows the first rows and says that there are more", () => {
        const exact = readTable({ text: "a,b\n".repeat(maxTableRows), cut: false });
        const more = readTable({ text: "a,b\n".repeat(maxTableRows + 1), cut: false });

        expect(exact.rows).toHaveLength(maxTableRows);
        expect(exact.cut).toBe(false);
        expect(more.rows).toHaveLength(maxTableRows);
        expect(more.cut).toBe(true);
    });

    it("shows the first columns and says that there are more", () => {
        const { rows, cut } = readTable({ text: ",".repeat(maxTableColumns), cut: false });

        expect(rows[0]).toHaveLength(maxTableColumns);
        expect(cut).toBe(true);
    });

    it("leaves out the row a cut text ends in", () => {
        expect(readTable({ text: "a,b\n1,", cut: true })).toEqual({ rows: [["a", "b"]], cut: true });
    });

    it("reads an empty file as no rows", () => {
        expect(rowsOf("")).toEqual([]);
    });
});
