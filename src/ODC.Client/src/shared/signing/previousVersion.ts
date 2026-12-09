/**
 * The checks of the signed version a new signature is added to (the cumulative formats: CAdES, PAdES, ASiC-E). They run
 * in the signing worker right before signing; the library's functions come in as {@link SignedVersionReader}, so the
 * rules themselves are pure and tested without the library. The messages are the worker's Ukrainian texts, translated by
 * the page (`workerMessages` in `client.ts`).
 *
 * A signed PDF is read as text (the way the server's `PdfIncrement` reads it as a viewer, in a lighter form): its
 * signature dictionaries, the document time-stamps of PAdES B-LTA and the incremental updates after the newest
 * signature. What the reading finds is tied to what the library counts (review R6-N01), so a dictionary that merely
 * looks like a signature never passes for one. The server checks every signature and every update again.
 */

/**
 * The formats whose new signature is added to the newest signed version, so one file ends up holding the document with
 * every signature: CAdES, PAdES and ASiC-E. The library appends nothing to XAdES and to ASiC-S (CtxASiCAppendSign
 * answers "not supported" for ASiC-S), so their signatures stay independent: every signer signs the document itself.
 */
export const cumulativeFormats: readonly string[] = ["CAdES", "PAdES", "AsicE"];

/**
 * Tells whether a format gathers the signatures of a route in one file (the server's SignatureChain.IsCumulative).
 * @param format The signature format.
 * @returns Whether a new signature is added to the newest signed version.
 */
export function isCumulative(format: string): boolean {
    return cumulativeFormats.includes(format);
}

/**
 * The functions of the signing library the checks need.
 */
export interface SignedVersionReader {
    /** Counts the signatures of a signed PDF. */
    readonly pdfSignatures: (data: Uint8Array) => number;
    /** Counts the signatures of a CAdES container. */
    readonly cadesSignatures: (data: Uint8Array) => number;
    /** Counts the signatures of an ASiC container. */
    readonly asicSignatures: (data: Uint8Array) => number;
    /** The document inside an enveloped CAdES container, or null for a detached signature. */
    readonly cadesContent: (data: Uint8Array) => Uint8Array | null;
}

/** The previous version holds another number of signatures than the server knows of. */
export const signatureCountMismatch =
    "Остання підписана версія документа не збігається з даними системи. Оновіть сторінку й спробуйте ще раз.";

/** The previous version carries another document. */
export const otherDocument = "Остання підписана версія містить інший документ. Підписання зупинено.";

/**
 * What the reading of a signed PDF found.
 */
export interface PdfSignatureReading {
    /** The signatures: dictionaries whose byte range is a signature's and that are no document time-stamp. */
    readonly signatures: number;
    /** The document time-stamps (PAdES B-LTA): no signer, but the library may count them. */
    readonly timeStamps: number;
    /**
     * Whether the newest signature covers every byte but its long-term data: the validation data (B-LT) and the
     * document time-stamps (B-LTA), each update changing nothing the signed version shows.
     */
    readonly signedToTheEnd: boolean;
}

/** The annotation subtypes other than a widget: each draws over the page. */
const drawingAnnotations = new Set([
    "Text",
    "Link",
    "FreeText",
    "Line",
    "Square",
    "Circle",
    "Polygon",
    "PolyLine",
    "Highlight",
    "Underline",
    "Squiggly",
    "StrikeOut",
    "Stamp",
    "Caret",
    "Ink",
    "Popup",
    "FileAttachment",
    "Sound",
    "Movie",
    "Screen",
    "PrinterMark",
    "TrapNet",
    "Watermark",
    "3D",
    "Redact",
    "RichMedia",
    "Projection",
]);

/** The entries a new signature field or its widget may have: no actions, no optional content. */
const fieldKeys = new Set([
    "Type",
    "Subtype",
    "FT",
    "T",
    "TU",
    "TM",
    "V",
    "Ff",
    "Rect",
    "P",
    "F",
    "Border",
    "BS",
    "M",
    "NM",
    "Parent",
    "Kids",
    "Lock",
    "SV",
    "StructParent",
    "Contents",
    "DA",
    "AP",
    "MK",
    "C",
]);

/** The entries of the document information a signer may write again. */
const infoKeys = new Set(["Title", "Author", "Subject", "Keywords", "Creator", "Producer", "CreationDate", "ModDate", "Trapped"]);

/** An object of a PDF written as text: `N G obj … endobj`. */
interface PdfObject {
    /** Its number. */
    readonly number: number;
    /** Where its header starts. */
    readonly start: number;
    /** Where it ends (after `endobj`). */
    readonly end: number;
    /** What stands between `obj` and `endobj`. */
    readonly body: string;
    /** Its dictionary (of a stream too), or null when it is none. */
    readonly dictionary: Dictionary | null;
    /** Whether it is a stream. */
    readonly isStream: boolean;
}

/** The entries of a dictionary: the decoded key and the text of its value. */
type Dictionary = ReadonlyMap<string, string>;

/**
 * A signature dictionary whose /ByteRange is a signature's: it starts at 0, leaves out exactly its `/Contents <hex>`
 * string and is written inside the bytes it covers.
 */
interface FoundSignature {
    /** The object holding the dictionary. */
    readonly object: PdfObject;
    /** Where the bytes it covers end. */
    readonly end: number;
    /** A signature, a document time-stamp, or a dictionary that claims to be a time-stamp and is none. */
    readonly kind: "signature" | "timeStamp" | "brokenTimeStamp";
}

/**
 * Reads the signatures of a PDF and tells whether the newest one covers it to the end.
 * @param bytes The PDF.
 * @returns What it found.
 */
export function readPdfSignatures(bytes: Uint8Array): PdfSignatureReading {
    const pdf = new PdfText(new TextDecoder("latin1").decode(bytes));
    const found = pdf.signatures();
    return {
        signatures: found.filter((s) => s.kind === "signature").length,
        timeStamps: found.filter((s) => s.kind === "timeStamp").length,
        signedToTheEnd: pdf.signedToTheEnd(found),
    };
}

/**
 * Tells whether the library counted the signatures the reading found: the same number, or (when it counts document
 * time-stamps as signatures) those and the time-stamps. A signature dictionary in an update nobody signed makes the
 * reading find one more than the library knows (or the server, when the library counts it too).
 * @param reading What the reading found.
 * @param library What the library counted.
 * @returns Whether they agree.
 */
export function agreesWithLibrary(reading: PdfSignatureReading, library: unknown): boolean {
    return (
        typeof library === "number" &&
        (library === reading.signatures || (reading.timeStamps > 0 && library === reading.signatures + reading.timeStamps))
    );
}

/**
 * Tells whether the newest signature of a PDF covers the whole file: every signature the reading finds is one the
 * library counts, and after the bytes the newest one covers come only the validation data of a long-term signature
 * (B-LT) and document time-stamps (B-LTA). Anything else after it (an incremental update made later) is not signed.
 * @param bytes The PDF.
 * @param librarySignatures The number of signatures the library counts in it.
 * @returns True when the newest signature covers every byte but its long-term data.
 */
export function pdfSignedToTheEnd(bytes: Uint8Array, librarySignatures: number): boolean {
    const reading = readPdfSignatures(bytes);
    return reading.signedToTheEnd && agreesWithLibrary(reading, librarySignatures);
}

/**
 * Normalizes the text of a value for comparing: white space laid out one way.
 * @param value The text.
 * @returns The comparable text.
 */
function normalized(value: string | undefined): string | undefined {
    return value
        ?.replace(/\s+/g, " ")
        .replace(/\s*([<>[\]/()])\s*/g, "$1")
        .trim();
}

/**
 * Decodes a name written with `#xx` escapes (`/T#79pe` is `/Type`).
 * @param name The name without its slash.
 * @returns The decoded name.
 */
function decodeName(name: string): string {
    return name.replace(/#([0-9A-Fa-f]{2})/g, (_, hex: string) => String.fromCharCode(parseInt(hex, 16)));
}

/** The characters that end a name or a number. */
const delimiters = /[\s()<>[\]{}/%]/;

/**
 * A tiny reader of the values of a PDF written as text: enough to take a dictionary apart.
 */
class ValueReader {
    /**
     * Creates a reader.
     * @param text The text.
     * @param at Where it starts.
     */
    constructor(
        private readonly text: string,
        public at: number,
    ) {}

    /** Skips white space and comments. */
    skipSpace(): void {
        for (;;) {
            while (this.at < this.text.length && /\s/.test(this.text[this.at] ?? "")) {
                this.at++;
            }

            if (this.text[this.at] !== "%") {
                return;
            }

            while (this.at < this.text.length && !/[\r\n]/.test(this.text[this.at] ?? "")) {
                this.at++;
            }
        }
    }

    /**
     * Reads a dictionary.
     * @returns Its entries, or null when no dictionary stands here.
     */
    dictionary(): Map<string, string> | null {
        this.skipSpace();
        if (!this.text.startsWith("<<", this.at)) {
            return null;
        }

        this.at += 2;
        const entries = new Map<string, string>();
        for (;;) {
            this.skipSpace();
            if (this.text.startsWith(">>", this.at)) {
                this.at += 2;
                return entries;
            }

            if (this.text[this.at] !== "/") {
                return null;
            }

            const key = decodeName(this.token(this.at + 1));
            this.skipSpace();
            const start = this.at;
            if (!this.value() || entries.has(key)) {
                // A broken value, or a key written twice (viewers disagree on which one counts).
                return null;
            }

            entries.set(key, this.text.slice(start, this.at).trim());
        }
    }

    /**
     * Skips one value.
     * @returns False when the text breaks off.
     */
    value(): boolean {
        this.skipSpace();
        const first = this.text[this.at];
        if (first === undefined) {
            return false;
        }

        if (this.text.startsWith("<<", this.at)) {
            return this.dictionary() !== null;
        }

        if (first === "[") {
            this.at++;
            for (;;) {
                this.skipSpace();
                if (this.text[this.at] === "]") {
                    this.at++;
                    return true;
                }

                if (!this.value()) {
                    return false;
                }
            }
        }

        if (first === "(") {
            return this.literal();
        }

        if (first === "<") {
            const close = this.text.indexOf(">", this.at);
            this.at = close < 0 ? this.text.length : close + 1;
            return close >= 0;
        }

        if (first === "/") {
            this.token(this.at + 1);
            return true;
        }

        const word = this.token(this.at);
        if (word === "") {
            return false;
        }

        // A reference: two integers and R.
        const reference = /^\s+(\d+)\s+R(?=[\s()<>[\]{}/%]|$)/.exec(this.text.slice(this.at, this.at + 32));
        if (/^\d+$/.test(word) && reference) {
            this.at += reference[0].length;
        }

        return true;
    }

    /**
     * Reads a literal string with its escapes and nested parentheses.
     * @returns False when it never closes.
     */
    private literal(): boolean {
        let depth = 0;
        for (; this.at < this.text.length; this.at++) {
            const c = this.text[this.at];
            if (c === "\\") {
                this.at++;
            } else if (c === "(") {
                depth++;
            } else if (c === ")" && --depth === 0) {
                this.at++;
                return true;
            }
        }

        return false;
    }

    /**
     * Reads a name or a number from a position up to the next delimiter.
     * @param from Where it starts.
     * @returns The text.
     */
    private token(from: number): string {
        let end = from;
        while (end < this.text.length && !delimiters.test(this.text[end] ?? "")) {
            end++;
        }

        this.at = end;
        return this.text.slice(from, end);
    }
}

/**
 * Reads the dictionary at the start of a text.
 * @param text The text.
 * @returns Its entries and where it ends, or null.
 */
function readDictionary(text: string): { readonly entries: Map<string, string>; readonly end: number } | null {
    const reader = new ValueReader(text, 0);
    const entries = reader.dictionary();
    return entries ? { entries, end: reader.at } : null;
}

/**
 * The name a value holds (`/Catalog` → `Catalog`), or null.
 * @param value The text of the value.
 * @returns The name.
 */
function nameOf(value: string | undefined): string | null {
    return value !== undefined && /^\/[^\s()<>[\]{}/%]*$/.test(value) ? decodeName(value.slice(1)) : null;
}

/**
 * The object a value refers to (`12 0 R` → 12), or null.
 * @param value The text of the value.
 * @returns The object number.
 */
function referenceOf(value: string | undefined): number | null {
    const match = value === undefined ? null : /^(\d+)\s+\d+\s+R$/.exec(value);
    return match ? Number(match[1]) : null;
}

/**
 * The references of an array of references (an empty set for no value).
 * @param value The text of the value.
 * @returns The object numbers, or null when it is no such array.
 */
function referencesIn(value: string | undefined): Set<number> | null {
    if (value === undefined || value === "null") {
        return new Set();
    }

    if (!/^\[(\s*\d+\s+\d+\s+R)*\s*\]$/.test(value)) {
        return null;
    }

    return new Set([...value.matchAll(/(\d+)\s+\d+\s+R/g)].map((m) => Number(m[1])));
}

/**
 * Tells whether two dictionaries hold the same entries but some.
 * @param a One.
 * @param b The other.
 * @param except The keys left out.
 * @returns Whether every other entry is the same.
 */
function sameExcept(a: Dictionary, b: Dictionary, except: readonly string[]): boolean {
    const keys = new Set([...a.keys(), ...b.keys()]);
    return [...keys].every((key) => except.includes(key) || normalized(a.get(key)) === normalized(b.get(key)));
}

/**
 * A signed PDF read as text.
 */
class PdfText {
    /** The objects written as text, in the order they are written. */
    readonly objects: readonly PdfObject[];

    /**
     * Reads the objects of a PDF.
     * @param text The PDF read as Latin-1.
     */
    constructor(readonly text: string) {
        this.objects = PdfText.readObjects(text);
    }

    /**
     * Reads every object written as text (objects inside compressed object streams are not seen: no update after a
     * signature may hold such a stream).
     * @param text The PDF.
     * @returns The objects.
     */
    private static readObjects(text: string): PdfObject[] {
        const objects: PdfObject[] = [];
        const header = /(?<![0-9])(\d+)[ \t\r\n\f\0]+\d+[ \t\r\n\f\0]+obj(?![A-Za-z])/g;
        for (let match = header.exec(text); match !== null; match = header.exec(text)) {
            const close = text.indexOf("endobj", header.lastIndex);
            if (close < 0) {
                break;
            }

            const body = text.slice(header.lastIndex, close);
            const dictionary = readDictionary(body);
            objects.push({
                number: Number(match[1]),
                start: match.index,
                end: close + 6,
                body,
                dictionary: dictionary?.entries ?? null,
                isStream: dictionary !== null && /^\s*stream\b/.test(body.slice(dictionary.end)),
            });
            header.lastIndex = close + 6;
        }

        return objects;
    }

    /**
     * Finds the signature dictionaries whose byte range is a signature's.
     * @returns The signatures and document time-stamps, in the order they are written.
     */
    signatures(): FoundSignature[] {
        const found: FoundSignature[] = [];
        for (const object of this.objects) {
            const dictionary = object.dictionary;
            const range = /^\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]$/.exec(dictionary?.get("ByteRange") ?? "");
            if (!dictionary || object.isStream || !range) {
                continue;
            }

            const [start, firstLength, second, secondLength] = range.slice(1, 5).map(Number) as [number, number, number, number];

            // The /ByteRange text itself is signed (in one of the two parts), and the bytes left out are this very
            // dictionary's /Contents.
            const written = /\/ByteRange\s*\[[^\]]*\]/g;
            written.lastIndex = object.start;
            const text = written.exec(this.text);
            const at = text?.index ?? Number.MAX_SAFE_INTEGER;
            const after = at + (text?.[0].length ?? 0);
            const inFirst = after <= firstLength;
            const inSecond = at >= second && after <= second + secondLength;
            if (
                start !== 0 ||
                firstLength <= 0 ||
                second <= firstLength + 1 ||
                second + secondLength > this.text.length ||
                after > object.end ||
                firstLength <= object.start ||
                second >= object.end ||
                !(inFirst || inSecond) ||
                !/\/Contents\s*$/.test(this.text.slice(Math.max(0, firstLength - 32), firstLength)) ||
                !/^<[0-9A-Fa-f\s]*>$/.test(this.text.slice(firstLength, second))
            ) {
                continue;
            }

            const type = nameOf(dictionary.get("Type"));
            const subFilter = nameOf(dictionary.get("SubFilter"));
            const claimsTimeStamp = type === "DocTimeStamp" || subFilter === "ETSI.RFC3161";
            const isTimeStamp = subFilter === "ETSI.RFC3161" && (type === null || type === "DocTimeStamp");
            found.push({
                object,
                end: second + secondLength,
                kind: !claimsTimeStamp ? "signature" : isTimeStamp ? "timeStamp" : "brokenTimeStamp",
            });
        }

        return found;
    }

    /**
     * Tells whether the newest signature covers the file but its long-term data: from where its bytes end, updates of
     * validation data and of document time-stamps (each covering everything before it to the end of its update) follow
     * one another to the end of the file (as the server's `PdfIncrement.CheckLongTerm`).
     * @param found The signatures.
     * @returns Whether it does.
     */
    signedToTheEnd(found: readonly FoundSignature[]): boolean {
        const signers = found.filter((s) => s.kind === "signature");
        if (signers.length === 0) {
            return false;
        }

        let at = Math.max(...signers.map((s) => s.end));
        if (found.some((s) => s.kind === "signature" && s.object.start >= at)) {
            // A signature after the bytes the newest one covers is no signature of this file.
            return false;
        }

        while (at < this.text.length) {
            const stamp = found
                .filter((s) => s.kind !== "signature" && s.object.start >= at)
                .reduce<FoundSignature | null>((first, s) => (first === null || s.object.start < first.object.start ? s : first), null);
            if (stamp === null) {
                return this.isValidationData(at, this.text.length, false);
            }

            if (stamp.kind === "brokenTimeStamp" || stamp.end <= stamp.object.end || stamp.end > this.text.length) {
                return false;
            }

            // The time-stamp's update starts after the last end of file marker before its dictionary.
            const marker = this.text.lastIndexOf("%%EOF", stamp.object.start);
            const update = marker >= at ? marker + 5 : at;
            if (!this.isValidationData(at, update, true) || !this.isTimeStampUpdate(update, stamp)) {
                return false;
            }

            at = stamp.end;
        }

        return true;
    }

    /**
     * The objects written in a part of the file.
     * @param from Where the part starts.
     * @param to Where it ends.
     * @returns The objects.
     */
    private objectsIn(from: number, to: number): PdfObject[] {
        return this.objects.filter((o) => o.start >= from && o.end <= to);
    }

    /**
     * The newest definition of an object before a position.
     * @param number The object.
     * @param before The position.
     * @returns Its definition, or undefined when the text holds none.
     */
    private definitionBefore(number: number, before: number): PdfObject | undefined {
        return this.objects.findLast((o) => o.number === number && o.end <= before);
    }

    /**
     * The number of objects of the version that ends at a position: the greatest `/Size` of its trailers and
     * cross-reference streams. An object below it already exists in that version (perhaps inside a compressed object
     * stream).
     * @param before The position.
     * @returns The size, or null when the text holds none.
     */
    private sizeBefore(before: number): number | null {
        let size: number | null = null;
        for (const trailer of this.trailersIn(0, before)) {
            const value = trailer?.get("Size");
            if (value !== undefined && /^\d+$/.test(value)) {
                size = Math.max(size ?? 0, Number(value));
            }
        }

        return size;
    }

    /**
     * The trailers and cross-reference stream dictionaries written in a part of the file.
     * @param from Where the part starts.
     * @param to Where it ends.
     * @returns Their entries, in the order they are written (null for a trailer that cannot be read).
     */
    private trailersIn(from: number, to: number): (Dictionary | null)[] {
        const trailers: { at: number; entries: Dictionary | null }[] = [];
        const keyword = /trailer/g;
        keyword.lastIndex = from;
        for (let match = keyword.exec(this.text); match !== null && match.index < to; match = keyword.exec(this.text)) {
            // Only the trailer keyword outside an object (a stream may hold the word).
            if (!this.objects.some((o) => o.start <= match.index && match.index < o.end)) {
                const dictionary = readDictionary(this.text.slice(match.index + 7, Math.min(to, match.index + 7 + 4096)));
                trailers.push({ at: match.index, entries: dictionary?.entries ?? null });
            }
        }

        for (const object of this.objectsIn(from, to)) {
            if (object.dictionary && nameOf(object.dictionary.get("Type")) === "XRef") {
                trailers.push({ at: object.start, entries: object.dictionary });
            }
        }

        return trailers.sort((a, b) => a.at - b.at).map((t) => t.entries);
    }

    /**
     * The objects the text before a position refers to (in dictionaries and trailers; references inside streams are
     * not read).
     * @param before The position.
     * @returns Their numbers.
     */
    private referencedBefore(before: number): Set<number> {
        const numbers = new Set<number>();
        const add = (dictionary: Dictionary) => {
            for (const value of dictionary.values()) {
                for (const match of value.matchAll(/(?<![0-9])(\d+)\s+\d+\s+R(?![A-Za-z])/g)) {
                    numbers.add(Number(match[1]));
                }
            }
        };
        this.objects.filter((o) => o.end <= before && o.dictionary).forEach((o) => add(o.dictionary as Dictionary));
        this.objects
            .filter((o) => o.end <= before && !o.isStream && /^\s*\[/.test(o.body))
            .forEach((o) => add(new Map([["", o.body.trim()]])));
        this.trailersIn(0, before).forEach((trailer) => trailer && add(trailer));
        return numbers;
    }

    /**
     * Tells whether the trailers of an update keep the version's catalog and encryption.
     * @param from Where the update starts.
     * @param to Where it ends.
     * @returns Whether they do.
     */
    private trailersKeep(from: number, to: number): boolean {
        const before = this.trailersIn(0, from).at(-1);
        return (
            before !== undefined &&
            before !== null &&
            this.trailersIn(from, to).every(
                (trailer) =>
                    trailer !== null &&
                    normalized(trailer.get("Root")) === normalized(before.get("Root")) &&
                    normalized(trailer.get("Encrypt")) === normalized(before.get("Encrypt")),
            )
        );
    }

    /**
     * Tells whether a part of the file holds only the validation data a long-term signer adds: the document security
     * store (`/Type /DSS`) with its certificates and revocation data as new objects, the catalog written again with
     * nothing but its `/DSS` added, and the document information. No signature, page, field or annotation, no
     * compressed object stream, and no other object of the signed version written again.
     * @param from Where the part starts.
     * @param to Where it ends.
     * @param mayBeEmpty Whether a part without objects is accepted (right before a time-stamp's update).
     * @returns True when it is validation data.
     */
    private isValidationData(from: number, to: number, mayBeEmpty: boolean): boolean {
        const part = this.objectsIn(from, to);
        if (part.length === 0) {
            return mayBeEmpty && this.text.slice(from, to).trim() === "";
        }

        if (!part.some((o) => nameOf(o.dictionary?.get("Type")) === "DSS") || !this.trailersKeep(from, to)) {
            return false;
        }

        const size = this.sizeBefore(from);
        const referenced = this.referencedBefore(from);
        return (
            size !== null &&
            part.every((object) => {
                const before = this.definitionBefore(object.number, from);
                if (before === undefined) {
                    return object.number >= size && !referenced.has(object.number) && this.isNewObject(object, null);
                }

                const type = nameOf(before.dictionary?.get("Type"));
                if (type === "Catalog") {
                    return this.isCatalog(object, before, ["DSS"]);
                }

                return this.isInfo(object, before);
            })
        );
    }

    /**
     * Tells whether an update adds only a document time-stamp: its dictionary, an invisible signature field and widget,
     * the form's fields and the page's annotations grown by them, the catalog with only its form and document security
     * store changed, the document information; and the time-stamp's range covers everything before it.
     * @param from Where the update starts.
     * @param stamp The time-stamp.
     * @returns True when it changes nothing the signed version shows.
     */
    private isTimeStampUpdate(from: number, stamp: FoundSignature): boolean {
        const part = this.objectsIn(from, stamp.end);
        const size = this.sizeBefore(from);
        if (size === null || !part.includes(stamp.object) || !this.trailersKeep(from, stamp.end)) {
            return false;
        }

        const referenced = this.referencedBefore(from);
        const added = new Map(part.filter((o) => this.definitionBefore(o.number, from) === undefined).map((o) => [o.number, o]));
        const isNewField = (number: number) => {
            const field = added.get(number);
            return field !== undefined && this.isNewObject(field, stamp.object.number) && this.isFieldOrWidget(field.dictionary);
        };

        return part.every((object) => {
            if (object === stamp.object) {
                return true;
            }

            if (this.isSignatureDictionary(object.dictionary)) {
                return false;
            }

            const before = this.definitionBefore(object.number, from);
            if (before === undefined) {
                return object.number >= size && !referenced.has(object.number) && this.isNewObject(object, stamp.object.number);
            }

            if (object.isStream || before.isStream || !object.dictionary || !before.dictionary) {
                // An array of references written again: the form's fields or a page's annotations.
                const was = referencesIn(before.body.trim());
                const now = referencesIn(object.body.trim());
                return !object.isStream && !before.isStream && was !== null && now !== null && grows(was, now, isNewField);
            }

            const type = nameOf(before.dictionary.get("Type"));
            if (type === "Catalog") {
                return this.isCatalog(object, before, ["DSS", "AcroForm"]) && this.isForm(before, object, added, isNewField);
            }

            if (type === "Page") {
                return (
                    nameOf(object.dictionary.get("Type")) === "Page" &&
                    sameExcept(object.dictionary, before.dictionary, ["Annots"]) &&
                    growsOrRefers(before.dictionary.get("Annots"), object.dictionary.get("Annots"), isNewField)
                );
            }

            if (before.dictionary.has("Fields")) {
                return this.isFormDictionary(before.dictionary, object.dictionary, isNewField);
            }

            return this.isInfo(object, before);
        });
    }

    /**
     * Tells whether the catalog written again keeps every entry but some.
     * @param object The new catalog.
     * @param before The catalog it replaces.
     * @param changing The entries that may change.
     * @returns Whether it does.
     */
    private isCatalog(object: PdfObject, before: PdfObject, changing: readonly string[]): boolean {
        return (
            !object.isStream &&
            object.dictionary !== null &&
            before.dictionary !== null &&
            nameOf(object.dictionary.get("Type")) === "Catalog" &&
            sameExcept(object.dictionary, before.dictionary, changing)
        );
    }

    /**
     * Tells whether the form of a catalog written again only grows its fields by new signature fields: written in the
     * catalog itself, or the same object (checked where it is written again).
     * @param before The catalog it replaces.
     * @param catalog The new catalog.
     * @param added The new objects of the update.
     * @param isNewField Whether an object is a new signature field of the update.
     * @returns Whether it does.
     */
    private isForm(before: PdfObject, catalog: PdfObject, added: ReadonlyMap<number, PdfObject>, isNewField: (n: number) => boolean): boolean {
        const was = before.dictionary?.get("AcroForm");
        const now = catalog.dictionary?.get("AcroForm");
        if (normalized(was) === normalized(now)) {
            return true;
        }

        const old = this.resolve(was, catalog.start);
        const reference = referenceOf(now);
        const fresh = reference !== null ? added.get(reference)?.dictionary : now !== undefined ? readDictionary(now)?.entries : undefined;
        return old !== undefined && fresh !== undefined && fresh !== null && this.isFormDictionary(old, fresh, isNewField);
    }

    /**
     * Tells whether a form keeps every entry but its signature flags and its fields, which only grow by new signature
     * fields (no `/XFA` or `/NeedAppearances` added).
     * @param was The form before.
     * @param now The new form.
     * @param isNewField Whether an object is a new signature field of the update.
     * @returns Whether it does.
     */
    private isFormDictionary(was: Dictionary, now: Dictionary, isNewField: (n: number) => boolean): boolean {
        const flags = now.get("SigFlags");
        return (
            sameExcept(now, was, ["Fields", "SigFlags"]) &&
            (flags === undefined || /^\d+$/.test(flags)) &&
            growsOrRefers(was.get("Fields"), now.get("Fields"), isNewField)
        );
    }

    /**
     * The dictionary a value is or refers to, as the text before a position defines it.
     * @param value The value.
     * @param before The position.
     * @returns The dictionary (empty for no value), or undefined when it cannot be read.
     */
    private resolve(value: string | undefined, before: number): Dictionary | undefined {
        if (value === undefined) {
            return new Map();
        }

        const reference = referenceOf(value);
        if (reference !== null) {
            return this.definitionBefore(reference, before)?.dictionary ?? undefined;
        }

        return readDictionary(value)?.entries ?? undefined;
    }

    /**
     * Tells whether a new object is allowed after the signed bytes: no catalog, page, compressed object stream or
     * drawing annotation; a field or widget only in a time-stamp's update, as an invisible signature field without
     * actions whose value is the time-stamp.
     * @param object The object.
     * @param stamp The number of the time-stamp's dictionary, or null in validation data.
     * @returns Whether it is allowed.
     */
    private isNewObject(object: PdfObject, stamp: number | null): boolean {
        const dictionary = object.dictionary;
        if (!dictionary) {
            return true;
        }

        const type = nameOf(dictionary.get("Type"));
        const subtype = nameOf(dictionary.get("Subtype"));
        if (["Catalog", "Page", "Pages", "ObjStm"].includes(type ?? "") || (subtype !== null && drawingAnnotations.has(subtype))) {
            return false;
        }

        if (this.isSignatureDictionary(dictionary)) {
            return false;
        }

        if (type !== "Annot" && !this.isFieldOrWidget(dictionary)) {
            return true;
        }

        const value = dictionary.get("V");
        const fieldType = nameOf(dictionary.get("FT"));
        return (
            stamp !== null &&
            !object.isStream &&
            [...dictionary.keys()].every((key) => fieldKeys.has(key)) &&
            (fieldType === null || fieldType === "Sig") &&
            (value === undefined || referenceOf(value) === stamp) &&
            isInvisible(dictionary)
        );
    }

    /**
     * Tells whether the document information written again changes only its texts and dates.
     * @param object The new definition.
     * @param before The definition it replaces.
     * @returns Whether it does.
     */
    private isInfo(object: PdfObject, before: PdfObject): boolean {
        return [object, before].every(
            (o) =>
                !o.isStream &&
                o.dictionary !== null &&
                [...o.dictionary].every(([key, value]) => infoKeys.has(key) && /^(\([\s\S]*\)|\/\S+|<[0-9A-Fa-f\s]*>)$/.test(value)),
        );
    }

    /**
     * Tells whether a dictionary is a signature dictionary (a signature or a document time-stamp).
     * @param dictionary The dictionary.
     * @returns Whether it is.
     */
    private isSignatureDictionary(dictionary: Dictionary | null): boolean {
        const type = nameOf(dictionary?.get("Type"));
        return dictionary !== null && (dictionary.has("ByteRange") || type === "Sig" || type === "DocTimeStamp");
    }

    /**
     * Tells whether a dictionary is a form field or a widget.
     * @param dictionary The dictionary.
     * @returns Whether it is.
     */
    private isFieldOrWidget(dictionary: Dictionary | null): boolean {
        return (
            dictionary !== null &&
            (dictionary.has("FT") ||
                nameOf(dictionary.get("Subtype")) === "Widget" ||
                (dictionary.has("T") && (dictionary.has("Kids") || dictionary.has("Parent"))))
        );
    }
}

/**
 * Tells whether a widget draws nothing a viewer shows: a rectangle of no area, or hidden (or not shown on screen and
 * not printed).
 * @param dictionary The widget.
 * @returns Whether it does.
 */
function isInvisible(dictionary: Dictionary): boolean {
    const rect = /^\[\s*(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s*\]$/.exec(dictionary.get("Rect") ?? "");
    if (rect && (Number(rect[1]) === Number(rect[3]) || Number(rect[2]) === Number(rect[4]))) {
        return true;
    }

    const flags = Number(/^\d+$/.test(dictionary.get("F") ?? "") ? dictionary.get("F") : NaN);
    const hidden = 2;
    const print = 4;
    const noView = 32;
    const toggleNoView = 256;
    return !Number.isNaN(flags) && ((flags & hidden) !== 0 || ((flags & noView) !== 0 && (flags & (print | toggleNoView)) === 0));
}

/**
 * Tells whether a list of references keeps every reference it had and adds only references the rule accepts.
 * @param was The references before.
 * @param now The references after.
 * @param accepts Accepts an added object by its number.
 * @returns Whether it does.
 */
function grows(was: ReadonlySet<number>, now: ReadonlySet<number>, accepts: (n: number) => boolean): boolean {
    return [...was].every((n) => now.has(n)) && [...now].filter((n) => !was.has(n)).every(accepts);
}

/**
 * Tells whether a list written in a dictionary grows only by accepted references, or stays the same reference to a list
 * object (that object is checked where it is written again).
 * @param was The value before.
 * @param now The value after.
 * @param accepts Accepts an added object by its number.
 * @returns Whether it does.
 */
function growsOrRefers(was: string | undefined, now: string | undefined, accepts: (n: number) => boolean): boolean {
    if (referenceOf(was) !== null || referenceOf(now) !== null) {
        return normalized(was) === normalized(now);
    }

    const before = referencesIn(was);
    const after = referencesIn(now);
    return before !== null && after !== null && grows(before, after, accepts);
}

/**
 * Tells whether two byte arrays are equal.
 * @param a One.
 * @param b The other.
 * @returns True when they hold the same bytes.
 */
function sameBytes(a: Uint8Array, b: Uint8Array): boolean {
    return a.length === b.length && a.every((byte, index) => byte === b[index]);
}

/**
 * Checks the signed version a new signature is about to be added to: it must hold exactly the signatures the server
 * knows about and contain this very document (a signed PDF starts with it and is signed to its last byte but its
 * long-term data, an enveloped CAdES container carries it; a detached CAdES signature and an ASiC-E container are checked
 * by the count only). In a PDF the signatures are counted by reading it, not by the library: document time-stamps are no
 * signers; the library's count must agree with the reading.
 * @param format The signature format (`PAdES`, `CAdES`, else an ASiC-E container).
 * @param previous The signed version.
 * @param data The document file.
 * @param expected The number of signatures it must hold.
 * @param reader The library's functions.
 * @throws {Error} With {@link signatureCountMismatch} or {@link otherDocument}.
 */
export function checkPrevious(format: string, previous: Uint8Array, data: Uint8Array, expected: number, reader: SignedVersionReader): void {
    if (format === "PAdES") {
        const reading = readPdfSignatures(previous);
        const library = reader.pdfSignatures(previous);
        if (typeof library !== "number" || reading.signatures !== expected) {
            throw new Error(signatureCountMismatch);
        }

        // A signature dictionary the library does not count (or one more than the server knows of) is no signature.
        if (
            !agreesWithLibrary(reading, library) ||
            previous.length < data.length ||
            !sameBytes(previous.subarray(0, data.length), data) ||
            !reading.signedToTheEnd
        ) {
            throw new Error(otherDocument);
        }

        return;
    }

    const count = format === "CAdES" ? reader.cadesSignatures(previous) : reader.asicSignatures(previous);
    if (typeof count !== "number" || count !== expected) {
        throw new Error(signatureCountMismatch);
    }

    if (format === "CAdES") {
        const inner = reader.cadesContent(previous);
        if (inner !== null && !sameBytes(inner, data)) {
            throw new Error(otherDocument);
        }
    }
}
