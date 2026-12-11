/**
 * Reads what a PDF writer needs of a TrueType font (`glyf` outlines): the metrics of its font descriptor, the character
 * map (formats 4 and 12), the advance widths and the PostScript name. Nothing is shaped: one code point is one glyph,
 * without kerning or ligatures, so the width of a text is the sum of its glyphs' advances. Every read is checked
 * against the bounds of the file and of its table; a font that breaks them throws {@link TrueTypeError}.
 */

/**
 * A font file cannot be read: it is no TrueType font, or a table lies outside the file or is too short.
 */
export class TrueTypeError extends Error {
    /**
     * Creates the error.
     * @param message What is wrong (English, for the log).
     */
    constructor(message: string) {
        super(`The font is malformed: ${message}`);
        this.name = "TrueTypeError";
    }
}

/** One table of the font: where it lies in the file. */
interface TableRecord {
    /** Its offset in the file. */
    readonly offset: number;
    /** Its length in bytes. */
    readonly length: number;
}

/**
 * Big-endian reads of the font's bytes, each checked against a range of the file (the whole file or one table).
 */
class FontReader {
    /** The view of the whole file. */
    private readonly view: DataView;

    /**
     * Creates the reader.
     * @param bytes The font file.
     * @param start Where the range read starts.
     * @param end Where it ends (exclusive).
     * @param what What the range is (for the error).
     */
    constructor(
        readonly bytes: Uint8Array<ArrayBuffer>,
        readonly start: number,
        readonly end: number,
        private readonly what: string,
    ) {
        this.view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    }

    /**
     * A reader of a table of the font.
     * @param bytes The font file.
     * @param tag The table's tag (for the error).
     * @param table Where the table lies.
     * @returns The reader, bound to the table.
     */
    static of(bytes: Uint8Array<ArrayBuffer>, tag: string, table: TableRecord): FontReader {
        return new FontReader(bytes, table.offset, table.offset + table.length, `the table '${tag}'`);
    }

    /**
     * Checks that `size` bytes at a position relative to the range lie inside it.
     * @param at The position, relative to the start of the range.
     * @param size How many bytes are read.
     * @returns The absolute position in the file.
     */
    private check(at: number, size: number): number {
        const absolute = this.start + at;
        if (!Number.isInteger(at) || at < 0 || size < 0 || absolute + size > this.end) {
            throw new TrueTypeError(`a read at ${at} of ${size} bytes leaves ${this.what}.`);
        }

        return absolute;
    }

    /**
     * An unsigned 16-bit value.
     * @param at Its position in the range.
     * @returns The value.
     */
    u16(at: number): number {
        return this.view.getUint16(this.check(at, 2));
    }

    /**
     * A signed 16-bit value.
     * @param at Its position in the range.
     * @returns The value.
     */
    i16(at: number): number {
        return this.view.getInt16(this.check(at, 2));
    }

    /**
     * An unsigned 32-bit value.
     * @param at Its position in the range.
     * @returns The value.
     */
    u32(at: number): number {
        return this.view.getUint32(this.check(at, 4));
    }

    /**
     * A signed 32-bit value.
     * @param at Its position in the range.
     * @returns The value.
     */
    i32(at: number): number {
        return this.view.getInt32(this.check(at, 4));
    }

    /**
     * A sub-range of this one.
     * @param at Where it starts, relative to this range.
     * @param length Its length.
     * @param what What it is (for the error).
     * @returns The reader of the sub-range.
     */
    sub(at: number, length: number, what: string): FontReader {
        const absolute = this.check(at, length);
        return new FontReader(this.bytes, absolute, absolute + length, what);
    }
}

/**
 * One segment of a format 4 character map.
 */
interface Segment {
    /** The first code of the segment. */
    readonly start: number;
    /** The last code of the segment. */
    readonly end: number;
    /** The delta added to the code (or to the glyph of the glyph array), modulo 65536. */
    readonly delta: number;
    /** The offset of the segment's glyphs from its own idRangeOffset entry, or 0 when the delta alone maps it. */
    readonly rangeOffset: number;
    /** The position of the segment's idRangeOffset entry, relative to the subtable. */
    readonly rangeOffsetAt: number;
}

/**
 * One group of a format 12 character map: consecutive codes to consecutive glyphs.
 */
interface Group {
    /** The first code. */
    readonly start: number;
    /** The last code. */
    readonly end: number;
    /** The glyph of the first code. */
    readonly glyph: number;
}

/**
 * A character map: the glyph of a Unicode code point.
 */
type CharacterMap = (codePoint: number) => number;

/**
 * A parsed TrueType font: its file, its metrics (in font units) and the glyphs of the code points.
 */
export class TrueTypeFont {
    /**
     * Creates the font; {@link TrueTypeFont.parse} reads one.
     * @param bytes The whole font file (embedded as it is).
     * @param postScriptName The PostScript name (name 6), reduced to the characters a PDF name may hold plainly.
     * @param unitsPerEm The font units of one em.
     * @param ascent The ascender (hhea), in font units.
     * @param descent The descender (hhea, negative), in font units.
     * @param capHeight The height of capital letters (OS/2 version 2 and later; else the ascent), in font units.
     * @param bbox The bounding box of all glyphs (head): xMin, yMin, xMax, yMax in font units.
     * @param italicAngle The italic angle in degrees (post), 0 for an upright font.
     * @param weight The weight class (OS/2), 400 when the font has none.
     * @param fixedPitch Whether every glyph has the same advance (post).
     * @param glyphCount The number of glyphs (maxp).
     * @param advances The advance width of every glyph, in font units.
     * @param map The character map.
     */
    private constructor(
        readonly bytes: Uint8Array<ArrayBuffer>,
        readonly postScriptName: string,
        readonly unitsPerEm: number,
        readonly ascent: number,
        readonly descent: number,
        readonly capHeight: number,
        readonly bbox: readonly [number, number, number, number],
        readonly italicAngle: number,
        readonly weight: number,
        readonly fixedPitch: boolean,
        readonly glyphCount: number,
        private readonly advances: Uint16Array,
        private readonly map: CharacterMap,
    ) {}

    /**
     * Reads a TrueType font.
     * @param data The font file (copied, so the caller may reuse its buffer).
     * @returns The font.
     */
    static parse(data: ArrayBuffer | Uint8Array): TrueTypeFont {
        const bytes = new Uint8Array(data instanceof Uint8Array ? data : new Uint8Array(data));
        const file = new FontReader(bytes, 0, bytes.length, "the file");
        const version = file.u32(0);
        if (version === 0x4f54544f) {
            throw new TrueTypeError("it has CFF outlines (OpenType 'OTTO'), not TrueType ones.");
        }

        if (version !== 0x00010000 && version !== 0x74727565) {
            throw new TrueTypeError("it is no TrueType font.");
        }

        const tables = readTables(file);
        const table = (tag: string): FontReader => {
            const record = tables.get(tag);
            if (record === undefined) {
                throw new TrueTypeError(`the table '${tag}' is missing.`);
            }

            return FontReader.of(bytes, tag, record);
        };
        const optional = (tag: string): FontReader | null => {
            const record = tables.get(tag);
            return record === undefined ? null : FontReader.of(bytes, tag, record);
        };

        if (!tables.has("glyf") || !tables.has("loca")) {
            throw new TrueTypeError("it has no 'glyf' outlines.");
        }

        const head = table("head");
        if (head.u32(12) !== 0x5f0f3cf5) {
            throw new TrueTypeError("the table 'head' has no magic number.");
        }

        const unitsPerEm = head.u16(18);
        if (unitsPerEm < 16 || unitsPerEm > 16384) {
            throw new TrueTypeError(`unitsPerEm ${unitsPerEm} is out of range.`);
        }

        const bbox: [number, number, number, number] = [head.i16(36), head.i16(38), head.i16(40), head.i16(42)];
        const hhea = table("hhea");
        const ascent = hhea.i16(4);
        const descent = hhea.i16(6);
        const metricCount = hhea.u16(34);
        const glyphCount = table("maxp").u16(4);
        if (glyphCount === 0 || metricCount === 0 || metricCount > glyphCount) {
            throw new TrueTypeError(`${metricCount} horizontal metrics do not fit ${glyphCount} glyphs.`);
        }

        const advances = readAdvances(table("hmtx"), metricCount, glyphCount);

        const os2 = optional("OS/2");
        const os2Version = os2?.u16(0) ?? 0;
        const weight = os2 === null ? 400 : os2.u16(4);
        const capHeight = os2 !== null && os2Version >= 2 ? os2.i16(88) : ascent;

        const post = optional("post");
        const italicAngle = post === null ? 0 : post.i32(4) / 65536;
        const fixedPitch = post === null ? false : post.u32(12) !== 0;

        const name = optional("name");
        const postScriptName = (name === null ? null : readPostScriptName(name)) ?? "TrueTypeFont";

        return new TrueTypeFont(
            bytes,
            postScriptName,
            unitsPerEm,
            ascent,
            descent,
            capHeight,
            bbox,
            italicAngle,
            weight,
            fixedPitch,
            glyphCount,
            advances,
            readCharacterMap(table("cmap"), glyphCount),
        );
    }

    /**
     * The glyph of a code point.
     * @param codePoint The Unicode code point.
     * @returns The glyph id, 0 (`.notdef`) when the font has none.
     */
    glyphOf(codePoint: number): number {
        return this.map(codePoint);
    }

    /**
     * The advance width of a glyph.
     * @param glyph The glyph id.
     * @returns The advance in font units (that of `.notdef` for an unknown glyph).
     */
    advanceOf(glyph: number): number {
        return this.advances[glyph] ?? this.advances[0] ?? 0;
    }

    /**
     * The width of a text set in this font, glyph by glyph without kerning.
     * @param text The text.
     * @param size The font size in points.
     * @returns The width in points.
     */
    widthOf(text: string, size: number): number {
        let units = 0;
        for (const character of text) {
            units += this.advanceOf(this.glyphOf(character.codePointAt(0) ?? 0));
        }

        return (units * size) / this.unitsPerEm;
    }
}

/**
 * Reads the table directory.
 * @param file The reader of the whole file.
 * @returns The tables by tag.
 */
function readTables(file: FontReader): Map<string, TableRecord> {
    const count = file.u16(4);
    const tables = new Map<string, TableRecord>();
    for (let i = 0; i < count; i++) {
        const at = 12 + 16 * i;
        const tag = String.fromCharCode(file.bytes[at] ?? 0, file.bytes[at + 1] ?? 0, file.bytes[at + 2] ?? 0, file.bytes[at + 3] ?? 0);
        file.u32(at); // the tag itself must lie inside the file
        const offset = file.u32(at + 8);
        const length = file.u32(at + 12);
        if (offset + length > file.end) {
            throw new TrueTypeError(`the table '${tag}' lies outside the file.`);
        }

        tables.set(tag, { offset, length });
    }

    return tables;
}

/**
 * Reads the advance widths (hmtx): the glyphs after the last metric take its advance.
 * @param hmtx The table.
 * @param metricCount hhea.numberOfHMetrics.
 * @param glyphCount maxp.numGlyphs.
 * @returns The advance of every glyph.
 */
function readAdvances(hmtx: FontReader, metricCount: number, glyphCount: number): Uint16Array {
    const advances = new Uint16Array(glyphCount);
    let last = 0;
    for (let glyph = 0; glyph < glyphCount; glyph++) {
        if (glyph < metricCount) {
            last = hmtx.u16(4 * glyph);
        }

        advances[glyph] = last;
    }

    return advances;
}

/**
 * Reads the PostScript name (name 6): from a Windows or Unicode record (UTF-16BE), else a Macintosh one (Roman, read
 * as ASCII). Only the characters a PostScript name may hold are kept, so it is a plain PDF name.
 * @param name The table.
 * @returns The name, or null when the font has none.
 */
function readPostScriptName(name: FontReader): string | null {
    const count = name.u16(2);
    const storage = name.u16(4);
    let best: { readonly rank: number; readonly text: string } | null = null;
    for (let i = 0; i < count; i++) {
        const at = 6 + 12 * i;
        const platform = name.u16(at);
        if (name.u16(at + 6) !== 6) {
            continue;
        }

        const length = name.u16(at + 8);
        const offset = storage + name.u16(at + 10);
        const wide = platform === 3 || platform === 0;
        const rank = platform === 3 ? 0 : platform === 0 ? 1 : 2;
        if (best !== null && best.rank <= rank) {
            continue;
        }

        let text = "";
        if (wide) {
            for (let j = 0; j + 1 < length; j += 2) {
                text += String.fromCharCode(name.u16(offset + j));
            }
        } else {
            const raw = name.sub(offset, length, "a name record");
            for (let j = 0; j < length; j++) {
                text += String.fromCharCode(raw.bytes[raw.start + j] ?? 0);
            }
        }

        best = { rank, text };
    }

    const plain = best?.text.replace(/[^\x21-\x7e]|[()<>[\]{}/%#]/g, "") ?? "";
    return plain.length > 0 ? plain.slice(0, 127) : null;
}

/**
 * Reads the character map: a format 12 subtable of Unicode (3,10 or 0,4/0,6) when there is one, else a format 4 of the
 * BMP (3,1, else 0,x).
 * @param cmap The table.
 * @param glyphCount maxp.numGlyphs (a glyph beyond it maps to 0).
 * @returns The map.
 */
function readCharacterMap(cmap: FontReader, glyphCount: number): CharacterMap {
    const count = cmap.u16(2);
    let full: FontReader | null = null;
    let bmp: { readonly rank: number; readonly reader: FontReader } | null = null;
    for (let i = 0; i < count; i++) {
        const at = 4 + 8 * i;
        const platform = cmap.u16(at);
        const encoding = cmap.u16(at + 2);
        const offset = cmap.u32(at + 4);
        const format = cmap.u16(offset);
        const unicode = platform === 0 || (platform === 3 && (encoding === 1 || encoding === 10));
        if (!unicode) {
            continue;
        }

        if (format === 12 && full === null) {
            const length = cmap.u32(offset + 4);
            full = cmap.sub(offset, length, "the cmap subtable of format 12");
        } else if (format === 4) {
            const rank = platform === 3 ? 0 : 1;
            if (bmp === null || rank < bmp.rank) {
                // Read to the end of the table: large fonts overflow the 16-bit length of format 4.
                bmp = { rank, reader: cmap.sub(offset, cmap.end - cmap.start - offset, "the cmap subtable of format 4") };
            }
        }
    }

    const map = full !== null ? readFormat12(full) : bmp !== null ? readFormat4(bmp.reader) : null;
    if (map === null) {
        throw new TrueTypeError("it has no Unicode character map of format 4 or 12.");
    }

    return (codePoint) => {
        const glyph = map(codePoint);
        return glyph < glyphCount ? glyph : 0;
    };
}

/**
 * Reads a format 4 subtable (segments of the BMP).
 * @param table The subtable.
 * @returns Its map.
 */
function readFormat4(table: FontReader): CharacterMap {
    const segmentCount = table.u16(6) / 2;
    if (!Number.isInteger(segmentCount) || segmentCount === 0) {
        throw new TrueTypeError("the cmap subtable of format 4 has an odd segment count.");
    }

    const ends = 14;
    const starts = ends + 2 * segmentCount + 2;
    const deltas = starts + 2 * segmentCount;
    const rangeOffsets = deltas + 2 * segmentCount;
    const segments: Segment[] = [];
    for (let i = 0; i < segmentCount; i++) {
        const start = table.u16(starts + 2 * i);
        const end = table.u16(ends + 2 * i);
        if (end < start) {
            throw new TrueTypeError("a cmap segment ends before it starts.");
        }

        segments.push({
            start,
            end,
            delta: table.i16(deltas + 2 * i),
            rangeOffset: table.u16(rangeOffsets + 2 * i),
            rangeOffsetAt: rangeOffsets + 2 * i,
        });
    }

    return (codePoint) => {
        if (codePoint > 0xffff) {
            return 0;
        }

        const segment = findSegment(segments, codePoint);
        if (segment === undefined) {
            return 0;
        }

        if (segment.rangeOffset === 0) {
            return (codePoint + segment.delta) & 0xffff;
        }

        const glyph = table.u16(segment.rangeOffsetAt + segment.rangeOffset + 2 * (codePoint - segment.start));
        return glyph === 0 ? 0 : (glyph + segment.delta) & 0xffff;
    };
}

/**
 * Finds the segment of a code (the first whose end is not below it), by binary search over the sorted ends.
 * @param segments The segments.
 * @param code The code.
 * @returns The segment holding the code, or undefined.
 */
function findSegment(segments: readonly Segment[], code: number): Segment | undefined {
    let low = 0;
    let high = segments.length - 1;
    while (low <= high) {
        const middle = (low + high) >> 1;
        const segment = segments[middle];
        if (segment === undefined) {
            return undefined;
        }

        if (code > segment.end) {
            low = middle + 1;
        } else if (code < segment.start) {
            high = middle - 1;
        } else {
            return segment;
        }
    }

    return undefined;
}

/**
 * Reads a format 12 subtable (groups over all of Unicode).
 * @param table The subtable.
 * @returns Its map.
 */
function readFormat12(table: FontReader): CharacterMap {
    const count = table.u32(12);
    if (count > (table.end - table.start - 16) / 12) {
        throw new TrueTypeError("the cmap subtable of format 12 claims more groups than it holds.");
    }

    const groups: Group[] = [];
    for (let i = 0; i < count; i++) {
        const at = 16 + 12 * i;
        const start = table.u32(at);
        const end = table.u32(at + 4);
        if (end < start) {
            throw new TrueTypeError("a cmap group ends before it starts.");
        }

        groups.push({ start, end, glyph: table.u32(at + 8) });
    }

    return (codePoint) => {
        let low = 0;
        let high = groups.length - 1;
        while (low <= high) {
            const middle = (low + high) >> 1;
            const group = groups[middle];
            if (group === undefined) {
                return 0;
            }

            if (codePoint > group.end) {
                low = middle + 1;
            } else if (codePoint < group.start) {
                high = middle - 1;
            } else {
                return group.glyph + (codePoint - group.start);
            }
        }

        return 0;
    };
}
