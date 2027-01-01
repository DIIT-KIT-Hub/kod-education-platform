import { decode, entryOf, type PdfBudget, type PdfValue } from "@/shared/signing/pdfStructure";

/** The largest side of a JPEG. */
const largestSide = 65_535;

/**
 * Finds how many pixels data has as a picture of one format.
 * @param view The data.
 * @returns The pixels; 0 for data of anything else.
 */
type PictureReader = (view: DataView) => number;

/**
 * The filters whose data is a picture with a size of its own, also by their short names, and what reads it. The name decides,
 * as in pdf.js: the first bytes may be anything, since whatever stands before the picture is passed over (review R16-03).
 */
const pictureFilters = new Map<string, PictureReader>([
    ["DCTDecode", pixelsOfJpeg],
    ["DCT", pixelsOfJpeg],
    ["JPXDecode", pixelsOfJpeg2000],
]);

/**
 * Looks at bytes as the readers do.
 * @param data The bytes.
 * @returns The view.
 */
function viewOf(data: Uint8Array): DataView {
    return new DataView(data.buffer, data.byteOffset, data.byteLength);
}

/**
 * Finds how many pixels a JPEG or a JPEG 2000 has by its own data: the entries of the dictionary around it may say less, and
 * the picture is decoded with its own size (review R3-F01). For data whose filter is not known: the larger of what the two
 * formats say.
 * @param data The data.
 * @returns The pixels; 0 for anything else.
 */
export function pictureSize(data: Uint8Array): number {
    const view = viewOf(data);
    return Math.max(pixelsOfJpeg(view), pixelsOfJpeg2000(view));
}

/**
 * Finds the size of a JPEG 2000: every main header in the data counts, so none can stand in front of another.
 * @param view The data.
 * @returns The pixels.
 */
function pixelsOfJpeg2000(view: DataView): number {
    let most = 0;
    // SOC, then SIZ: its length, the capabilities, the far corner of the grid and the near one.
    for (let at = 0; at + 24 <= view.byteLength; at++) {
        if (view.getUint8(at) === 0xff && view.getUint32(at) === 0xff4fff51) {
            const width = view.getUint32(at + 8) - view.getUint32(at + 16);
            const height = view.getUint32(at + 12) - view.getUint32(at + 20);
            most = Math.max(most, width * height);
        }
    }

    return most;
}

/**
 * Finds the size of a JPEG: the frame before its first scan. Whatever stands before the picture is passed over, as pdf.js
 * does.
 * @param view The data.
 * @returns The pixels.
 */
function pixelsOfJpeg(view: DataView): number {
    let at = 0;
    while (at + 1 < view.byteLength && view.getUint16(at) !== 0xffd8) {
        at++;
    }

    at += 2;
    while (at + 4 <= view.byteLength) {
        const marker = view.getUint8(at + 1);
        if (view.getUint8(at) !== 0xff || marker === 0xff) {
            at++;
            continue;
        }

        const isFrame = marker >= 0xc0 && marker <= 0xcf && marker !== 0xc4 && marker !== 0xc8 && marker !== 0xcc;
        if (isFrame && at + 9 <= view.byteLength) {
            // A height of 0 is told only after the scan.
            return view.getUint16(at + 7) * (view.getUint16(at + 5) || largestSide);
        }

        if (marker === 0xda || marker === 0xd9) {
            return 0;
        }

        at += 2 + view.getUint16(at + 2);
    }

    return 0;
}

/**
 * Finds the pixels of an image by its own data, when it is a picture of a format that keeps its size.
 * @param pdf The file's bytes.
 * @param start The start of its data.
 * @param length The length of its data.
 * @param dictionary Its dictionary.
 * @param resolve Follows a reference.
 * @param budget The budget of the page.
 * @returns The pixels, 0 for data without a size of its own, or "unknown" when the picture lies under filters that are not
 * read here.
 */
export async function readPicture(
    pdf: Uint8Array,
    start: number,
    length: number,
    dictionary: PdfValue,
    resolve: (value: PdfValue | undefined) => PdfValue | undefined,
    budget: PdfBudget,
): Promise<number | "unknown"> {
    const given = resolve(entryOf(dictionary, "Filter") ?? entryOf(dictionary, "F"));
    const filters = (given?.kind === "array" ? given.items : [given]).map((item) => {
        const filter = resolve(item);
        return filter?.kind === "name" ? filter.name : "";
    });
    const read = pictureFilters.get(filters.at(-1) ?? "");
    if (read === undefined) {
        return 0;
    }

    const raw = pdf.subarray(start, start + length);
    if (filters.length === 1) {
        return read(viewOf(raw));
    }

    const around = filters[0] ?? "";
    if (filters.length > 2) {
        return "unknown";
    }

    if (around === "ASCIIHexDecode" || around === "ASCII85Decode") {
        budget.decoded(length);
        return read(viewOf(around === "ASCIIHexDecode" ? fromHex(raw) : fromAscii85(raw)));
    }

    try {
        const outer: PdfValue = { kind: "dictionary", entries: new Map([["Filter", { kind: "name", name: around }]]) };
        return read(viewOf(await decode(pdf, start, length, outer, budget)));
    } catch {
        return "unknown";
    }
}

/**
 * Reads data written as hexadecimal digits.
 * @param raw The text.
 * @returns The bytes.
 */
function fromHex(raw: Uint8Array): Uint8Array {
    const digits: number[] = [];
    for (const letter of raw) {
        const digit = Number.parseInt(String.fromCharCode(letter), 16);
        if (letter === 0x3e) {
            break;
        }

        if (!Number.isNaN(digit)) {
            digits.push(digit);
        }
    }

    return Uint8Array.from(
        { length: Math.ceil(digits.length / 2) },
        (_, index) => (digits[2 * index] ?? 0) * 16 + (digits[2 * index + 1] ?? 0),
    );
}

/**
 * Reads data written in base 85.
 * @param raw The text.
 * @returns The bytes.
 */
function fromAscii85(raw: Uint8Array): Uint8Array {
    const bytes: number[] = [];
    let group: number[] = [];
    const close = (kept: number) => {
        const value = group.reduce((sum, digit) => sum * 85 + digit, 0);
        for (let index = 0; index < kept; index++) {
            bytes.push(Math.floor(value / 256 ** (3 - index)) % 256);
        }

        group = [];
    };
    for (const letter of raw) {
        if (letter === 0x7e) {
            break;
        }

        if (letter === 0x7a && group.length === 0) {
            bytes.push(0, 0, 0, 0);
        } else if (letter >= 0x21 && letter <= 0x75) {
            group.push(letter - 0x21);
            if (group.length === 5) {
                close(4);
            }
        }
    }

    if (group.length > 1) {
        const kept = group.length - 1;
        while (group.length < 5) {
            group.push(84);
        }

        close(kept);
    }

    return Uint8Array.from(bytes);
}
