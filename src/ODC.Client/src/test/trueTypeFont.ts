/**
 * Writes small TrueType font files for the tests of the font reader and the PDF writer: only the tables they read, with
 * the values a test chooses, so every branch of the reader (character maps of formats 4 and 12, optional tables, names
 * of every platform, broken tables) can be reached without a real font.
 */

/** A big-endian byte writer. */
export class Bytes {
    /** The bytes written. */
    private readonly values: number[] = [];

    /**
     * Appends an unsigned 8-bit value.
     * @param value The value.
     * @returns This writer.
     */
    u8(value: number): this {
        this.values.push(value & 0xff);
        return this;
    }

    /**
     * Appends an unsigned 16-bit value.
     * @param value The value.
     * @returns This writer.
     */
    u16(value: number): this {
        return this.u8(value >> 8).u8(value);
    }

    /**
     * Appends a signed 16-bit value.
     * @param value The value.
     * @returns This writer.
     */
    i16(value: number): this {
        return this.u16(value & 0xffff);
    }

    /**
     * Appends an unsigned 32-bit value.
     * @param value The value.
     * @returns This writer.
     */
    u32(value: number): this {
        return this.u16(Math.floor(value / 0x10000) & 0xffff).u16(value & 0xffff);
    }

    /**
     * Appends a signed 32-bit value.
     * @param value The value.
     * @returns This writer.
     */
    i32(value: number): this {
        return this.u32(value >>> 0);
    }

    /**
     * Appends bytes.
     * @param bytes The bytes.
     * @returns This writer.
     */
    raw(bytes: ArrayLike<number>): this {
        for (let i = 0; i < bytes.length; i++) {
            this.u8(bytes[i] ?? 0);
        }

        return this;
    }

    /**
     * Appends zero bytes up to a length.
     * @param length The length the bytes reach.
     * @returns This writer.
     */
    padTo(length: number): this {
        while (this.values.length < length) {
            this.u8(0);
        }

        return this;
    }

    /** How many bytes were written. */
    get length(): number {
        return this.values.length;
    }

    /**
     * The bytes written.
     * @returns A new array.
     */
    bytes(): Uint8Array<ArrayBuffer> {
        return new Uint8Array(this.values);
    }
}

/** A segment of a format 4 character map. */
export interface Format4Segment {
    /** The first code. */
    readonly start: number;
    /** The last code. */
    readonly end: number;
    /** The delta added to the code (or to the glyph of the glyph array). */
    readonly delta?: number;
    /** The glyphs of the segment's codes, through the glyph array (the delta alone maps it when absent). */
    readonly glyphs?: readonly number[];
}

/**
 * A format 4 subtable; the closing 0xFFFF segment is added.
 * @param segments The segments, in ascending order.
 * @param segmentCountTimesTwo segCountX2 as written (a test may break it).
 * @returns The subtable.
 */
export function format4(segments: readonly Format4Segment[], segmentCountTimesTwo?: number): Uint8Array<ArrayBuffer> {
    const all: Format4Segment[] = [...segments, { start: 0xffff, end: 0xffff, delta: 1 }];
    const count = all.length;
    const table = new Bytes()
        .u16(4)
        .u16(0) // the length: the reader reads to the end of the table
        .u16(0)
        .u16(segmentCountTimesTwo ?? count * 2)
        .u16(0)
        .u16(0)
        .u16(0);
    for (const segment of all) {
        table.u16(segment.end);
    }

    table.u16(0);
    for (const segment of all) {
        table.u16(segment.start);
    }

    for (const segment of all) {
        table.i16(segment.delta ?? 0);
    }

    // idRangeOffset: from each entry to the segment's first glyph in the array that follows the entries.
    let arrayAt = 0;
    all.forEach((segment, index) => {
        if (segment.glyphs === undefined) {
            table.u16(0);
        } else {
            table.u16(2 * (count - index) + 2 * arrayAt);
            arrayAt += segment.glyphs.length;
        }
    });
    for (const segment of all) {
        for (const glyph of segment.glyphs ?? []) {
            table.u16(glyph);
        }
    }

    return table.bytes();
}

/** A group of a format 12 character map. */
export interface Format12Group {
    /** The first code. */
    readonly start: number;
    /** The last code. */
    readonly end: number;
    /** The glyph of the first code. */
    readonly glyph: number;
}

/**
 * A format 12 subtable.
 * @param groups The groups, in ascending order.
 * @param claimed numGroups as written (a test may claim more than there are).
 * @returns The subtable.
 */
export function format12(groups: readonly Format12Group[], claimed?: number): Uint8Array<ArrayBuffer> {
    const table = new Bytes()
        .u16(12)
        .u16(0)
        .u32(16 + 12 * groups.length)
        .u32(0)
        .u32(claimed ?? groups.length);
    for (const group of groups) {
        table.u32(group.start).u32(group.end).u32(group.glyph);
    }

    return table.bytes();
}

/** A subtable of the character map with its platform and encoding. */
export interface CmapEncoding {
    /** The platform (0 Unicode, 1 Macintosh, 3 Windows). */
    readonly platform: number;
    /** The encoding of the platform. */
    readonly encoding: number;
    /** The subtable. */
    readonly subtable: Uint8Array;
}

/**
 * The character map table.
 * @param encodings Its subtables.
 * @returns The table.
 */
export function cmap(encodings: readonly CmapEncoding[]): Uint8Array<ArrayBuffer> {
    const table = new Bytes().u16(0).u16(encodings.length);
    let offset = 4 + 8 * encodings.length;
    for (const encoding of encodings) {
        table.u16(encoding.platform).u16(encoding.encoding).u32(offset);
        offset += encoding.subtable.length;
    }

    for (const encoding of encodings) {
        table.raw(encoding.subtable);
    }

    return table.bytes();
}

/** A record of the name table. */
export interface NameRecord {
    /** The platform (0 Unicode, 1 Macintosh, 3 Windows). */
    readonly platform: number;
    /** The name's id (6: the PostScript name). */
    readonly id: number;
    /** The text (UTF-16BE for the platforms 0 and 3, one byte per character for 1). */
    readonly text: string;
}

/**
 * The name table.
 * @param records Its records.
 * @returns The table.
 */
export function names(records: readonly NameRecord[]): Uint8Array<ArrayBuffer> {
    const storage = new Bytes();
    const table = new Bytes()
        .u16(0)
        .u16(records.length)
        .u16(6 + 12 * records.length);
    for (const record of records) {
        const start = storage.length;
        for (const character of record.text) {
            if (record.platform === 1) {
                storage.u8(character.charCodeAt(0));
            } else {
                storage.u16(character.charCodeAt(0));
            }
        }

        table
            .u16(record.platform)
            .u16(record.platform === 1 ? 0 : 1)
            .u16(0)
            .u16(record.id)
            .u16(storage.length - start)
            .u16(start);
    }

    return table.raw(storage.bytes()).bytes();
}

/** What a test font is made of. */
export interface FontParts {
    /** The version of the file (0x00010000 by default; 0x74727565 is Apple's 'true'). */
    readonly version?: number;
    /** The font units of one em. */
    readonly unitsPerEm?: number;
    /** The magic number of head. */
    readonly magic?: number;
    /** The bounding box. */
    readonly bbox?: readonly [number, number, number, number];
    /** The ascender. */
    readonly ascent?: number;
    /** The descender. */
    readonly descent?: number;
    /** The number of glyphs (maxp). */
    readonly glyphCount?: number;
    /** The advances of the horizontal metrics (their number is hhea.numberOfHMetrics). */
    readonly advances?: readonly number[];
    /** The number of horizontal metrics as written (the advances' count by default). */
    readonly metricCount?: number;
    /** The character map (a format 4 map of A, B and C by default). */
    readonly cmap?: Uint8Array;
    /** The OS/2 table: its version, weight class and cap height (absent when undefined). */
    readonly os2?: { readonly version: number; readonly weight: number; readonly capHeight?: number };
    /** The post table: italic angle in degrees and fixed pitch (absent when undefined). */
    readonly post?: { readonly italicAngle: number; readonly fixedPitch: boolean };
    /** The name table (absent when undefined). */
    readonly name?: Uint8Array;
    /** Tables left out. */
    readonly without?: readonly string[];
}

/**
 * Writes a TrueType font file of the parts given.
 * @param parts The parts.
 * @returns The file.
 */
export function trueTypeFont(parts: FontParts = {}): Uint8Array<ArrayBuffer> {
    const advances = parts.advances ?? [500, 600, 700, 800];
    const [xMin, yMin, xMax, yMax] = parts.bbox ?? [-50, -250, 950, 900];
    const tables = new Map<string, Uint8Array>();
    tables.set(
        "head",
        new Bytes()
            .padTo(12)
            .u32(parts.magic ?? 0x5f0f3cf5)
            .u16(0)
            .u16(parts.unitsPerEm ?? 1000)
            .padTo(36)
            .i16(xMin)
            .i16(yMin)
            .i16(xMax)
            .i16(yMax)
            .padTo(54)
            .bytes(),
    );
    tables.set(
        "hhea",
        new Bytes()
            .u32(0x00010000)
            .i16(parts.ascent ?? 800)
            .i16(parts.descent ?? -200)
            .padTo(34)
            .u16(parts.metricCount ?? advances.length)
            .bytes(),
    );
    tables.set(
        "maxp",
        new Bytes()
            .u32(0x00005000)
            .u16(parts.glyphCount ?? advances.length)
            .bytes(),
    );
    const hmtx = new Bytes();
    for (const advance of advances) {
        hmtx.u16(advance).i16(0);
    }

    tables.set("hmtx", hmtx.bytes());
    tables.set("glyf", new Uint8Array(4));
    tables.set("loca", new Uint8Array(4));
    tables.set(
        "cmap",
        parts.cmap ?? cmap([{ platform: 3, encoding: 1, subtable: format4([{ start: 0x41, end: 0x43, delta: 1 - 0x41 }]) }]),
    );
    if (parts.os2 !== undefined) {
        const os2 = new Bytes().u16(parts.os2.version).u16(0).u16(parts.os2.weight).padTo(88);
        tables.set("OS/2", (parts.os2.version >= 2 ? os2.i16(parts.os2.capHeight ?? 0).padTo(96) : os2.padTo(78)).bytes());
    }

    if (parts.post !== undefined) {
        tables.set(
            "post",
            new Bytes()
                .u32(0x00030000)
                .i32(Math.round(parts.post.italicAngle * 65536))
                .i16(0)
                .i16(0)
                .u32(parts.post.fixedPitch ? 1 : 0)
                .padTo(32)
                .bytes(),
        );
    }

    if (parts.name !== undefined) {
        tables.set("name", parts.name);
    }

    for (const tag of parts.without ?? []) {
        tables.delete(tag);
    }

    const entries = [...tables].sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
    const file = new Bytes()
        .u32(parts.version ?? 0x00010000)
        .u16(entries.length)
        .u16(0)
        .u16(0)
        .u16(0);
    let offset = 12 + 16 * entries.length;
    const placed: number[] = [];
    for (const [, data] of entries) {
        placed.push(offset);
        offset += Math.ceil(data.length / 4) * 4;
    }

    entries.forEach(([tag, data], index) => {
        file.raw(Array.from(tag, (character) => character.charCodeAt(0)))
            .u32(0)
            .u32(placed[index] ?? 0)
            .u32(data.length);
    });
    for (const [, data] of entries) {
        file.raw(data).padTo(Math.ceil(file.length / 4) * 4);
    }

    return file.bytes();
}
