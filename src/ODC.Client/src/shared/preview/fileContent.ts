/**
 * How a file of a document is shown inside the cabinet.
 */
export type PreviewKind = "pdf" | "image" | "text" | "csv";

/** The most bytes of a text that are shown: 200 KB. */
export const maxTextBytes = 200 * 1024;

/** The most rows of a table that are shown. */
export const maxTableRows = 200;

/** The most columns of a table that are shown: a file of separators alone would freeze the page. */
export const maxTableColumns = 50;

/**
 * The most pixels of an image that is shown: 64 million, as many as the cabinet itself decodes of a photo (the server's
 * `ImageEncoder`: the whole frame of a phone's 50-megapixel sensor, 8192 × 6144, is a little over 50 million; review
 * R4-D04). A file of a few kilobytes may declare tens of thousands of pixels a side, and a browser that decodes it takes
 * gigabytes for the tab.
 */
export const maxImagePixels = 64_000_000;

/** The images that are shown, by extension: the ones a document may be. SVG is never among them, since it is a document of its own. */
const imageTypes: ReadonlyMap<string, string> = new Map([
    ["png", "image/png"],
    ["jpg", "image/jpeg"],
    ["jpeg", "image/jpeg"],
]);

/** The files shown as plain text, by extension. */
const textExtensions: ReadonlySet<string> = new Set(["txt", "xml", "json"]);

/**
 * The extension of a file.
 * @param fileName The file's name.
 * @returns The extension in lower case, empty without one.
 */
function extensionOf(fileName: string): string {
    const dot = fileName.lastIndexOf(".");
    return dot < 0 ? "" : fileName.slice(dot + 1).toLowerCase();
}

/**
 * Tells how a file is shown.
 * @param fileName The file's name.
 * @param isPdf Whether the server registered it as a PDF; the name alone makes no PDF.
 * @returns The kind, or null when the file can only be downloaded.
 */
export function previewKind(fileName: string, isPdf: boolean): PreviewKind | null {
    if (isPdf) {
        return "pdf";
    }

    const extension = extensionOf(fileName);
    if (imageTypes.has(extension)) {
        return "image";
    }

    if (extension === "csv") {
        return "csv";
    }

    return textExtensions.has(extension) ? "text" : null;
}

/**
 * The media type of an image that is shown.
 * @param fileName The file's name.
 * @returns The type; one no browser draws for any other file.
 */
export function imageType(fileName: string): string {
    return imageTypes.get(extensionOf(fileName)) ?? "application/octet-stream";
}

/** The first bytes of every PNG file. */
const pngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a] as const;

/**
 * The pixels a PNG declares in its header, which is its first chunk.
 * @param view The file.
 * @returns Width times height, or null when the file does not begin as a PNG does.
 */
function pngPixels(view: DataView): number | null {
    if (view.byteLength < 24 || pngSignature.some((byte, index) => view.getUint8(index) !== byte)) {
        return null;
    }

    // The length of the first chunk (4 bytes), its name «IHDR», then the width and the height.
    return view.getUint32(12) === 0x49484452 ? view.getUint32(16) * view.getUint32(20) : null;
}

/**
 * The pixels a JPEG declares in its frame header, found by walking its segments.
 * @param view The file.
 * @returns Width times height, or null when no frame header is found before the picture's data.
 */
function jpegPixels(view: DataView): number | null {
    if (view.byteLength < 4 || view.getUint16(0) !== 0xffd8) {
        return null;
    }

    let offset = 2;
    while (offset + 9 <= view.byteLength && view.getUint8(offset) === 0xff) {
        const marker = view.getUint8(offset + 1);
        if (marker === 0xff) {
            // A fill byte before a marker.
            offset += 1;
        } else if (marker >= 0xc0 && marker <= 0xcf && marker !== 0xc4 && marker !== 0xc8 && marker !== 0xcc) {
            // A start of frame: the length, the precision, then the height and the width.
            return view.getUint16(offset + 5) * view.getUint16(offset + 7);
        } else if (marker === 0xda || marker === 0xd9) {
            // The picture's data or the end of the file: no frame header came before it.
            return null;
        } else {
            offset += 2 + view.getUint16(offset + 2);
        }
    }

    return null;
}

/**
 * The pixels an image declares, read from its header without decoding anything.
 * @param bytes The file.
 * @returns Width times height; null for a file whose header tells no size, which a browser will not draw either.
 */
export function imagePixels(bytes: ArrayBuffer): number | null {
    const view = new DataView(bytes);
    return pngPixels(view) ?? jpegPixels(view);
}

/**
 * The beginning of a text file.
 */
export interface TextContent {
    /** The text. */
    readonly text: string;
    /** Whether the file goes on after it. */
    readonly cut: boolean;
}

/**
 * Finds the encoding of a text: the one its byte order mark names, UTF-8 when the whole file is valid UTF-8, else
 * Windows-1251, in which older Ukrainian programs write.
 * @param bytes The whole file: its beginning alone may hold only Latin letters.
 * @returns The label of the encoding.
 */
function encodingOf(bytes: Uint8Array<ArrayBuffer>): string {
    if (bytes[0] === 0xff && bytes[1] === 0xfe) {
        return "utf-16le";
    }

    if (bytes[0] === 0xfe && bytes[1] === 0xff) {
        return "utf-16be";
    }

    try {
        new TextDecoder("utf-8", { fatal: true }).decode(bytes);
        return "utf-8";
    } catch {
        return "windows-1251";
    }
}

/**
 * Reads the beginning of a text file.
 * @param buffer The file; it is left as it is.
 * @returns At most {@link maxTextBytes} of it, never ending in half a character.
 */
export function readText(buffer: ArrayBuffer): TextContent {
    const bytes = new Uint8Array(buffer);
    const cut = bytes.length > maxTextBytes;
    // A stream that goes on keeps the bytes of an unfinished character to itself.
    const text = new TextDecoder(encodingOf(bytes)).decode(bytes.subarray(0, maxTextBytes), { stream: cut });
    return { text, cut };
}

/**
 * The beginning of a table.
 */
export interface TableContent {
    /** The rows, each with the same number of cells. */
    readonly rows: readonly (readonly string[])[];
    /** Whether the file has more rows or columns. */
    readonly cut: boolean;
}

/**
 * Finds what separates the cells: the candidate the first line has most of outside quotes.
 * @param text The text of the file.
 * @returns The separator; a comma when the line has none.
 */
function separatorOf(text: string): string {
    const counts = new Map([
        [",", 0],
        [";", 0],
        ["\t", 0],
    ]);
    let quoted = false;
    for (const char of text) {
        if (char === '"') {
            quoted = !quoted;
        } else if (!quoted && (char === "\n" || char === "\r")) {
            break;
        } else if (!quoted && counts.has(char)) {
            counts.set(char, (counts.get(char) ?? 0) + 1);
        }
    }

    return [...counts].reduce((best, next) => (next[1] > best[1] ? next : best))[0];
}

/**
 * Reads the beginning of a CSV file (RFC 4180: quoted cells may hold separators, line breaks and doubled quotes).
 * @param content The text.
 * @returns At most {@link maxTableRows} rows and {@link maxTableColumns} columns.
 */
export function readTable({ text, cut }: TextContent): TableContent {
    const separator = separatorOf(text);
    const rows: string[][] = [];
    let row: string[] = [];
    let cell = "";
    let quoted = false;

    // One row more than is shown tells that there are more.
    for (let index = 0; index < text.length && rows.length <= maxTableRows; index++) {
        const char = text.charAt(index);
        if (quoted) {
            if (char !== '"') {
                cell += char;
            } else if (text.charAt(index + 1) === '"') {
                cell += char;
                index++;
            } else {
                quoted = false;
            }
        } else if (char === '"' && cell === "") {
            quoted = true;
        } else if (char === separator) {
            row.push(cell);
            cell = "";
        } else if (char === "\n" || char === "\r") {
            if (char === "\r" && text.charAt(index + 1) === "\n") {
                index++;
            }

            rows.push([...row, cell]);
            row = [];
            cell = "";
        } else {
            cell += char;
        }
    }

    // The last line without a line break. Where the text was cut it is only a part of a row.
    if (!cut && rows.length <= maxTableRows && (cell !== "" || row.length > 0)) {
        rows.push([...row, cell]);
    }

    const width = rows.reduce((widest, item) => Math.max(widest, item.length), 0);
    const columns = Math.min(width, maxTableColumns);
    return {
        rows: rows.slice(0, maxTableRows).map((item) => Array.from({ length: columns }, (_, index) => item[index] ?? "")),
        cut: cut || rows.length > maxTableRows || width > maxTableColumns,
    };
}
