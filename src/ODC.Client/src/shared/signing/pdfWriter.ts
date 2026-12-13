import boldUrl from "./fonts/Manrope-Bold.ttf?url";
import regularUrl from "./fonts/Manrope-Regular.ttf?url";
import { TrueTypeFont } from "./trueType";

/**
 * Writes a PDF of text lines on A4 pages by hand, without a library: the protocol of a qualified electronic signature
 * made in the browser. The fonts (Manrope, regular and bold) are embedded whole as TrueType (`/FontFile2`) behind
 * Type 0 fonts with `/Identity-H`, so any Ukrainian text renders, and a `/ToUnicode` map makes it selectable, copyable
 * and searchable. Text is not shaped: one code point is one glyph, without kerning or ligatures, so the layout measures
 * exactly what is drawn. Streams are Flate-compressed with the browser's `CompressionStream("deflate")` (zlib, what
 * `/FlateDecode` expects) when the browser has it.
 */

/** One line of a protocol. */
export type TextLine =
    /** A heading: centered, bold, 11 pt, wrapped. */
    | { readonly kind: "title"; readonly text: string }
    /** A paragraph: left, 10 pt, wrapped; a line feed breaks it. */
    | { readonly kind: "text"; readonly text: string; readonly bold?: boolean }
    /** "Label: value", wrapped with the value continuing on the next lines at the left margin. */
    | { readonly kind: "field"; readonly label: string; readonly value: string }
    /** An empty line of body text. */
    | { readonly kind: "blank" };

/** A document of text lines on A4 pages. */
export interface TextDocument {
    /** The title of the PDF (`/Title` of the document information). */
    readonly title: string;
    /** The author (`/Author`). */
    readonly author?: string;
    /** The lines, in order; pages break on their own. */
    readonly lines: readonly TextLine[];
    /** A small (8 pt) line at the bottom of every page, e.g. the version. */
    readonly footer?: string;
}

/** The font files of a document: Manrope regular and bold by default. */
export interface PdfFontFiles {
    /** The regular TrueType font. */
    readonly regular: ArrayBuffer;
    /** The bold TrueType font. */
    readonly bold: ArrayBuffer;
}

/** How a document is written. */
export interface PdfOptions {
    /** Whether streams are Flate-compressed; by default when the browser has `CompressionStream`. */
    readonly compress?: boolean;
    /** The moment of creation (`/CreationDate`); now by default. */
    readonly createdAt?: Date;
}

/** Which of the two fonts a run is set in. */
export type FontKind = "regular" | "bold";

/** The two fonts a layout measures with. */
export interface LayoutFonts {
    /** The regular font. */
    readonly regular: TrueTypeFont;
    /** The bold font. */
    readonly bold: TrueTypeFont;
}

/** A piece of a laid-out line in one font. */
export interface TextRun {
    /** Its font. */
    readonly font: FontKind;
    /** Its text (spaces between words included). */
    readonly text: string;
    /** Where it starts, in points from the left margin. */
    readonly x: number;
    /** Its width in points. */
    readonly width: number;
}

/** One laid-out line. */
export interface PlacedLine {
    /** The font size in points. */
    readonly size: number;
    /** The height the line takes (the size times the leading). */
    readonly height: number;
    /** The distance from the top of the line to its baseline, in points. */
    readonly baseline: number;
    /** Its runs, left to right; none for an empty line. */
    readonly runs: readonly TextRun[];
}

/** The width of an A4 page in points. */
export const pageWidth = 595.28;

/** The height of an A4 page in points. */
export const pageHeight = 841.89;

/** The margins: 20 mm on every side. */
export const margin = 56.69;

/** The width of the text between the margins. */
export const bodyWidth = pageWidth - 2 * margin;

/** The height of the text between the margins. */
export const bodyHeight = pageHeight - 2 * margin;

/** The size of body text. */
const bodySize = 10;

/** The size of a title. */
const titleSize = 11;

/** The size of the footer. */
const footerSize = 8;

/** The line height as a multiple of the font size. */
const leading = 1.25;

/** The baseline of the footer, in points from the bottom of the page (inside the bottom margin). */
const footerBaseline = margin / 2;

/** Room against rounding when a width is compared with the available one. */
const tolerance = 1e-6;

/** The resource names of the fonts in the pages' resources. */
const resourceNames: Readonly<Record<FontKind, string>> = { regular: "F1", bold: "F2" };

/** One piece of text in one font, before wrapping. */
interface Piece {
    /** Its font. */
    readonly font: FontKind;
    /** Its text. */
    readonly text: string;
}

/** A token of a wrapped text: a word (possibly in several fonts), a space between words, or a forced line break. */
type Token =
    | { readonly kind: "word"; readonly pieces: readonly Piece[] }
    | { readonly kind: "space"; readonly font: FontKind }
    | { readonly kind: "break" };

/**
 * Builds the PDF of a document.
 * @param document The document.
 * @param fonts The font files; by default Manrope regular and bold, fetched from the site's assets.
 * @param options How it is written.
 * @returns The bytes of the PDF (in a buffer of their own).
 */
export async function buildTextPdf(
    document: TextDocument,
    fonts?: PdfFontFiles,
    options: PdfOptions = {},
): Promise<Uint8Array<ArrayBuffer>> {
    const layoutFonts =
        fonts === undefined ? await loadFonts() : { regular: TrueTypeFont.parse(fonts.regular), bold: TrueTypeFont.parse(fonts.bold) };
    const compress = (options.compress ?? true) && typeof CompressionStream === "function";
    const pages = paginate(layoutLines(document.lines, layoutFonts));
    const uses: Record<FontKind, GlyphUse> = { regular: new GlyphUse(layoutFonts.regular), bold: new GlyphUse(layoutFonts.bold) };
    const contents = pages.map((page, index) => pageContent(page, index, pages.length, document.footer, layoutFonts, uses));

    const body = new PdfBody(compress);
    const catalog = body.reserve();
    const pagesNumber = body.reserve();
    const info = body.reserve();
    const fontNumbers: Partial<Record<FontKind, number>> = {};
    for (const kind of ["regular", "bold"] as const) {
        if (uses[kind].glyphs.size > 0) {
            fontNumbers[kind] = await writeFont(body, uses[kind]);
        }
    }

    const fontResources = (["regular", "bold"] as const)
        .flatMap((kind) => (fontNumbers[kind] === undefined ? [] : [`/${resourceNames[kind]} ${fontNumbers[kind]} 0 R`]))
        .join(" ");
    const kids: number[] = [];
    for (const content of contents) {
        const page = body.reserve();
        const stream = body.reserve();
        kids.push(page);
        body.dictionary(
            page,
            `<< /Type /Page /Parent ${pagesNumber} 0 R /Resources << /Font << ${fontResources} >> >> /Contents ${stream} 0 R >>`,
        );
        await body.stream(stream, "", latin1(content));
    }

    body.dictionary(catalog, `<< /Type /Catalog /Pages ${pagesNumber} 0 R /ViewerPreferences << /DisplayDocTitle true >> >>`);
    body.dictionary(
        pagesNumber,
        `<< /Type /Pages /Kids [${kids.map((kid) => `${kid} 0 R`).join(" ")}] /Count ${kids.length} /MediaBox [0 0 ${num(pageWidth)} ${num(pageHeight)}] >>`,
    );
    const author = document.author === undefined ? "" : ` /Author ${textString(document.author)}`;
    body.dictionary(
        info,
        `<< /Title ${textString(document.title)}${author} /Producer ${textString("ODC")} /CreationDate (${pdfDate(options.createdAt ?? new Date())}) >>`,
    );

    const id = hex(crypto.getRandomValues(new Uint8Array(16)));
    return body.bytes(`/Root ${catalog} 0 R /Info ${info} 0 R /ID [<${id}> <${id}>]`);
}

/**
 * Lays out the lines of a document in a column: wraps every line by the measured width of its words, breaking a word
 * that does not fit on a line of its own by characters, and centers the lines of a title.
 * @param lines The lines.
 * @param fonts The fonts to measure with.
 * @param width The width of the column, in points.
 * @returns The laid-out lines, top to bottom.
 */
export function layoutLines(lines: readonly TextLine[], fonts: LayoutFonts, width = bodyWidth): PlacedLine[] {
    return lines.flatMap((line): PlacedLine[] => {
        switch (line.kind) {
            case "title":
                return wrap([{ font: "bold", text: line.text }], titleSize, fonts, width).map((runs) =>
                    placed(titleSize, fonts, centered(runs, width)),
                );
            case "text":
                return wrap([{ font: line.bold === true ? "bold" : "regular", text: line.text }], bodySize, fonts, width).map((runs) =>
                    placed(bodySize, fonts, runs),
                );
            case "field":
                return wrap(
                    [
                        { font: "regular", text: `${line.label}:` },
                        { font: "regular", text: ` ${line.value}` },
                    ],
                    bodySize,
                    fonts,
                    width,
                ).map((runs) => placed(bodySize, fonts, runs));
            case "blank":
                return [placed(bodySize, fonts, [])];
        }
    });
}

/**
 * Breaks laid-out lines into pages: a line that does not fit starts a new page, and empty lines at the top of a
 * continued page are dropped.
 * @param lines The lines.
 * @param height The height of the text on a page, in points.
 * @returns The lines of every page (at least one page).
 */
export function paginate(lines: readonly PlacedLine[], height = bodyHeight): PlacedLine[][] {
    let current: PlacedLine[] = [];
    const pages = [current];
    let used = 0;
    for (const line of lines) {
        if (current.length > 0 && used + line.height > height + tolerance) {
            current = [];
            pages.push(current);
            used = 0;
        }

        if (current.length === 0 && pages.length > 1 && line.runs.length === 0) {
            continue;
        }

        current.push(line);
        used += line.height;
    }

    return pages;
}

/**
 * A laid-out line of runs.
 * @param size The font size.
 * @param fonts The fonts (the regular one's ascent and descent place the baseline).
 * @param runs The runs.
 * @returns The line.
 */
function placed(size: number, fonts: LayoutFonts, runs: readonly TextRun[]): PlacedLine {
    const height = size * leading;
    const { ascent, descent, unitsPerEm } = fonts.regular;
    const box = ((ascent - descent) * size) / unitsPerEm;
    return { size, height, baseline: (height - box) / 2 + (ascent * size) / unitsPerEm, runs };
}

/**
 * Moves the runs of a line to the middle of the column.
 * @param runs The runs, from the left edge.
 * @param width The width of the column.
 * @returns The runs, centered.
 */
function centered(runs: readonly TextRun[], width: number): TextRun[] {
    const last = runs.at(-1);
    const used = last === undefined ? 0 : last.x + last.width;
    const shift = Math.max(0, (width - used) / 2);
    return runs.map((run) => ({ ...run, x: run.x + shift }));
}

/**
 * Wraps text in one or more fonts to a width: words go on a line while they fit, a word too long for a line of its own
 * is broken by characters, a line feed starts a new line, and runs of spaces count as one.
 * @param pieces The text, piece by piece in its font.
 * @param size The font size.
 * @param fonts The fonts.
 * @param width The width available.
 * @returns The runs of every line.
 */
function wrap(pieces: readonly Piece[], size: number, fonts: LayoutFonts, width: number): TextRun[][] {
    const measure = (piece: Piece) => fonts[piece.font].widthOf(piece.text, size);
    const lines: Piece[][] = [];
    let line: Piece[] = [];
    let used = 0;
    let space: FontKind | null = null;
    const flush = () => {
        lines.push(line);
        line = [];
        used = 0;
    };

    for (const token of tokens(pieces)) {
        if (token.kind === "break") {
            flush();
            space = null;
            continue;
        }

        if (token.kind === "space") {
            space = line.length > 0 ? token.font : null;
            continue;
        }

        const wordWidth = token.pieces.reduce((sum, piece) => sum + measure(piece), 0);
        const gap = space === null ? null : { font: space, text: " " };
        const gapWidth = gap === null ? 0 : measure(gap);
        space = null;
        if (line.length > 0 && gap !== null && used + gapWidth + wordWidth <= width + tolerance) {
            line.push(gap);
            line = line.concat(token.pieces);
            used += gapWidth + wordWidth;
            continue;
        }

        if (line.length > 0) {
            flush();
        }

        if (wordWidth <= width + tolerance) {
            line = line.concat(token.pieces);
            used = wordWidth;
            continue;
        }

        // A word wider than the line: as many characters per line as fit (at least one).
        for (const piece of token.pieces) {
            for (const character of piece.text) {
                const characterWidth = measure({ font: piece.font, text: character });
                if (line.length > 0 && used + characterWidth > width + tolerance) {
                    flush();
                }

                line.push({ font: piece.font, text: character });
                used += characterWidth;
            }
        }
    }

    if (line.length > 0 || lines.length === 0) {
        flush();
    }

    return lines.map((pieces) => runsOf(pieces, size, fonts));
}

/**
 * Splits text into words, spaces and line breaks; a word may span pieces of several fonts.
 * @param pieces The text, piece by piece.
 * @returns The tokens.
 */
function tokens(pieces: readonly Piece[]): Token[] {
    const result: Token[] = [];
    let word: Piece[] = [];
    const endWord = () => {
        if (word.length > 0) {
            result.push({ kind: "word", pieces: word });
            word = [];
        }
    };

    for (const piece of pieces) {
        for (const part of cleanText(piece.text).split(/( +|\n)/)) {
            if (part === "") {
                continue;
            }

            if (part === "\n") {
                endWord();
                result.push({ kind: "break" });
            } else if (part.startsWith(" ")) {
                endWord();
                result.push({ kind: "space", font: piece.font });
            } else {
                word.push({ font: piece.font, text: part });
            }
        }
    }

    endWord();
    return result;
}

/**
 * Joins the pieces of a line into runs, one per stretch of the same font, placed one after another.
 * @param pieces The pieces of the line.
 * @param size The font size.
 * @param fonts The fonts.
 * @returns The runs.
 */
function runsOf(pieces: readonly Piece[], size: number, fonts: LayoutFonts): TextRun[] {
    const joined: Piece[] = [];
    for (const piece of pieces) {
        const last = joined.at(-1);
        if (last !== undefined && last.font === piece.font) {
            joined[joined.length - 1] = { font: last.font, text: last.text + piece.text };
        } else {
            joined.push(piece);
        }
    }

    let x = 0;
    return joined.map((piece) => {
        const width = fonts[piece.font].widthOf(piece.text, size);
        const run = { font: piece.font, text: piece.text, x, width };
        x += width;
        return run;
    });
}

/**
 * Normalizes text for drawing without shaping: composed characters (NFC), every line break as a line feed, tabs and
 * other breaking spaces as a space, control and invisible formatting characters dropped, a lone surrogate replaced.
 * No-break spaces stay (they do not break a line).
 * @param text The text.
 * @returns The normalized text.
 */
function cleanText(text: string): string {
    let result = "";
    for (const character of text.normalize("NFC").replace(/\r\n/g, "\n")) {
        const code = character.codePointAt(0) ?? 0;
        if (code === 0x0a || code === 0x0d || code === 0x85 || code === 0x2028 || code === 0x2029) {
            result += "\n";
        } else if (
            code === 0x09 ||
            code === 0x0b ||
            code === 0x0c ||
            code === 0x1680 ||
            (code >= 0x2000 && code <= 0x200a && code !== 0x2007) ||
            code === 0x205f ||
            code === 0x3000
        ) {
            result += " ";
        } else if (code < 0x20 || (code >= 0x7f && code < 0xa0) || code === 0xad || code === 0x200b || code === 0x2060 || code === 0xfeff) {
            continue;
        } else if (code >= 0xd800 && code <= 0xdfff) {
            result += "�";
        } else {
            result += character;
        }
    }

    return result;
}

/**
 * Cuts a single-line text to a width, ending it with an ellipsis when it was cut.
 * @param font The font.
 * @param text The text.
 * @param size The font size.
 * @param width The width available.
 * @returns The text that fits.
 */
function fitted(font: TrueTypeFont, text: string, size: number, width: number): string {
    if (font.widthOf(text, size) <= width + tolerance) {
        return text;
    }

    const characters = Array.from(text);
    while (characters.length > 0 && font.widthOf(`${characters.join("")}…`, size) > width + tolerance) {
        characters.pop();
    }

    return characters.length === 0 ? "" : `${characters.join("").trimEnd()}…`;
}

/**
 * Writes the content stream of a page: its lines, then the footer and, when there are several pages, its number.
 * @param lines The lines of the page.
 * @param index The page's index.
 * @param count The number of pages.
 * @param footer The footer text.
 * @param fonts The fonts.
 * @param uses The glyphs used so far in each font (the page's are added).
 * @returns The content stream's operators.
 */
function pageContent(
    lines: readonly PlacedLine[],
    index: number,
    count: number,
    footer: string | undefined,
    fonts: LayoutFonts,
    uses: Record<FontKind, GlyphUse>,
): string {
    const operators: string[] = ["BT", "0 g"];
    let state = "";
    const show = (font: FontKind, size: number, x: number, y: number, text: string) => {
        const glyphs = uses[font].encode(text);
        if (glyphs === "") {
            return;
        }

        const next = `/${resourceNames[font]} ${num(size)} Tf`;
        if (next !== state) {
            operators.push(next);
            state = next;
        }

        operators.push(`1 0 0 1 ${num(x)} ${num(y)} Tm`, `<${glyphs}> Tj`);
    };

    let top = 0;
    for (const line of lines) {
        const y = pageHeight - margin - top - line.baseline;
        for (const run of line.runs) {
            show(run.font, line.size, margin + run.x, y, run.text);
        }

        top += line.height;
    }

    const number = count > 1 ? `${index + 1} / ${count}` : "";
    const numberWidth = number === "" ? 0 : fonts.regular.widthOf(number, footerSize);
    if (footer !== undefined) {
        const room = bodyWidth - (number === "" ? 0 : numberWidth + 2 * footerSize);
        const text = fitted(fonts.regular, cleanText(footer).replace(/\n/g, " ").trim(), footerSize, room);
        show("regular", footerSize, margin, footerBaseline, text);
    }

    if (number !== "") {
        show("regular", footerSize, pageWidth - margin - numberWidth, footerBaseline, number);
    }

    operators.push("ET");
    return `${operators.join("\n")}\n`;
}

/**
 * The glyphs of one font a document uses, with the text each stands for (for `/W` and `/ToUnicode`).
 */
class GlyphUse {
    /** The text of every glyph used, by glyph id. */
    readonly glyphs = new Map<number, string>();

    /**
     * Creates the record.
     * @param font The font.
     */
    constructor(readonly font: TrueTypeFont) {}

    /**
     * Encodes text as glyph ids for an `Identity-H` font, recording the glyphs.
     * @param text The text.
     * @returns The glyph ids as hexadecimal, four digits each.
     */
    encode(text: string): string {
        let result = "";
        for (const character of text) {
            const glyph = this.font.glyphOf(character.codePointAt(0) ?? 0);
            if (!this.glyphs.has(glyph)) {
                this.glyphs.set(glyph, glyph === 0 ? "�" : character);
            }

            result += glyph.toString(16).toUpperCase().padStart(4, "0");
        }

        return result;
    }
}

/**
 * Writes an embedded font: the Type 0 font, its CIDFontType2 descendant with the widths of the glyphs used, the font
 * descriptor, the whole TrueType file and the `/ToUnicode` map.
 * @param body The objects of the document.
 * @param use The font and the glyphs used.
 * @returns The number of the Type 0 font.
 */
async function writeFont(body: PdfBody, use: GlyphUse): Promise<number> {
    const { font } = use;
    const scale = 1000 / font.unitsPerEm;
    const name = `/${font.postScriptName}`;
    const type0 = body.reserve();
    const descendant = body.reserve();
    const descriptor = body.reserve();
    const file = body.reserve();
    const toUnicode = body.reserve();
    const glyphs = [...use.glyphs.keys()].sort((a, b) => a - b);

    body.dictionary(
        type0,
        `<< /Type /Font /Subtype /Type0 /BaseFont ${name} /Encoding /Identity-H /DescendantFonts [${descendant} 0 R] /ToUnicode ${toUnicode} 0 R >>`,
    );
    body.dictionary(
        descendant,
        `<< /Type /Font /Subtype /CIDFontType2 /BaseFont ${name} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor ${descriptor} 0 R /DW 1000 /W ${widthsOf(use, glyphs, scale)} /CIDToGIDMap /Identity >>`,
    );

    // Symbolic: the glyphs are reached by identifier, and the font holds more than the standard Latin set.
    const flags = 4 | (font.fixedPitch ? 1 : 0) | (font.italicAngle !== 0 ? 64 : 0);
    const bbox = font.bbox.map((value) => num(value * scale)).join(" ");
    body.dictionary(
        descriptor,
        `<< /Type /FontDescriptor /FontName ${name} /Flags ${flags} /FontBBox [${bbox}] /ItalicAngle ${num(font.italicAngle)} /Ascent ${num(font.ascent * scale)} /Descent ${num(font.descent * scale)} /CapHeight ${num(font.capHeight * scale)} /StemV ${font.weight >= 600 ? 140 : 80} /FontFile2 ${file} 0 R >>`,
    );
    await body.stream(file, `/Length1 ${font.bytes.length}`, font.bytes);
    await body.stream(toUnicode, "", latin1(toUnicodeMap(use, glyphs)));
    return type0;
}

/**
 * The `/W` array of the glyphs used: consecutive identifiers share one list of widths.
 * @param use The font and the glyphs used.
 * @param glyphs The glyph ids, ascending.
 * @param scale Font units to thousandths of an em.
 * @returns The array.
 */
function widthsOf(use: GlyphUse, glyphs: readonly number[], scale: number): string {
    const groups: string[] = [];
    let first = -1;
    let previous = -2;
    let widths: string[] = [];
    const close = () => {
        if (widths.length > 0) {
            groups.push(`${first} [${widths.join(" ")}]`);
        }
    };

    for (const glyph of glyphs) {
        if (glyph !== previous + 1) {
            close();
            first = glyph;
            widths = [];
        }

        widths.push(num(use.font.advanceOf(glyph) * scale));
        previous = glyph;
    }

    close();
    return `[${groups.join(" ")}]`;
}

/**
 * The `/ToUnicode` CMap: every glyph used back to the text it stands for (UTF-16BE, surrogate pairs for characters
 * beyond the BMP), at most 100 entries per block.
 * @param use The font and the glyphs used.
 * @param glyphs The glyph ids, ascending.
 * @returns The CMap program.
 */
function toUnicodeMap(use: GlyphUse, glyphs: readonly number[]): string {
    const blocks: string[] = [];
    for (let i = 0; i < glyphs.length; i += 100) {
        const entries = glyphs.slice(i, i + 100).map((glyph) => {
            const text = use.glyphs.get(glyph) ?? "�";
            return `<${glyph.toString(16).toUpperCase().padStart(4, "0")}> <${utf16Hex(text)}>`;
        });
        blocks.push(`${entries.length} beginbfchar\n${entries.join("\n")}\nendbfchar`);
    }

    return [
        "/CIDInit /ProcSet findresource begin",
        "12 dict begin",
        "begincmap",
        "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def",
        "/CMapName /Adobe-Identity-UCS def",
        "/CMapType 2 def",
        "1 begincodespacerange",
        "<0000> <FFFF>",
        "endcodespacerange",
        ...blocks,
        "endcmap",
        "CMapName currentdict /CMap defineresource pop",
        "end",
        "end",
        "",
    ].join("\n");
}

/**
 * The objects of a PDF, numbered from 1, and the file they make: header, objects in order, cross-reference table and
 * trailer, with byte-exact offsets.
 */
class PdfBody {
    /** The bytes of every object, by number minus one (undefined while reserved). */
    private readonly objects: (Uint8Array<ArrayBuffer> | undefined)[] = [];

    /**
     * Creates the body.
     * @param compress Whether streams are Flate-compressed.
     */
    constructor(private readonly compress: boolean) {}

    /**
     * Reserves the next object number.
     * @returns The number.
     */
    reserve(): number {
        this.objects.push(undefined);
        return this.objects.length;
    }

    /**
     * Writes an object that is a dictionary (or any other value).
     * @param number The object's number.
     * @param value The value, in PDF syntax (ASCII).
     */
    dictionary(number: number, value: string): void {
        this.objects[number - 1] = latin1(`${number} 0 obj\n${value}\nendobj\n`);
    }

    /**
     * Writes a stream object, compressed when the body compresses.
     * @param number The object's number.
     * @param entries More entries of its dictionary (without `/Length` and `/Filter`).
     * @param data The stream's data.
     */
    async stream(number: number, entries: string, data: Uint8Array<ArrayBuffer>): Promise<void> {
        const content = this.compress ? await deflate(data) : data;
        const filter = this.compress ? " /Filter /FlateDecode" : "";
        const extra = entries === "" ? "" : ` ${entries}`;
        this.objects[number - 1] = concat([
            latin1(`${number} 0 obj\n<< /Length ${content.length}${filter}${extra} >>\nstream\n`),
            content,
            latin1("\nendstream\nendobj\n"),
        ]);
    }

    /**
     * The whole file.
     * @param trailer The entries of the trailer besides `/Size`.
     * @returns The bytes.
     */
    bytes(trailer: string): Uint8Array<ArrayBuffer> {
        // The header, and a comment of bytes above 127 that marks the file as binary.
        const parts: Uint8Array<ArrayBuffer>[] = [latin1("%PDF-1.7\n"), new Uint8Array([0x25, 0xe2, 0xe3, 0xcf, 0xd3, 0x0a])];
        let offset = parts.reduce((sum, part) => sum + part.length, 0);
        const offsets: number[] = [];
        this.objects.forEach((object, index) => {
            if (object === undefined) {
                throw new Error(`The PDF object ${index + 1} was reserved but never written.`);
            }

            offsets.push(offset);
            parts.push(object);
            offset += object.length;
        });

        const size = this.objects.length + 1;
        const entries = offsets.map((at) => `${String(at).padStart(10, "0")} 00000 n \n`).join("");
        parts.push(
            latin1(
                `xref\n0 ${size}\n0000000000 65535 f \n${entries}trailer\n<< /Size ${size} ${trailer} >>\nstartxref\n${offset}\n%%EOF\n`,
            ),
        );
        return concat(parts);
    }
}

/**
 * Compresses data in the zlib format (`CompressionStream("deflate")`, RFC 1950), which `/FlateDecode` reads.
 * @param data The data.
 * @returns The compressed data.
 */
async function deflate(data: Uint8Array<ArrayBuffer>): Promise<Uint8Array<ArrayBuffer>> {
    const compression = new CompressionStream("deflate");
    const writer = compression.writable.getWriter();
    // Written while the output is read: the stream holds back the write until its output is taken.
    const writing = writer.write(data).then(() => writer.close());
    void writing.catch(() => undefined);
    const reader = compression.readable.getReader();
    const chunks: Uint8Array[] = [];
    for (;;) {
        const chunk = await reader.read();
        if (chunk.done) {
            break;
        }

        chunks.push(chunk.value);
    }

    await writing;
    return concat(chunks);
}

/**
 * Joins byte arrays into a buffer of their own.
 * @param parts The arrays.
 * @returns The joined bytes.
 */
function concat(parts: readonly Uint8Array[]): Uint8Array<ArrayBuffer> {
    const result = new Uint8Array(parts.reduce((sum, part) => sum + part.length, 0));
    let at = 0;
    for (const part of parts) {
        result.set(part, at);
        at += part.length;
    }

    return result;
}

/**
 * The bytes of PDF syntax (one byte per character).
 * @param text The text; every character below 256.
 * @returns The bytes.
 */
function latin1(text: string): Uint8Array<ArrayBuffer> {
    const bytes = new Uint8Array(text.length);
    for (let i = 0; i < text.length; i++) {
        const code = text.charCodeAt(i);
        if (code > 0xff) {
            throw new Error("PDF syntax holds only single-byte characters.");
        }

        bytes[i] = code;
    }

    return bytes;
}

/**
 * A text string of the document information: UTF-16BE with its byte order mark, as a hexadecimal string.
 * @param text The text.
 * @returns The string in PDF syntax.
 */
function textString(text: string): string {
    return `<FEFF${utf16Hex(text)}>`;
}

/**
 * The UTF-16BE code units of a text in hexadecimal (a character beyond the BMP as its surrogate pair).
 * @param text The text.
 * @returns Four hexadecimal digits per code unit.
 */
function utf16Hex(text: string): string {
    let result = "";
    for (let i = 0; i < text.length; i++) {
        result += text.charCodeAt(i).toString(16).toUpperCase().padStart(4, "0");
    }

    return result;
}

/**
 * Bytes in hexadecimal.
 * @param bytes The bytes.
 * @returns Two hexadecimal digits per byte.
 */
function hex(bytes: Uint8Array): string {
    return Array.from(bytes, (byte) => byte.toString(16).toUpperCase().padStart(2, "0")).join("");
}

/**
 * A number in PDF syntax: at most three decimals, no exponent, no trailing zeros.
 * @param value The number.
 * @returns Its text.
 */
function num(value: number): string {
    const text = value.toFixed(3).replace(/0+$/, "").replace(/\.$/, "");
    return text === "-0" ? "0" : text;
}

/**
 * A moment as a PDF date in UTC (`D:YYYYMMDDHHmmSSZ`).
 * @param moment The moment.
 * @returns The date.
 */
function pdfDate(moment: Date): string {
    const two = (value: number) => String(value).padStart(2, "0");
    return (
        `D:${String(moment.getUTCFullYear()).padStart(4, "0")}${two(moment.getUTCMonth() + 1)}${two(moment.getUTCDate())}` +
        `${two(moment.getUTCHours())}${two(moment.getUTCMinutes())}${two(moment.getUTCSeconds())}Z`
    );
}

/** The fonts fetched from the site, once per page load (a failed load is tried again next time). */
let fontLoad: Promise<LayoutFonts> | null = null;

/**
 * Fetches and parses Manrope regular and bold from the site's assets.
 * @returns The fonts.
 */
function loadFonts(): Promise<LayoutFonts> {
    if (fontLoad === null) {
        const load = Promise.all([fetchFont(regularUrl), fetchFont(boldUrl)]).then(([regular, bold]) => ({ regular, bold }));
        fontLoad = load;
        void load.catch(() => {
            if (fontLoad === load) {
                fontLoad = null;
            }
        });
    }

    return fontLoad;
}

/**
 * Fetches and parses one font file of the site.
 * @param url Its address (same origin).
 * @returns The font.
 */
async function fetchFont(url: string): Promise<TrueTypeFont> {
    const response = await fetch(url, { credentials: "same-origin" });
    if (!response.ok) {
        throw new Error(`The font ${url} could not be loaded (${response.status}).`);
    }

    return TrueTypeFont.parse(await response.arrayBuffer());
}
