import { deflateSync } from "node:zlib";
import { expect } from "vitest";

/**
 * Writes signed PDFs for the tests of the PDF reading (`shared/signing/pdfSignatures.ts`) and of the signed version a
 * signature is added to (`previousVersion.ts`). A PDF is kept as text whose characters are its bytes (Latin-1), so
 * offsets in the text are offsets in the file.
 */

/**
 * The bytes of a text whose characters are bytes.
 * @param text The text.
 * @returns The bytes.
 */
export function bytes(text: string): Uint8Array<ArrayBuffer> {
    return Uint8Array.from(text, (c) => c.charCodeAt(0));
}

/**
 * The text of bytes, a character per byte.
 * @param data The bytes.
 * @returns The text.
 */
export function textOf(data: Uint8Array): string {
    let text = "";
    for (const byte of data) {
        text += String.fromCharCode(byte);
    }

    return text;
}

/**
 * Compresses data with Flate (zlib), as PDF streams are.
 * @param data The data, a character per byte.
 * @returns The compressed data, a character per byte.
 */
export function flate(data: string): string {
    return textOf(deflateSync(bytes(data)));
}

/**
 * Writes data as Flate without compressing it (one stored block of RFC 1951), so its bytes never depend on the version
 * of zlib.
 * @param data The data, a character per byte (at most 65535).
 * @returns The Flate data, a character per byte.
 */
export function storedFlate(data: string): string {
    let [a, b] = [1, 0];
    for (const byte of bytes(data)) {
        a = (a + byte) % 65521;
        b = (b + a) % 65521;
    }

    const { length } = data;
    const header = [0x78, 0x01, 0x01, length & 255, length >> 8, ~length & 255, (~length >> 8) & 255];
    return String.fromCharCode(...header) + data + String.fromCharCode(b >> 8, b & 255, a >> 8, a & 255);
}

/** The byte range of a signature before its numbers are known (the same width as the numbers written later). */
export const placeholder = "[0 AAAAAAAAAA BBBBBBBBBB CCCCCCCCCC]";

/** A /Contents hex string (the signature value). */
export const signatureValue = "<3082ABCDEF0123456789>";

/** The entry of a page or a form that gives its text the standard font Helvetica as /F1, so a viewer draws it. */
export const helvetica = " /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>";

/** The signing time the signature dictionaries claim. */
export const claimedTime = "D:20261208120000+02'00'";

/**
 * A number padded to ten digits (byte ranges, cross-reference offsets).
 * @param value The number.
 * @returns The digits.
 */
export const pad = (value: number) => String(value).padStart(10, "0");

/**
 * Writes the numbers of the last placeholder range of a text: from 0 to the start of the /Contents string after it,
 * then from its end to the end of the text (a signature made right after the update was written).
 * @param text The text with the placeholder.
 * @param start The first number of the range (0 for a real signature).
 * @returns The text with the range.
 */
export function sealed(text: string, start = 0): string {
    const at = text.lastIndexOf(placeholder);
    const contents = text.indexOf("/Contents ", at) + "/Contents ".length;
    const gapEnd = text.indexOf(text[contents] === "<" ? ">" : ")", contents) + 1;
    const range = `[${start} ${pad(contents)} ${pad(gapEnd)} ${pad(text.length - gapEnd)}]`;
    expect(range).toHaveLength(placeholder.length);
    return text.slice(0, at) + range + text.slice(at + placeholder.length);
}

/**
 * The offsets of the objects whose header starts a line in a part of the text.
 * @param objects The part.
 * @param at Where the part starts in the file.
 * @returns The offsets by object number.
 */
export function offsetsOf(objects: string, at: number): Map<number, number> {
    const offsets = new Map<number, number>();
    for (const match of objects.matchAll(/(^|\n)(\d+) 0 obj\b/g)) {
        offsets.set(Number(match[2]), at + match.index + (match[1]?.length ?? 0));
    }

    return offsets;
}

/** An entry of a cross-reference stream: type, value (offset or object stream), extra (generation or index). */
export type StreamEntry = readonly [number, number, number];

/** What a revision written with {@link PdfBuilder.revise} may vary. */
export interface RevisionOptions {
    /** The entries of its cross-reference table (by default every object header that starts a line, where it is). */
    readonly entries?: ReadonlyMap<number, number>;
    /** More entries of the trailer. */
    readonly trailer?: string;
    /** Free entries of its cross-reference table: the generation of each number (review R3-X01). */
    readonly free?: ReadonlyMap<number, number>;
    /** The generation of entries in use other than 0, by number (review R6-Y02). */
    readonly generations?: ReadonlyMap<number, number>;
    /**
     * The trailer's /Size entry as written (`""` leaves it out), in place of the one {@link PdfBuilder.sizeFor}
     * computes (review R6-Y03).
     */
    readonly size?: string;
    /** The whole cross-reference table as written, from `xref` to before `trailer`, given where the objects start. */
    readonly table?: (start: number) => string;
}

/** What an update whose catalog stands in an object stream may vary (review R6-Z01). */
export interface StoredCatalogOptions {
    /** The generation of the object stream, in its header and its entry. */
    readonly generation?: number;
    /** The object stream's number (the next free one by default), given where the update starts. */
    readonly container?: (start: number) => number;
    /** More entries of the object stream's dictionary. */
    readonly entries?: string;
    /** Writes the object stream's data (as they are by default), as its `entries` say (review R6-A03). */
    readonly encode?: (data: string) => string;
    /** More objects the object stream holds and no entry names, each a number and its text (review R6-A01). */
    readonly more?: readonly (readonly [number, string])[];
    /** The certificate's bytes. */
    readonly certificate?: string;
}

/** What a signature or a time-stamp update may vary. */
export interface SignatureOptions {
    /** The entries that say what the dictionary is (a signature by default). */
    readonly kind?: string;
    /** The widget's rectangle and flags (invisible by default). */
    readonly widget?: string;
    /** The first number of the range. */
    readonly start?: number;
    /** The bytes the range leaves out. */
    readonly gap?: string;
    /** More objects written in the update. */
    readonly extra?: string;
}

/**
 * Writes signed PDFs as a viewer reads them: a document, then incremental updates of signers (a signature dictionary,
 * an invisible widget, the form and the page's annotations), of B-LT validation data (a document security store, the
 * catalog with its /DSS) and of B-LTA document time-stamps, each with a cross-reference section that lists its objects
 * where they stand, a trailer whose /Prev names the section before and `startxref`.
 */
export class PdfBuilder {
    /** The text written so far. */
    text = "%PDF-1.7\n";
    /** The number of objects (the trailer's /Size). */
    size = 6;
    /** More entries of the page, which a signer writes again with its annotations. */
    pageEntries = "";
    /** The number of the form, once a signer added it. */
    form: number | null = null;
    /** The number of the document security store, once written. */
    store: number | null = null;
    /** The signature fields (and widgets) so far. */
    fields: number[] = [];
    /** The offset of the newest cross-reference section, or null before the first one. */
    xref: number | null = null;
    /** Where the newest signer's update starts: the length of the version it signs (a time-stamp is no signer). */
    signedFrom = 0;
    /**
     * The /Info entry the next trailers carry (the document's information, object 5, by default; "" for none). The IIT
     * library names a number nobody wrote when the document it signs has no information.
     */
    information = " /Info 5 0 R";
    /** The highest /Size written so far: a later trailer never names a smaller one (review R6-Y03). */
    private written = 0;

    /**
     * Writes the document: a catalog, a page tree with one page and its content, the information.
     * @param content The page's content.
     * @param catalogEntries More entries of the catalog.
     * @param pageEntries More entries of the page.
     */
    constructor(
        content = "BT (order) Tj ET",
        readonly catalogEntries = "",
        pageEntries = "",
    ) {
        this.pageEntries = pageEntries;
        if (content === "") {
            // A document another helper writes.
            return;
        }

        this.revise(
            `1 0 obj\n<< /Type /Catalog /Pages 2 0 R${catalogEntries} >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n` +
                `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${pageEntries} /Contents 4 0 R >>\nendobj\n` +
                `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n`,
        );
    }

    /** The document as it was registered (before any signature). */
    get document(): string {
        return this.text.slice(0, this.text.indexOf("%%EOF") + 6);
    }

    /** The PDF. */
    get bytes(): Uint8Array<ArrayBuffer> {
        return bytes(this.text);
    }

    /**
     * The catalog written again with its form and store.
     * @returns The object.
     */
    catalog(): string {
        const form = this.form === null ? "" : ` /AcroForm ${this.form} 0 R`;
        const store = this.store === null ? "" : ` /DSS ${this.store} 0 R`;
        return `1 0 obj\n<< /Type /Catalog /Pages 2 0 R${this.catalogEntries}${form}${store} >>\nendobj\n`;
    }

    /**
     * The /Size of a new revision as a writer computes it (ISO 32000-2 §7.5.5; the server's `PdfFixture`): one more
     * than the highest number the file defines or lists, never below {@link PdfBuilder.size} or an earlier trailer's
     * (review R6-Y03: a reader ignores an object at or beyond the newest /Size, so the checks refuse a smaller one).
     * @param objects The objects of the revision.
     * @param numbers The numbers its cross-reference lists.
     * @returns The size.
     */
    sizeFor(objects: string, numbers: Iterable<number>): number {
        let size = Math.max(this.size, this.written);
        for (const match of objects.matchAll(/(^|\n)(\d+) \d+ obj\b/g)) {
            size = Math.max(size, Number(match[2]) + 1);
        }

        for (const number of numbers) {
            size = Math.max(size, number + 1);
        }

        this.written = size;
        return size;
    }

    /**
     * Writes a revision: its objects, a cross-reference table, the trailer and `startxref`.
     * @param objects The objects.
     * @param options What to vary.
     * @returns The builder.
     */
    revise(objects: string, options: RevisionOptions = {}): this {
        const start = this.text.length;
        const xref = start + objects.length;
        const entries = options.entries ?? offsetsOf(objects, start);
        let table = this.xref === null ? "xref\n0 1\n0000000000 65535 f \n" : "xref\n";
        for (const [number, offset] of [...entries].sort((a, b) => a[0] - b[0])) {
            table += `${number} 1\n${pad(offset)} ${String(options.generations?.get(number) ?? 0).padStart(5, "0")} n \n`;
        }

        for (const [number, generation] of options.free ?? []) {
            table += `${number} 1\n0000000000 ${String(generation).padStart(5, "0")} f \n`;
        }

        table = options.table?.(start) ?? table;
        const previous = this.xref === null ? "" : ` /Prev ${this.xref}`;
        const computed = `/Size ${this.sizeFor(objects, [...entries.keys(), ...(options.free?.keys() ?? [])])}`;
        const size = options.size ?? computed;
        this.text += `${objects}${table}trailer\n<< ${size} /Root 1 0 R${this.information}${previous}${options.trailer ?? ""} >>\nstartxref\n${xref}\n%%EOF\n`;
        this.xref = xref;
        return this;
    }

    /**
     * Writes a cross-reference stream (/W [1 4 2], Flate) listing the given entries and itself.
     * @param number Its object number.
     * @param at Where it is written.
     * @param entries The entries by object number.
     * @param options Whether to write the rows with the PNG Up predictor, or without compression, more entries of its
     * dictionary, and the objects of its revision (for its /Size).
     * @returns The object.
     */
    xrefStream(
        number: number,
        at: number,
        entries: ReadonlyMap<number, StreamEntry>,
        options: { predictor?: boolean; plain?: boolean; trailer?: string; objects?: string } = {},
    ): string {
        const all = new Map(entries).set(number, [1, at, 0]);
        if (this.xref === null) {
            all.set(0, [0, 0, 65535]);
        }

        const sorted = [...all].sort((a, b) => a[0] - b[0]);
        let rows = "";
        let previous = [0, 0, 0, 0, 0, 0, 0];
        for (const [, [type, value, extra]] of sorted) {
            const row = [
                type,
                (value >>> 24) & 255,
                (value >>> 16) & 255,
                (value >>> 8) & 255,
                value & 255,
                (extra >>> 8) & 255,
                extra & 255,
            ];
            rows += options.predictor
                ? String.fromCharCode(2, ...row.map((b, i) => (b - (previous[i] ?? 0) + 256) & 255))
                : String.fromCharCode(...row);
            previous = row;
        }

        const data = options.plain ? rows : flate(rows);
        const index = sorted.map(([n]) => `${n} 1`).join(" ");
        const parameters = options.predictor ? " /DecodeParms << /Predictor 12 /Columns 7 >>" : "";
        const prev = this.xref === null ? "" : ` /Prev ${this.xref}`;
        return (
            `${number} 0 obj\n<< /Type /XRef /Size ${this.sizeFor(options.objects ?? "", all.keys())} /Index [${index}] /W [1 4 2] /Root 1 0 R${this.information}${prev}${options.trailer ?? ""}` +
            `${options.plain ? "" : ` /Filter /FlateDecode${parameters}`} /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n`
        );
    }

    /**
     * Writes a revision whose cross-reference is a stream: its objects, the stream and `startxref`.
     * @param objects The objects.
     * @param entries The entries (by default every object header that starts a line, in the file).
     * @param options Whether to use the PNG predictor, or no compression.
     * @returns The builder.
     */
    reviseWithStream(
        objects: string,
        entries?: ReadonlyMap<number, StreamEntry>,
        options: { predictor?: boolean; plain?: boolean } = {},
    ): this {
        const start = this.text.length;
        const at = start + objects.length;
        const listed = entries ?? new Map([...offsetsOf(objects, start)].map(([n, offset]) => [n, [1, offset, 0] as const]));
        const number = this.size++;
        this.text += `${objects}${this.xrefStream(number, at, listed, { ...options, objects })}startxref\n${at}\n%%EOF\n`;
        this.xref = at;
        return this;
    }

    /**
     * Adds a signer's (or a time-stamp's) update, signed right after it was written.
     * @param options What to vary.
     * @returns The builder.
     */
    sign(options: SignatureOptions = {}): this {
        const kind = options.kind ?? "/Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached";
        if (!kind.includes("/ETSI.RFC3161")) {
            this.signedFrom = this.text.length;
        }

        const n = this.size;
        let update =
            `${n} 0 obj\n<< ${kind} /ByteRange ${placeholder} /Contents ${options.gap ?? signatureValue} /M (${claimedTime}) >>\nendobj\n` +
            `${n + 1} 0 obj\n<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature${n}) /V ${n} 0 R ${options.widget ?? "/Rect [0 0 0 0] /F 132"} /P 3 0 R >>\nendobj\n`;
        this.fields.push(n + 1);
        this.size = n + 2;
        const fields = `[${this.fields.map((f) => `${f} 0 R`).join(" ")}]`;
        if (this.form === null) {
            this.form = this.size++;
            update += `${this.form} 0 obj\n<< /Fields ${fields} /SigFlags 3 >>\nendobj\n${this.catalog()}`;
        } else {
            update += `${this.form} 0 obj\n<< /Fields ${fields} /SigFlags 3 >>\nendobj\n`;
        }

        update += `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${this.pageEntries} /Contents 4 0 R /Annots ${fields} >>\nendobj\n`;
        update += options.extra ?? "";
        this.revise(update);
        this.text = sealed(this.text, options.start);
        return this;
    }

    /**
     * Adds a document time-stamp's update (PAdES B-LTA).
     * @param options What to vary.
     * @returns The builder.
     */
    stamp(options: SignatureOptions = {}): this {
        return this.sign({ kind: "/Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161", ...options });
    }

    /**
     * Adds the validation data of a long-term signature (PAdES B-LT): a new document security store with a
     * certificate, the catalog written again with its /DSS.
     * @param extra More objects written in the update.
     * @param certificate The certificate's bytes.
     * @param listed Whether the cross-reference lists the objects a certificate's bytes hold (else only a viewer that
     * rebuilds the cross-reference finds them: review R6-A01).
     * @returns The builder.
     */
    validationData(extra = "", certificate = "CERT", listed = true): this {
        const n = this.size;
        this.store = n;
        this.size = n + 2;
        const catalog = this.catalog();
        const write = (data: string) =>
            `${n} 0 obj\n<< /Type /DSS /Certs [${n + 1} 0 R] >>\nendobj\n${n + 1} 0 obj\n<< /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n${catalog}${extra}`;
        return this.revise(write(certificate), {
            entries: offsetsOf(write(listed ? certificate : " ".repeat(certificate.length)), this.text.length),
        });
    }

    /**
     * Adds validation data whose catalog stands in an object stream, written without compression (review R6-Z01).
     * @param options What to vary.
     * @returns The builder.
     */
    storedCatalog(options: StoredCatalogOptions = {}): this {
        const start = this.text.length;
        const generation = options.generation ?? 0;
        const certificate = options.certificate ?? "CERT";
        const n = this.size;
        const container = options.container?.(start) ?? n + 2;
        this.store = n;
        const [, catalog = ""] = /^1 0 obj\n(.*)\nendobj\n$/s.exec(this.catalog()) ?? [];
        const held = [[1, catalog] as const, ...(options.more ?? [])];
        let header = "";
        let body = "";
        for (const [number, object] of held) {
            header += `${number} ${body.length} `;
            body += `${object}\n`;
        }

        const written = header + body.slice(0, -1);
        const data = options.encode?.(written) ?? written;
        const objects =
            `${n} 0 obj\n<< /Type /DSS /Certs [${n + 1} 0 R] >>\nendobj\n` +
            `${n + 1} 0 obj\n<< /Length ${certificate.length} >>\nstream\n${certificate}\nendstream\nendobj\n`;
        const stream = `${container} ${generation} obj\n<< /Type /ObjStm /N ${held.length} /First ${header.length}${options.entries ?? ""} /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n`;
        this.size = Math.max(n + 2, container + 1);
        return this.reviseWithStream(
            objects + stream,
            new Map<number, StreamEntry>([
                [1, [2, container, 0]],
                [n, [1, start, 0]],
                [n + 1, [1, start + objects.indexOf(`\n${n + 1} 0 obj`) + 1, 0]],
                [container, [1, start + objects.length, generation]],
            ]),
            { plain: true },
        );
    }

    /**
     * Adds an update nobody signed.
     * @param objects Its objects.
     * @param options What to vary.
     * @returns The builder.
     */
    update(objects: string, options: RevisionOptions = {}): this {
        return this.revise(objects, options);
    }
}

/**
 * Writes the document of {@link PdfBuilder} the way newer writers do: the catalog, the page tree and the page in a
 * compressed object stream, the content and the information in the file, a cross-reference stream (or, in a hybrid
 * file, a table for the objects in the file whose trailer names a cross-reference stream for the compressed ones).
 * @param options Whether to write the stream's rows with the PNG predictor, whether to write a hybrid file, more
 * entries of its cross-reference stream and the numbers its table frees (with their generations), whether to write
 * without compression, more objects of the object stream that no entry names, the entries of the page that name its
 * resources and content (a font and the content 4 by default), and, for the structures pdf.js reads otherwise (review
 * R6-B01), the number of the object stream (6 by default; the content 4 stands at the offset 9), entries of more numbers
 * and the lines after the object stream's `endobj`; more entries of the object stream's dictionary (review R6-D02: its
 * /Extends).
 * @returns The builder, ready for the signers.
 */
export function compressedDocument(
    options: {
        predictor?: boolean;
        hybrid?: boolean;
        trailer?: string;
        freed?: ReadonlyMap<number, number>;
        plain?: boolean;
        more?: readonly (readonly [number, string])[];
        page?: string;
        container?: number;
        placed?: ReadonlyMap<number, StreamEntry>;
        after?: string;
        objectStream?: string;
    } = {},
): PdfBuilder {
    const page = options.page ?? helvetica;
    const container = options.container ?? 6;
    const pdf = new PdfBuilder("", "", page);
    const inner = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${page} /Contents 4 0 R >>`,
    ];
    let header = "";
    let body = "";
    const held = [...inner.map((object, index) => [index + 1, object] as const), ...(options.more ?? [])];
    for (const [number, object] of held) {
        header += `${number} ${body.length} `;
        body += `${object}\n`;
    }

    const data = options.plain ? header + body : flate(header + body);
    const filter = options.plain ? "" : " /Filter /FlateDecode";
    const content = "BT /F1 24 Tf 72 700 Td (order) Tj ET";
    const objects =
        `4 0 obj\n<< /Length ${content.length} >>\nstream\n${content}\nendstream\nendobj\n5 0 obj\n<< /Producer (Word) >>\nendobj\n` +
        `${container} 0 obj\n<< /Type /ObjStm /N ${held.length} /First ${header.length}${options.objectStream ?? ""}${filter} /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n${options.after ?? ""}`;
    const start = pdf.text.length;
    const inFile = offsetsOf(objects, start);
    const compressed = new Map<number, StreamEntry>([
        [1, [2, container, 0]],
        [2, [2, container, 1]],
        [3, [2, container, 2]],
        ...(options.placed ?? []),
    ]);
    pdf.size = container + 1;
    if (!options.hybrid) {
        return pdf.reviseWithStream(
            objects,
            new Map([...compressed, ...[...inFile].map(([n, offset]) => [n, [1, offset, 0] as const] as const)]),
            options,
        );
    }

    // A hybrid file: the table lists the objects in the file, the stream its trailer names the compressed ones.
    const at = start + objects.length;
    pdf.size = container + 2;
    const stream = pdf.xrefStream(container + 1, at, compressed, options);
    return pdf.revise(objects + stream, { entries: inFile, trailer: ` /XRefStm ${at}`, ...(options.freed && { free: options.freed }) });
}
