/**
 * Reads a PDF as a viewer reads it (review R6-Q01, M25): through `startxref` and its cross-reference sections (tables,
 * cross-reference streams, `/Prev`, the `/XRefStm` of a hybrid file), the newest entry of a number winning, objects of
 * object streams included; never by searching the text, so a definition hidden in another stream's data or a second
 * definition the cross-reference does not list counts for nothing. The reading after a signature
 * ({@link PdfUpdate}) takes the bytes one by one (a stream's data skipped by its length) and asks every revision's
 * cross-reference to list each of its objects exactly where it stands.
 *
 * It is the client's twin of the server's reader (`ODC.Modules.Documents/Signing/Services`: `PdfParser`, `PdfFile`,
 * `PdfUpdate`, `PdfStreams`, `PdfObjectStream`, `PdfXrefSection`) and bound like it (`PdfLimits`): no recursion on the
 * file's nesting, a depth, a number of values, objects and sections, inflated bytes per stream and per check, and a
 * deadline ({@link PdfBudget}). Whatever it cannot read throws {@link PdfStructureError}; the caller then decides
 * nothing from the file. Flate data is inflated with the browser's `DecompressionStream`, so reading is asynchronous
 * where a stream is decoded (cross-reference and object streams); every object stream is decoded when the file is read,
 * and the rest of the reading is synchronous. No object may lie inside another (an entry pointing into another object's
 * string is refused), the strings and names a reading builds are bounded by their bytes, and every object built is
 * kept for the whole reading (review R3-V01), so nested objects cannot make it build the same bytes again and again.
 */

/**
 * The structure of a PDF cannot be read: it is broken, encrypted, or beyond the reader's limits.
 */
export class PdfStructureError extends Error {
    /**
     * Creates the error.
     * @param message What went wrong (English, for the log; never shown).
     * @param tooComplex Whether a limit was reached rather than the structure broken.
     */
    constructor(
        message: string,
        readonly tooComplex = false,
    ) {
        super(message);
        this.name = "PdfStructureError";
    }
}

/**
 * A broken structure.
 * @param message What is broken.
 * @returns The error to throw.
 */
export function malformed(message: string): PdfStructureError {
    return new PdfStructureError(message);
}

/**
 * A limit reached.
 * @param message Which limit.
 * @returns The error to throw.
 */
function limit(message: string): PdfStructureError {
    return new PdfStructureError(message, true);
}

/**
 * The limits of one reading (the server's `PdfLimits`): a PDF comes from anyone, so nothing in it may take the
 * worker's stack, memory or time. Real documents stay far below every limit.
 */
export interface PdfLimits {
    /** How deep arrays and dictionaries may nest. */
    readonly maxDepth: number;
    /** How many items one array or dictionary may hold. */
    readonly maxContainerItems: number;
    /** How many values one reading may build. */
    readonly maxValues: number;
    /**
     * How many distinct object numbers a file may have in all its cross-reference sections together (and one section or
     * object stream): each section is merged as soon as it is read, so the memory follows the file, never the sections.
     */
    readonly maxObjects: number;
    /** How many cross-reference entries one reading may go through, in every section together. */
    readonly maxXrefEntries: number;
    /** How many cross-reference sections a file may have. */
    readonly maxSections: number;
    /**
     * How many revisions the update that follows a signed version may have (review R3-W02): one signature, and at most a
     * revision of validation data and a document time-stamp for each of the sixteen time-stamps, with a margin.
     */
    readonly maxRevisions: number;
    /** How many references the scans of one reading may count (review R3-W04). */
    readonly maxReferences: number;
    /**
     * How many bytes one reading may keep of what it reads (review R3-W04): the estimated size of the values it builds,
     * the bytes of its strings, names and inflated data, the cross-reference entries, offsets and reference counts. The
     * other limits bound each kind; this one bounds them together.
     */
    readonly maxMemoryBytes: number;
    /** How many bytes one stream may inflate to. */
    readonly maxStreamBytes: number;
    /** How many bytes all the streams of one reading may inflate to. */
    readonly maxDecodedBytes: number;
    /**
     * How many bytes the strings and names one reading builds may come to, counted by their tokens before they are
     * decoded (review R3-V01: values are counted, not their bytes).
     */
    readonly maxStringBytes: number;
    /** How long one reading may work, in milliseconds. */
    readonly deadline: number;
}

/** The limits the client uses (those of the server). */
export const pdfLimits: PdfLimits = {
    maxDepth: 64,
    maxContainerItems: 100_000,
    maxValues: 1_000_000,
    maxObjects: 500_000,
    maxXrefEntries: 4_000_000,
    maxSections: 1_024,
    maxRevisions: 40,
    maxReferences: 4_000_000,
    maxMemoryBytes: 128 * 1024 * 1024,
    maxStreamBytes: 16 * 1024 * 1024,
    maxDecodedBytes: 64 * 1024 * 1024,
    maxStringBytes: 64 * 1024 * 1024,
    deadline: 10_000,
};

/** How many steps pass between two looks at the clock. */
const stepsPerClockCheck = 1024;

/** The bytes a value built in memory is counted for (the server's `PdfBudget`). */
const valueBytes = 112;

/** The bytes a cross-reference entry kept by number is counted for. */
const entryBytes = 32;

/** The bytes a number counted by a reference scan is counted for. */
const countBytes = 24;

/**
 * What one reading may still spend: its deadline, the values it builds, the bytes it inflates, the references it counts
 * and, over all of these, the memory it keeps (review R3-W04: every kind is counted against {@link
 * PdfLimits.maxMemoryBytes} too, so the limits together stay bounded). Every loop of the
 * reading calls {@link PdfBudget.step}, so the deadline holds whatever the input. It also keeps the streams decoded so
 * far (by where their data lies) and the objects built from the file (by their offset), so reading the same file again
 * up to another length inflates and builds nothing twice (review R3-V01).
 */
export class PdfBudget {
    /** The decoded streams by `start:length` of their data. */
    readonly decodedStreams = new Map<string, Uint8Array>();

    /** The objects built from {@link PdfBudget.objectsOf} by their offset, with the length of the reading that built them. */
    private readonly builtObjects = new Map<number, { readonly object: PdfObject; readonly length: number }>();

    /** The file the kept objects were built from. */
    private objectsOf: Uint8Array | null = null;

    /** The moment the reading must end. */
    private readonly deadline: number;

    /** The steps taken. */
    private steps = 0;

    /** The values built. */
    private values = 0;

    /** The bytes inflated. */
    private decodedBytes = 0;

    /** The cross-reference entries gone through. */
    private xrefEntries = 0;

    /** The bytes of the strings and names built. */
    private stringBytes = 0;

    /** The references counted. */
    private referenceCount = 0;

    /** The bytes gone over since the clock was last read. */
    private bytesSinceClock = 0;

    /** The bytes kept, as estimated. */
    private memoryBytes = 0;

    /** The file whose first object {@link PdfBudget.first} is. */
    private firstOf: Uint8Array | null = null;

    /** The value of the first object of {@link PdfBudget.firstOf}. */
    private first: PdfValue = { kind: "null" };

    /**
     * Starts a budget.
     * @param limits The limits.
     * @param now The clock, in milliseconds.
     */
    constructor(
        readonly limits: PdfLimits = pdfLimits,
        private readonly now: () => number = () => performance.now(),
    ) {
        this.deadline = now() + limits.deadline;
    }

    /** Counts a step of work and refuses the reading once its deadline has passed. */
    step(): void {
        if (++this.steps % stepsPerClockCheck === 0 && this.now() > this.deadline) {
            throw limit("The reading took longer than its deadline.");
        }
    }

    /**
     * Counts bytes gone over (compared, scanned) and reads the clock every 64 KiB of them.
     * @param count How many.
     */
    bytes(count: number): void {
        this.bytesSinceClock += count;
        if (this.bytesSinceClock >= 64 * 1024) {
            this.bytesSinceClock = 0;
            if (this.now() > this.deadline) {
                throw limit("The reading took longer than its deadline.");
            }
        }
    }

    /** Counts a cross-reference entry read (a step of work too). */
    xrefEntry(): void {
        if (++this.xrefEntries > this.limits.maxXrefEntries) {
            throw limit("Too many cross-reference entries.");
        }

        this.step();
    }

    /** Counts a value built in memory. */
    value(): void {
        if (++this.values > this.limits.maxValues) {
            throw limit("Too many values.");
        }

        this.memory(valueBytes);
    }

    /**
     * Counts inflated bytes.
     * @param bytes The bytes.
     */
    decoded(bytes: number): void {
        this.decodedBytes += bytes;
        if (this.decodedBytes > this.limits.maxDecodedBytes) {
            throw limit("Too many inflated bytes.");
        }

        this.memory(bytes);
    }

    /**
     * Counts the bytes of a string or a name about to be built (its token's length).
     * @param bytes The bytes.
     */
    strings(bytes: number): void {
        this.stringBytes += bytes;
        if (this.stringBytes > this.limits.maxStringBytes) {
            throw limit("Too many bytes of strings.");
        }

        this.memory(bytes);
    }

    /**
     * Counts cross-reference entries a reading keeps by number against the memory of the reading.
     * @param count How many.
     */
    entriesKept(count: number): void {
        this.memory(count * entryBytes);
    }

    /**
     * Counts offsets a reading keeps (four bytes each) against the memory of the reading.
     * @param count How many.
     */
    offsetsKept(count: number): void {
        this.memory(count * 4);
    }

    /**
     * Counts a reference a scan meets (review R3-W04): every one against {@link PdfLimits.maxReferences}, a number
     * counted for the first time against the memory of the reading.
     * @param first Whether the scan counts this number for the first time.
     */
    reference(first: boolean): void {
        if (++this.referenceCount > this.limits.maxReferences) {
            throw limit("Too many references.");
        }

        if (first) {
            this.memory(countBytes);
        }
    }

    /**
     * The value of the file's first object (whether viewers take the file as linearized: review R3-W03), read once per
     * reading.
     * @param file The file.
     * @param read Reads it.
     * @returns The value, or the null object when the file begins with no object.
     */
    firstObject(file: Uint8Array, read: () => PdfValue): PdfValue {
        if (file !== this.firstOf) {
            this.first = read();
            this.firstOf = file;
        }

        return this.first;
    }

    /**
     * Counts bytes the reading keeps against {@link PdfLimits.maxMemoryBytes}.
     * @param bytes The bytes.
     */
    private memory(bytes: number): void {
        this.memoryBytes += bytes;
        if (this.memoryBytes > this.limits.maxMemoryBytes) {
            throw limit("The reading keeps too much in memory.");
        }
    }

    /**
     * Finds an object an earlier reading built from the file at an offset, if a reading up to `length` would build the
     * same: it ended before that reading's end, and before its own reading's end unless both end at the same place (the
     * last token of an object ending exactly at the end may read longer in a longer part).
     * @param file The file.
     * @param offset The offset its entry names.
     * @param length The length of the reading.
     * @returns The object, or undefined.
     */
    findObject(file: Uint8Array, offset: number, length: number): PdfObject | undefined {
        const kept = file === this.objectsOf ? this.builtObjects.get(offset) : undefined;
        return kept !== undefined && kept.object.end <= length && (kept.object.end < kept.length || length === kept.length)
            ? kept.object
            : undefined;
    }

    /**
     * Keeps an object built from the file (not a stream whose length is a reference: another reading may resolve it to
     * another length).
     * @param file The file.
     * @param offset The offset its entry names.
     * @param length The length of the reading that built it.
     * @param object The object.
     */
    keepObject(file: Uint8Array, offset: number, length: number, object: PdfObject): void {
        if (object.isStream && entryOf(object.value, "Length")?.kind === "reference") {
            return;
        }

        if (file !== this.objectsOf) {
            this.builtObjects.clear();
            this.objectsOf = file;
        }

        this.builtObjects.set(offset, { object, length });
    }
}

/**
 * One value of the PDF syntax as a viewer reads it: names and strings decoded, numbers by their value, dictionaries
 * without duplicate keys. A string remembers where it lies in the data it was read from.
 */
export type PdfValue =
    | { readonly kind: "null" }
    | { readonly kind: "boolean"; readonly value: boolean }
    | { readonly kind: "number"; readonly value: number; readonly integer: boolean }
    | { readonly kind: "name"; readonly name: string }
    | { readonly kind: "string"; readonly bytes: Uint8Array; readonly start: number; readonly end: number }
    | { readonly kind: "reference"; readonly number: number; readonly generation: number }
    | { readonly kind: "array"; readonly items: readonly PdfValue[] }
    | { readonly kind: "dictionary"; readonly entries: ReadonlyMap<string, PdfValue> };

/** A number of the PDF syntax. */
type PdfNumber = Extract<PdfValue, { readonly kind: "number" }>;

/** The null object. */
export const nullValue: PdfValue = { kind: "null" };

/**
 * An entry of a dictionary.
 * @param value The dictionary.
 * @param key The key, without its slash.
 * @returns The value, or undefined when there is none (or the value is no dictionary).
 */
export function entryOf(value: PdfValue | undefined, key: string): PdfValue | undefined {
    return value?.kind === "dictionary" ? value.entries.get(key) : undefined;
}

/**
 * A name entry of a dictionary.
 * @param value The dictionary.
 * @param key The key.
 * @returns The decoded name, or null when the entry is absent or no name.
 */
export function nameAt(value: PdfValue | undefined, key: string): string | null {
    const found = entryOf(value, key);
    return found?.kind === "name" ? found.name : null;
}

/**
 * The integer a value holds: a number written without a decimal point.
 * @param value The value.
 * @returns The integer, or null.
 */
export function integerOf(value: PdfValue | undefined): number | null {
    return value?.kind === "number" && value.integer ? value.value : null;
}

/**
 * Compares two values as a viewer sees them (the server's `PdfValue.Same`): the same kind and content, strings by
 * their decoded bytes, numbers by value. Two absent values are the same. The depth is bounded by the parser's limit;
 * every value compared counts as a step of the reading (review R3-W02: the rules compared the same large values once
 * per revision, outside the deadline).
 * @param a One value.
 * @param b The other.
 * @param budget The budget of the reading.
 * @returns Whether they are the same.
 */
export function same(a: PdfValue | undefined, b: PdfValue | undefined, budget: PdfBudget): boolean {
    budget.step();
    if (a === b) {
        return true;
    }

    if (a === undefined || b === undefined || a.kind !== b.kind) {
        return false;
    }

    switch (a.kind) {
        case "null":
            return true;
        case "boolean":
            return a.value === (b as typeof a).value;
        case "number":
            return a.value === (b as typeof a).value;
        case "name":
            return a.name === (b as typeof a).name;
        case "string":
            budget.bytes(a.bytes.length);
            return sameBytes(a.bytes, (b as typeof a).bytes);
        case "reference":
            return a.number === (b as typeof a).number && a.generation === (b as typeof a).generation;
        case "array": {
            const items = (b as typeof a).items;
            return a.items.length === items.length && a.items.every((item, i) => same(item, items[i], budget));
        }
        case "dictionary": {
            const entries = (b as typeof a).entries;
            return a.entries.size === entries.size && [...a.entries].every(([key, value]) => same(value, entries.get(key), budget));
        }
    }
}

/**
 * Tells whether two byte arrays are equal.
 * @param a One.
 * @param b The other.
 * @returns True when they hold the same bytes.
 */
export function sameBytes(a: Uint8Array, b: Uint8Array): boolean {
    return a.length === b.length && a.every((byte, index) => byte === b[index]);
}

/**
 * The text of bytes read as Latin-1 (names and the bytes of strings).
 * @param bytes The bytes.
 * @returns The text.
 */
export function latin1(bytes: Uint8Array): string {
    let text = "";
    for (const byte of bytes) {
        text += String.fromCharCode(byte);
    }

    return text;
}

/** Called with the object number and the generation of a reference a value holds. */
type ReferenceSink = (number: number, generation: number) => void;

/**
 * Tells whether a byte is white space (NUL, tab, line feed, form feed, carriage return, space).
 * @param b The byte.
 * @returns Whether it is.
 */
function isWhite(b: number): boolean {
    return b === 0 || b === 9 || b === 10 || b === 12 || b === 13 || b === 32;
}

/** The delimiters of the PDF syntax: `( ) < > [ ] { } / %`. */
const delimiters = new Set([0x28, 0x29, 0x3c, 0x3e, 0x5b, 0x5d, 0x7b, 0x7d, 0x2f, 0x25]);

/**
 * Tells whether a byte is a hexadecimal digit.
 * @param b The byte.
 * @returns Whether it is.
 */
function isHexDigit(b: number): boolean {
    return (b >= 0x30 && b <= 0x39) || (b >= 0x41 && b <= 0x46) || (b >= 0x61 && b <= 0x66);
}

/**
 * The value of a hexadecimal digit.
 * @param b The digit.
 * @returns The value.
 */
function hexValue(b: number): number {
    return b <= 0x39 ? b - 0x30 : (b | 0x20) - 0x61 + 10;
}

/** The escapes of a literal string that stand for a control character: `\n \r \t \b \f`. */
const escapes = new Map([
    [0x6e, 0x0a],
    [0x72, 0x0d],
    [0x74, 0x09],
    [0x62, 0x08],
    [0x66, 0x0c],
]);

/** The longest number token (a real PDF writes at most a few dozen digits). */
const maxNumberLength = 40;

/** The longest word pdf.js reads: it gives up what it was reading at a longer one (review R6-A01). */
const maxWordLength = 128;

/** The kinds of tokens. */
type TokenKind =
    "end" | "number" | "name" | "string" | "hex" | "arrayOpen" | "arrayClose" | "dictionaryOpen" | "dictionaryClose" | "keyword";

/** A token: its kind and where it lies. */
interface Token {
    /** The kind. */
    readonly kind: TokenKind;
    /** The first byte. */
    readonly start: number;
    /** The byte after the last. */
    readonly end: number;
}

/** An open array or dictionary of {@link PdfParser.readValue}. */
interface Frame {
    /** Whether it is a dictionary. */
    readonly dictionary: boolean;
    /** The items of an array being built. */
    readonly items: PdfValue[] | null;
    /** The entries of a dictionary being built. */
    readonly entries: Map<string, PdfValue> | null;
    /** Whether a dictionary's key was read and its value is next. */
    hasKey: boolean;
    /** The key whose value is next. */
    key: string;
    /** The items delivered so far. */
    count: number;
}

/** Where a stream's data lies, as {@link PdfParser.readObjectEnd} found it. */
interface ObjectEnd {
    /** Whether the object is a stream. */
    readonly isStream: boolean;
    /** The start of the stream's data, or -1. */
    readonly dataStart: number;
    /** The length of the stream's data. */
    readonly dataLength: number;
}

/**
 * Reads the PDF syntax from a range of bytes without recursion (the server's `PdfParser`): nesting is kept on a stack
 * of its own bounded by the depth limit, names and strings are decoded, a dictionary with a key twice is refused (a
 * viewer would take one of them, the check the other), and every token counts against the deadline.
 */
export class PdfParser {
    /** The position. */
    position: number;

    /**
     * Whether a comment holding `startxref` is refused (what follows a signed version, review R6-V01): a reader that
     * searches the file backwards for the keyword, as many viewers do, would take the one in the comment and follow it
     * to a revision the check never saw.
     */
    refusesStartxrefInComments = false;

    /**
     * Creates a parser.
     * @param data The data.
     * @param start Where reading starts.
     * @param end Where the data to read ends.
     * @param budget The budget of the reading.
     */
    constructor(
        readonly data: Uint8Array,
        start: number,
        readonly end: number,
        private readonly budget: PdfBudget,
    ) {
        this.position = start;
    }

    /** Skips white space and comments. */
    skipBlank(): void {
        while (this.position < this.end) {
            const b = this.byte(this.position);
            if (isWhite(b)) {
                this.position++;
            } else if (b === 0x25) {
                const comment = this.position;
                while (this.position < this.end && this.byte(this.position) !== 0x0d && this.byte(this.position) !== 0x0a) {
                    this.position++;
                }

                if (this.refusesStartxrefInComments && indexOf(this.data, "startxref", comment, this.position) >= 0) {
                    throw malformed("A comment holds startxref: a reader searching for it would take another revision.");
                }
            } else {
                return;
            }
        }
    }

    /**
     * Tells whether only white space and comments are left.
     * @returns Whether they are.
     */
    atEnd(): boolean {
        this.skipBlank();
        return this.position >= this.end;
    }

    /**
     * Reads the header of an indirect object (`12 0 obj`), else leaves the position as it was.
     * @returns The number and generation, or null.
     */
    tryReadObjectHeader(): { readonly number: number; readonly generation: number } | null {
        const at = this.position;
        const number = this.tryReadInteger();
        const generation = number !== null && number >= 0 ? this.tryReadInteger() : null;
        if (
            number !== null &&
            number >= 0 &&
            generation !== null &&
            generation >= 0 &&
            generation <= 0xffff &&
            this.tryReadKeyword("obj")
        ) {
            return { number, generation };
        }

        this.position = at;
        return null;
    }

    /**
     * Reads an integer token, else leaves the position as it was.
     * @returns The integer, or null.
     */
    tryReadInteger(): number | null {
        const at = this.position;
        const token = this.next();
        if (token.kind === "number") {
            const value = this.parseNumber(token);
            if (value.integer) {
                return value.value;
            }
        }

        this.position = at;
        return null;
    }

    /**
     * Reads a number token of any form (`1`, `1.`, `+1.0`), else leaves the position as it was.
     * @returns Its value, or null.
     */
    tryReadNumber(): number | null {
        const at = this.position;
        const token = this.next();
        if (token.kind === "number") {
            return this.parseNumber(token).value;
        }

        this.position = at;
        return null;
    }

    /**
     * Reads an integer token that must be there.
     * @returns The integer.
     */
    readInteger(): number {
        const value = this.tryReadInteger();
        if (value === null) {
            throw malformed("An integer was expected.");
        }

        return value;
    }

    /**
     * Reads a keyword, else leaves the position as it was.
     * @param keyword The keyword (ASCII).
     * @returns Whether it was there.
     */
    tryReadKeyword(keyword: string): boolean {
        const at = this.position;
        const token = this.next();
        if (token.kind === "keyword" && this.is(token, keyword)) {
            return true;
        }

        this.position = at;
        return false;
    }

    /**
     * Reads a keyword that must be there.
     * @param keyword The keyword.
     */
    expectKeyword(keyword: string): void {
        if (!this.tryReadKeyword(keyword)) {
            throw malformed("A keyword was expected.");
        }
    }

    /**
     * Reads one value; references (`12 0 R`) are recognized in every position and reported.
     * @param build Whether to build the value; otherwise it is only checked and scanned.
     * @param references Called with the object number and generation of every reference.
     * @returns The value (the null object when not built).
     */
    readValue(build: boolean, references?: ReferenceSink): PdfValue {
        const stack: Frame[] = [];
        for (;;) {
            this.budget.step();
            const token = this.next();
            const top = stack.at(-1);
            if (top?.dictionary && !top.hasKey) {
                if (token.kind === "dictionaryClose") {
                    stack.pop();
                    const closed = this.deliver(
                        stack,
                        build && top.entries ? { kind: "dictionary", entries: top.entries } : nullValue,
                        build,
                    );
                    if (closed) {
                        return closed;
                    }

                    continue;
                }

                if (token.kind !== "name") {
                    throw malformed("A dictionary key must be a name.");
                }

                top.hasKey = true;
                if (build) {
                    top.key = this.decodeName(token);
                    if (top.entries?.has(top.key)) {
                        throw malformed("A dictionary holds a key twice.");
                    }
                }

                continue;
            }

            let value: PdfValue;
            switch (token.kind) {
                case "arrayOpen":
                case "dictionaryOpen":
                    if (stack.length >= this.budget.limits.maxDepth) {
                        throw limit("Arrays and dictionaries nest too deep.");
                    }

                    stack.push({
                        dictionary: token.kind === "dictionaryOpen",
                        items: build && token.kind === "arrayOpen" ? [] : null,
                        entries: build && token.kind === "dictionaryOpen" ? new Map() : null,
                        hasKey: false,
                        key: "",
                        count: 0,
                    });
                    continue;
                case "arrayClose":
                    if (top === undefined || top.dictionary) {
                        throw malformed("An unexpected token.");
                    }

                    stack.pop();
                    value = build && top.items ? { kind: "array", items: top.items } : nullValue;
                    break;
                case "name":
                    value = build ? { kind: "name", name: this.decodeName(token) } : nullValue;
                    break;
                case "number":
                    value = this.readNumberOrReference(token, references);
                    break;
                case "string":
                    value = build ? { kind: "string", bytes: this.decodeLiteral(token), start: token.start, end: token.end } : nullValue;
                    break;
                case "hex":
                    value = build ? { kind: "string", bytes: this.decodeHex(token), start: token.start, end: token.end } : nullValue;
                    break;
                case "keyword":
                    if (this.is(token, "true") || this.is(token, "false")) {
                        value = { kind: "boolean", value: this.is(token, "true") };
                    } else if (this.is(token, "null")) {
                        value = nullValue;
                    } else {
                        throw malformed("An unexpected token.");
                    }

                    break;
                case "end":
                    throw malformed("The data ends inside a value.");
                default:
                    throw malformed("An unexpected token.");
            }

            const result = this.deliver(stack, value, build);
            if (result) {
                return result;
            }
        }
    }

    /**
     * Reads what follows the value of an indirect object: `endobj`, or a stream with its data and then
     * `endstream endobj`. The data is found by its length, never by searching for `endstream`, so nothing inside the
     * data is ever read as an object.
     * @param length The stream's length, resolved from its dictionary's /Length.
     * @returns Whether it is a stream and where its data lies.
     */
    readObjectEnd(length: () => number): ObjectEnd {
        if (this.tryReadKeyword("endobj")) {
            return { isStream: false, dataStart: -1, dataLength: 0 };
        }

        if (!this.tryReadKeyword("stream")) {
            throw malformed("An object ends without endobj.");
        }

        // The keyword "stream" is followed by CR LF or LF (a lone CR is tolerated), then the data.
        let at = this.position;
        if (at < this.end && this.byte(at) === 0x0d) {
            at++;
        }

        if (at < this.end && this.byte(at) === 0x0a) {
            at++;
        }

        if (at === this.position) {
            throw malformed("The keyword stream is not followed by an end of line.");
        }

        const count = length();
        if (count < 0 || count > this.end - at) {
            throw malformed("A stream's length goes past the data.");
        }

        this.position = at + count;
        this.expectKeyword("endstream");
        this.expectKeyword("endobj");
        return { isStream: true, dataStart: at, dataLength: count };
    }

    /**
     * Checks the next tokens as pdf.js reads them ahead (review R6-A01): its parser holds two tokens, so it reads what
     * follows a trailer or the `endobj` of an object together with it, and a token it cannot read there — a closing
     * parenthesis nothing opened, a sign or a point before anything it does not take for the number 0
     * ({@link PdfParser.readNumberAhead}), a word of more than 128 characters — makes it give up what it was reading: with
     * the catalog, the page tree or a cross-reference section, the whole cross-reference. The tokens end where its lexer
     * ends them, which is not always where this parser does (review R6-B03). The position stays.
     * @param tokens How many tokens it reads ahead.
     */
    checkReadAhead(tokens: number): void {
        const at = this.position;
        for (let k = 0; k < tokens; k++) {
            this.budget.step();
            this.skipBlank();
            this.readAhead();
        }

        this.position = at;
    }

    /** Moves past one token as pdf.js reads it ({@link PdfParser.checkReadAhead}). */
    private readAhead(): void {
        if (this.position >= this.end) {
            return;
        }

        const b = this.byte(this.position);
        if (b === 0x29) {
            throw malformed("A parenthesis follows an object or a trailer: pdf.js gives up what it was reading.");
        }

        if (b === 0x28) {
            let depth = 0;
            do {
                const c = this.byte(this.position++);
                this.position += c === 0x5c ? 1 : 0;
                depth += c === 0x28 ? 1 : c === 0x29 ? -1 : 0;
            } while (depth > 0 && this.position < this.end);
        } else if (b === 0x3c && this.byte(this.position + 1) !== 0x3c) {
            while (this.position < this.end && this.byte(this.position++) !== 0x3e) {
                // A hexadecimal string, whatever it holds.
            }
        } else if (b === 0x3c || b === 0x3e) {
            this.position += this.byte(this.position + 1) === b ? 2 : 1;
        } else if (delimiters.has(b)) {
            this.position++;
            if (b === 0x2f) {
                this.skipRegular();
            }
        } else if (b === 0x2b || b === 0x2d || b === 0x2e || isDigit(b)) {
            this.readNumberAhead(b);
        } else {
            this.readWordAhead(b);
        }
    }

    /**
     * Moves past a number as `Lexer.getNumber` of pdf.js 6.5 reads it ({@link PdfParser.checkReadAhead}, review R6-B03; the
     * server's `PdfParser.ReadNumberAhead`): a sign (`-`, `--` or `+`), line breaks after it, a point, then a digit.
     * Without the digit it reads 0 before a space, a tab, a line break, `(`, `<` or the end of the file, and gives up
     * before anything else, a NUL, a form feed and the other delimiters included. After the digit it passes over digits,
     * minus signs and one point; whatever stands there is the next token (`1.2.x` is `1.2` and a broken `.x`).
     * @param first Its first byte.
     */
    private readNumberAhead(first: number): void {
        /**
         * The byte at the position.
         * @returns The byte, or -1 at the end of the data read.
         */
        const next = () => (this.position < this.end ? this.byte(this.position) : -1);
        if (first === 0x2b || first === 0x2d) {
            this.position++;
            if (first === 0x2d && next() === 0x2d) {
                this.position++;
            }

            while (next() === 0x0a || next() === 0x0d) {
                this.position++;
            }
        }

        let point = next() === 0x2e;
        this.position += point ? 1 : 0;
        const digit = next();
        if (!isDigit(digit)) {
            // A part read that ends before the file does says nothing of what a viewer finds next: refused.
            const zero = digit < 0 ? this.end === this.data.length : [0x20, 0x09, 0x0a, 0x0d, 0x28, 0x3c].includes(digit);
            if (!zero) {
                throw malformed("A broken number follows an object or a trailer: pdf.js gives up what it was reading.");
            }

            return;
        }

        for (let b = digit; isDigit(b) || b === 0x2d || (b === 0x2e && !point); b = next()) {
            point ||= b === 0x2e;
            this.position++;
        }
    }

    /**
     * Moves past a word as pdf.js reads it ({@link PdfParser.checkReadAhead}): a control or non-ASCII byte before a
     * printable one is a word of its own.
     * @param first Its first byte.
     */
    private readWordAhead(first: number): void {
        const start = this.position;
        const second = start + 1 < this.end ? this.byte(start + 1) : -1;
        if ((first < 0x20 || first > 0x7f) && second >= 0x20 && second <= 0x7f) {
            this.position++;
            return;
        }

        this.skipRegular();
        if (this.position - start > maxWordLength) {
            throw malformed("A word too long follows an object or a trailer: pdf.js gives up what it was reading.");
        }
    }

    /**
     * A byte of the data.
     * @param at Its position.
     * @returns The byte, or -1 outside the data.
     */
    private byte(at: number): number {
        return this.data[at] ?? -1;
    }

    /**
     * Hands a finished value to the container on the top of the stack.
     * @param stack The open containers.
     * @param value The value.
     * @param build Whether values are built.
     * @returns The value when it is the outermost one, else null.
     */
    private deliver(stack: Frame[], value: PdfValue, build: boolean): PdfValue | null {
        if (build) {
            this.budget.value();
        }

        const top = stack.at(-1);
        if (top === undefined) {
            return value;
        }

        if (build && ++top.count > this.budget.limits.maxContainerItems) {
            throw limit("An array or dictionary holds too many items.");
        }

        if (top.dictionary) {
            top.entries?.set(top.key, value);
            top.hasKey = false;
            top.key = "";
        } else {
            top.items?.push(value);
        }

        return null;
    }

    /**
     * Reads a number, or the reference it starts (`12 0 R`).
     * @param token The number token.
     * @param references Called with the object numbers of references.
     * @returns The number or the reference.
     */
    private readNumberOrReference(token: Token, references?: ReferenceSink): PdfValue {
        const number = this.parseNumber(token);
        if (number.integer && number.value >= 0) {
            const after = this.position;
            const generation = this.tryReadInteger();
            if (generation !== null && generation >= 0 && generation <= 0xffff && this.tryReadKeyword("R")) {
                references?.(number.value, generation);
                return { kind: "reference", number: number.value, generation };
            }

            this.position = after;
        }

        return number;
    }

    /**
     * Reads the next token.
     * @returns The token.
     */
    private next(): Token {
        this.skipBlank();
        const from = this.position;
        if (from >= this.end) {
            return { kind: "end", start: from, end: from };
        }

        const b = this.byte(from);
        const following = from + 1 < this.end ? this.byte(from + 1) : -1;
        let kind: TokenKind;
        if (b === 0x5b) {
            this.position++;
            kind = "arrayOpen";
        } else if (b === 0x5d) {
            this.position++;
            kind = "arrayClose";
        } else if (b === 0x3c && following === 0x3c) {
            this.position += 2;
            kind = "dictionaryOpen";
        } else if (b === 0x3e && following === 0x3e) {
            this.position += 2;
            kind = "dictionaryClose";
        } else if (b === 0x3c) {
            this.skipHex();
            kind = "hex";
        } else if (b === 0x28) {
            this.skipLiteral();
            kind = "string";
        } else if (b === 0x2f) {
            this.position++;
            this.skipRegular();
            kind = "name";
        } else if (b === 0x29 || b === 0x3e || b === 0x7b || b === 0x7d) {
            throw malformed("An unexpected delimiter.");
        } else {
            this.skipRegular();
            kind = b === 0x2b || b === 0x2d || b === 0x2e || (b >= 0x30 && b <= 0x39) ? "number" : "keyword";
        }

        return { kind, start: from, end: this.position };
    }

    /** Moves past a run of regular characters. */
    private skipRegular(): void {
        while (this.position < this.end && !isWhite(this.byte(this.position)) && !delimiters.has(this.byte(this.position))) {
            this.position++;
        }
    }

    /** Moves past a hexadecimal string, checking its characters. */
    private skipHex(): void {
        this.position++;
        while (this.position < this.end && this.byte(this.position) !== 0x3e) {
            const b = this.byte(this.position);
            if (!isWhite(b) && !isHexDigit(b)) {
                throw malformed("A hexadecimal string holds another character.");
            }

            this.position++;
        }

        if (this.position >= this.end) {
            throw malformed("A hexadecimal string does not end.");
        }

        this.position++;
    }

    /** Moves past a literal string: balanced parentheses, escapes. */
    private skipLiteral(): void {
        let depth = 0;
        while (this.position < this.end) {
            const b = this.byte(this.position++);
            if (b === 0x5c) {
                this.position++;
            } else if (b === 0x28) {
                depth++;
            } else if (b === 0x29 && --depth === 0) {
                return;
            }
        }

        throw malformed("A literal string does not end.");
    }

    /**
     * Tells whether a token is the given keyword.
     * @param token The token.
     * @param keyword The keyword.
     * @returns Whether it is.
     */
    private is(token: Token, keyword: string): boolean {
        if (token.end - token.start !== keyword.length) {
            return false;
        }

        for (let i = 0; i < keyword.length; i++) {
            if (this.byte(token.start + i) !== keyword.charCodeAt(i)) {
                return false;
            }
        }

        return true;
    }

    /**
     * Parses a number token: an optional sign, digits and at most one decimal point.
     * @param token The token.
     * @returns The number.
     */
    private parseNumber(token: Token): PdfNumber {
        if (token.end - token.start > maxNumberLength) {
            throw malformed("A number is too long.");
        }

        let digits = 0;
        let points = 0;
        let text = "";
        for (let at = token.start; at < token.end; at++) {
            const c = this.byte(at);
            if (c >= 0x30 && c <= 0x39) {
                digits++;
            } else if (c === 0x2e) {
                points++;
            } else if (at > token.start || (c !== 0x2b && c !== 0x2d)) {
                throw malformed("A number holds another character.");
            }

            text += String.fromCharCode(c);
        }

        const value = Number(text);
        if (digits === 0 || points > 1 || !Number.isFinite(value)) {
            throw malformed("A number cannot be read.");
        }

        return { kind: "number", value, integer: points === 0 && Number.isSafeInteger(value) };
    }

    /**
     * Decodes a name token: `#xx` stands for the byte of two hexadecimal digits, so `/Pag#65` is `/Page` as for every
     * viewer.
     * @param token The token.
     * @returns The name, each byte as a Latin-1 character.
     */
    private decodeName(token: Token): string {
        this.budget.strings(token.end - token.start);
        let name = "";
        for (let at = token.start + 1; at < token.end; at++) {
            const b = this.byte(at);
            if (b !== 0x23) {
                name += String.fromCharCode(b);
                continue;
            }

            const high = this.byte(at + 1);
            const low = this.byte(at + 2);
            if (at + 2 >= token.end || !isHexDigit(high) || !isHexDigit(low)) {
                throw malformed("A name holds a broken # escape.");
            }

            const value = (hexValue(high) << 4) | hexValue(low);
            if (value === 0) {
                throw malformed("A name holds a NUL byte.");
            }

            name += String.fromCharCode(value);
            at += 2;
        }

        return name;
    }

    /**
     * Decodes a literal string: escapes, octal codes, line continuations, ends of line read as a line feed.
     * @param token The token.
     * @returns The bytes.
     */
    private decodeLiteral(token: Token): Uint8Array {
        this.budget.strings(token.end - token.start);
        const bytes = new Uint8Array(Math.max(token.end - token.start - 2, 0));
        let length = 0;
        const last = token.end - 1;
        let at = token.start + 1;
        while (at < last) {
            const b = this.byte(at++);
            if (b === 0x0d) {
                if (at < last && this.byte(at) === 0x0a) {
                    at++;
                }

                bytes[length++] = 0x0a;
                continue;
            }

            if (b !== 0x5c) {
                bytes[length++] = b;
                continue;
            }

            const e = this.byte(at++);
            const escaped = escapes.get(e);
            if (escaped !== undefined) {
                bytes[length++] = escaped;
            } else if (e === 0x0d) {
                if (at < last && this.byte(at) === 0x0a) {
                    at++;
                }
            } else if (e === 0x0a) {
                // A line continuation.
            } else if (e >= 0x30 && e <= 0x37) {
                let code = e - 0x30;
                for (let digits = 1; digits < 3 && at < last && this.byte(at) >= 0x30 && this.byte(at) <= 0x37; digits++) {
                    code = code * 8 + (this.byte(at++) - 0x30);
                }

                bytes[length++] = code & 0xff;
            } else {
                bytes[length++] = e;
            }
        }

        return length === bytes.length ? bytes : bytes.slice(0, length);
    }

    /**
     * Decodes a hexadecimal string; a missing last digit is zero.
     * @param token The token.
     * @returns The bytes.
     */
    private decodeHex(token: Token): Uint8Array {
        this.budget.strings(token.end - token.start);
        const bytes: number[] = [];
        let high = -1;
        for (let at = token.start + 1; at < token.end - 1; at++) {
            const b = this.byte(at);
            if (isWhite(b)) {
                continue;
            }

            if (high < 0) {
                high = hexValue(b);
            } else {
                bytes.push((high << 4) | hexValue(b));
                high = -1;
            }
        }

        if (high >= 0) {
            bytes.push(high << 4);
        }

        return Uint8Array.from(bytes);
    }
}

/**
 * One indirect object: its number, generation and value, and where it lies (its header in the file, or its place
 * inside an object stream).
 */
export interface PdfObject {
    /** The object number. */
    readonly number: number;
    /** The generation. */
    readonly generation: number;
    /** The value (a stream's dictionary for a stream). */
    readonly value: PdfValue;
    /** The offset of its header in the file, or -1 inside an object stream. */
    readonly offset: number;
    /** Where it ends in the file (after `endobj` when built, after its value when scanned), or -1 inside an object stream. */
    readonly end: number;
    /** Whether it is a stream. */
    readonly isStream: boolean;
    /** Where a stream's data starts in the file. */
    readonly dataStart: number;
    /** The length of a stream's data. */
    readonly dataLength: number;
    /** The number of the object stream holding it, or -1. */
    readonly container: number;
    /** Its index inside the object stream holding it, or -1. */
    readonly index: number;
}

/**
 * The /Type of an object.
 * @param object The object.
 * @returns The decoded name, or null.
 */
export function typeOf(object: PdfObject): string | null {
    return nameAt(object.value, "Type");
}

/**
 * Reads an indirect object at the parser's position: `12 0 obj`, the value and, when the value is built, `endobj` or
 * the stream with its data (found by its length).
 * @param parser The parser, at the object's header.
 * @param build Whether to build the value; otherwise only its references are scanned and the end is not read (the
 * object then ends after its value).
 * @param references Called with the numbers the object refers to.
 * @param length Resolves a stream's /Length.
 * @returns The object.
 */
function readObject(
    parser: PdfParser,
    build: boolean,
    references: ReferenceSink | undefined,
    length: (value: PdfValue | undefined) => number,
): PdfObject {
    parser.skipBlank();
    const offset = parser.position;
    const header = parser.tryReadObjectHeader();
    if (header === null) {
        throw malformed("No object header where the cross-reference points.");
    }

    const value = parser.readValue(build, references);
    const base = {
        ...header,
        value,
        offset,
        end: parser.position,
        isStream: false,
        dataStart: -1,
        dataLength: 0,
        container: -1,
        index: -1,
    };
    if (!build) {
        return base;
    }

    const ending = parser.readObjectEnd(() => {
        if (value.kind !== "dictionary") {
            throw malformed("A stream without a dictionary.");
        }

        return length(value.entries.get("Length"));
    });
    return { ...base, ...ending, end: parser.position };
}

/**
 * A stream length that must be written in the stream's dictionary.
 * @param value The /Length value.
 * @returns The length.
 */
function directLength(value: PdfValue | undefined): number {
    const length = integerOf(value);
    if (length === null) {
        throw malformed("A stream's /Length is no integer.");
    }

    return length;
}

/**
 * Inflates zlib data with the browser's `DecompressionStream`, within the limits.
 * @param data The compressed bytes.
 * @param budget The budget of the reading.
 * @returns The inflated bytes.
 */
async function inflate(data: Uint8Array<ArrayBuffer>, budget: PdfBudget): Promise<Uint8Array> {
    const decompression = new DecompressionStream("deflate");
    const writer = decompression.writable.getWriter();
    // A rejection here is the reader's to report (broken data) or comes from cancelling it.
    writer.write(data).then(
        () => writer.close().catch(() => undefined),
        () => undefined,
    );
    const reader = decompression.readable.getReader();
    const chunks: Uint8Array[] = [];
    let total = 0;
    try {
        for (;;) {
            budget.step();
            let chunk: ReadableStreamReadResult<Uint8Array>;
            try {
                chunk = await reader.read();
            } catch {
                throw malformed("A stream's compressed data is broken.");
            }

            if (chunk.done) {
                break;
            }

            total += chunk.value.length;
            if (total > budget.limits.maxStreamBytes) {
                throw limit("A stream inflates beyond its limit.");
            }

            budget.decoded(chunk.value.length);
            chunks.push(chunk.value);
        }
    } catch (error) {
        await reader.cancel().catch(() => undefined);
        throw error;
    }

    const inflated = new Uint8Array(total);
    let at = 0;
    for (const chunk of chunks) {
        inflated.set(chunk, at);
        at += chunk.length;
    }

    return inflated;
}

/**
 * Reads an integer decoding parameter.
 * @param value The value, or undefined.
 * @param fallback The value when absent.
 * @returns The integer.
 */
function parameter(value: PdfValue | undefined, fallback: number): number {
    if (value === undefined) {
        return fallback;
    }

    const number = integerOf(value);
    if (number === null) {
        throw malformed("A decoding parameter is no integer.");
    }

    return number;
}

/**
 * The Paeth predictor of PNG.
 * @param left The byte on the left.
 * @param up The byte above.
 * @param corner The byte above on the left.
 * @returns The prediction.
 */
function paeth(left: number, up: number, corner: number): number {
    const p = left + up - corner;
    const [pa, pb, pc] = [Math.abs(p - left), Math.abs(p - up), Math.abs(p - corner)];
    if (pa <= pb && pa <= pc) {
        return left;
    }

    return pb <= pc ? up : corner;
}

/**
 * Reverses a PNG predictor of one byte per sample; no predictor leaves the data as it is.
 * @param data The predicted rows, each with its filter byte.
 * @param parameters The decoding parameters.
 * @returns The plain rows.
 */
function unpredict(data: Uint8Array, parameters: PdfValue): Uint8Array {
    const predictor = parameter(entryOf(parameters, "Predictor"), 1);
    if (predictor === 1) {
        return data;
    }

    const columns = parameter(entryOf(parameters, "Columns"), 1);
    if (
        predictor < 10 ||
        predictor > 15 ||
        parameter(entryOf(parameters, "Colors"), 1) !== 1 ||
        parameter(entryOf(parameters, "BitsPerComponent"), 8) !== 8 ||
        columns <= 0 ||
        columns > 1024 ||
        data.length % (columns + 1) !== 0
    ) {
        throw malformed("A stream has a predictor the reader does not read.");
    }

    const rows = data.length / (columns + 1);
    const plain = new Uint8Array(rows * columns);
    for (let r = 0; r < rows; r++) {
        const filter = data[r * (columns + 1)] ?? 0;
        if (filter > 4) {
            throw malformed("A stream has a broken predictor row.");
        }

        for (let c = 0; c < columns; c++) {
            const raw = data[r * (columns + 1) + 1 + c] ?? 0;
            const left = c > 0 ? (plain[r * columns + c - 1] ?? 0) : 0;
            const up = r > 0 ? (plain[(r - 1) * columns + c] ?? 0) : 0;
            const corner = r > 0 && c > 0 ? (plain[(r - 1) * columns + c - 1] ?? 0) : 0;
            const predicted = [0, left, up, Math.floor((left + up) / 2), paeth(left, up, corner)][filter] ?? 0;
            plain[r * columns + c] = (raw + predicted) & 0xff;
        }
    }

    return plain;
}

/**
 * Decodes the data of an object or cross-reference stream: no filter or Flate, with the PNG predictors
 * cross-reference streams use (the server's `PdfStreams`). A stream decoded before in the same reading is taken again.
 *
 * A dictionary two viewers decode differently is refused (review R6-Z01): the keys /F and /DP (and /BPC of the
 * parameters), which pdf.js takes before /Filter, /DecodeParms and /BitsPerComponent — and /F names the data of another
 * file for the others —, and parameters in an array for a filter that is a name or the other way round, which pdf.js
 * ignores.
 * @param data The file.
 * @param start The start of the stream's data.
 * @param length The length of the stream's data.
 * @param dictionary The stream's dictionary.
 * @param budget The budget of the reading.
 * @returns The decoded bytes.
 */
export async function decode(
    data: Uint8Array,
    start: number,
    length: number,
    dictionary: PdfValue,
    budget: PdfBudget,
): Promise<Uint8Array> {
    const key = `${start}:${length}`;
    const known = budget.decodedStreams.get(key);
    if (known) {
        return known;
    }

    if (entryOf(dictionary, "F") !== undefined || entryOf(dictionary, "DP") !== undefined) {
        throw malformed("A stream names its data or parameters in a way viewers read differently.");
    }

    const filters = entryOf(dictionary, "Filter");
    let filter: string | null;
    if (filters === undefined || (filters.kind === "array" && filters.items.length === 0)) {
        filter = null;
    } else if (filters.kind === "name") {
        filter = filters.name;
    } else if (filters.kind === "array" && filters.items.length === 1 && filters.items[0]?.kind === "name") {
        filter = filters.items[0].name;
    } else {
        throw malformed("A stream has filters the reader does not read.");
    }

    const given = entryOf(dictionary, "DecodeParms");
    let parameters: PdfValue | null;
    if (given === undefined || given.kind === "null" || (given.kind === "array" && given.items.length === 0)) {
        parameters = null;
    } else if (given.kind === "dictionary") {
        parameters = given;
    } else if (
        given.kind === "array" &&
        given.items.length === 1 &&
        (given.items[0]?.kind === "dictionary" || given.items[0]?.kind === "null")
    ) {
        parameters = given.items[0].kind === "dictionary" ? given.items[0] : null;
    } else {
        throw malformed("A stream has decoding parameters the reader does not read.");
    }

    if (parameters !== null && (entryOf(parameters, "BPC") !== undefined || (filters?.kind === "array") !== (given?.kind === "array"))) {
        throw malformed("A stream has decoding parameters viewers read differently.");
    }

    let decoded: Uint8Array;
    if (filter === null) {
        budget.decoded(length);
        decoded = data.slice(start, start + length);
    } else if (filter === "FlateDecode") {
        decoded = await inflate(data.slice(start, start + length), budget);
    } else {
        throw malformed("A stream has a filter the reader does not read.");
    }

    const plain = parameters === null ? decoded : unpredict(decoded, parameters);
    budget.decodedStreams.set(key, plain);
    return plain;
}

/**
 * The objects of an object stream: the decoded data with its header of number–offset pairs. Each object is read
 * from its own slot, which must hold exactly one value. An object stream has generation 0 (ISO 32000-2 §7.5.8.3: an
 * entry of type 2 names its number alone; review R6-Z01): pdf.js asks for generation 0, finds another one, rebuilds the
 * cross-reference from the text of the file and shows objects no check saw.
 *
 * pdf.js reads the header and every slot of an object stream it opens, also those no entry names, and gives the whole
 * stream up when one of them cannot be read (review R6-A01). So {@link PdfFile} reads every slot of every object stream
 * an entry names, {@link PdfUpdate} every one of the update's, and only white space may stand between the header's last
 * pair and the first object, which pdf.js reads ahead with the header.
 *
 * An /Extends entry decides nothing (review R6-D02, the server's `PdfObjectStream`: the Adobe PDF Library writes it,
 * and the reader refused every such file): pdf.js, PDFium, poppler, MuPDF and qpdf never follow it, since an object is
 * found only through the entry that names its stream and its index there. So the reader does not follow it either, and
 * an object stream holds an object only where an entry says; the reference itself counts like any other of the
 * stream's dictionary (its generation, and that no update adds the number it names as a new object).
 */
class PdfObjectStream {
    /**
     * Creates the object stream.
     * @param container Its number.
     * @param data The decoded data.
     * @param first The offset of the first object (/First).
     * @param pairs The object numbers and their offsets after `first`, in ascending offsets.
     * @param budget The budget of the reading.
     */
    private constructor(
        readonly container: number,
        private readonly data: Uint8Array,
        private readonly first: number,
        private readonly pairs: readonly (readonly [number, number])[],
        private readonly budget: PdfBudget,
    ) {}

    /** The objects built so far, by index: each slot is built once (review R3-V01). */
    private readonly built = new Map<number, PdfObject>();

    /** How many objects it holds. */
    get count(): number {
        return this.pairs.length;
    }

    /**
     * Decodes an object stream and reads its header.
     * @param file The file.
     * @param container The object stream, read with its data.
     * @param budget The budget of the reading.
     * @returns The object stream.
     */
    static async open(file: Uint8Array, container: PdfObject, budget: PdfBudget): Promise<PdfObjectStream> {
        if (container.generation !== 0) {
            throw malformed("An object stream of a generation other than 0.");
        }

        const count = integerOf(entryOf(container.value, "N"));
        const first = integerOf(entryOf(container.value, "First"));
        if (
            !container.isStream ||
            typeOf(container) !== "ObjStm" ||
            count === null ||
            count < 0 ||
            count > budget.limits.maxObjects ||
            first === null ||
            first < 0
        ) {
            throw malformed("An object stream without a valid /N and /First.");
        }

        const data = await decode(file, container.dataStart, container.dataLength, container.value, budget);
        if (first > data.length) {
            throw malformed("An object stream is shorter than its /First.");
        }

        // Each pair of the header takes at least four bytes ("0 0 "), so /N cannot claim more pairs than its header holds
        // (review R3-W04, the server's `PdfObjectStream.Open`).
        if (count * 4 > first + 1) {
            throw malformed("An object stream's /N is larger than its header.");
        }

        budget.offsetsKept(count * 2);
        const parser = new PdfParser(data, 0, first, budget);
        const pairs: (readonly [number, number])[] = [];
        for (let i = 0; i < count; i++) {
            budget.step();
            const number = parser.readInteger();
            const offset = parser.readInteger();
            if (number < 0 || offset < 0 || first + offset > data.length || (i > 0 && offset <= (pairs[i - 1]?.[1] ?? -1))) {
                throw malformed("An object stream's header is out of order or out of range.");
            }

            pairs.push([number, offset]);
        }

        for (let at = parser.position; at < first + (pairs[0]?.[1] ?? 0); at++) {
            budget.step();
            if (!isWhite(data[at] ?? -1)) {
                throw malformed("An object stream holds something between its header and its first object.");
            }
        }

        return new PdfObjectStream(container.number, data, first, pairs, budget);
    }

    /**
     * The number of the object at an index.
     * @param index The index.
     * @returns The object number, or -1 outside the stream.
     */
    numberAt(index: number): number {
        return this.pairs[index]?.[0] ?? -1;
    }

    /**
     * Reads the object at an index: exactly one value in its slot.
     * @param index The index.
     * @param build Whether to build the value.
     * @param references Called with the numbers it refers to.
     * @returns The object.
     */
    read(index: number, build: boolean, references?: ReferenceSink): PdfObject {
        const known = build ? this.built.get(index) : undefined;
        if (known !== undefined) {
            return known;
        }

        const pair = this.pairs[index];
        if (pair === undefined) {
            throw malformed("An index outside the object stream.");
        }

        const start = this.first + pair[1];
        const next = this.pairs[index + 1];
        const end = next === undefined ? this.data.length : this.first + next[1];
        const parser = new PdfParser(this.data, start, end, this.budget);
        const value = parser.readValue(build, references);
        if (!parser.atEnd()) {
            throw malformed("An object stream's slot holds more than one value.");
        }

        const found: PdfObject = {
            number: pair[0],
            generation: 0,
            value,
            offset: -1,
            end: -1,
            isStream: false,
            dataStart: -1,
            dataLength: 0,
            container: this.container,
            index,
        };
        if (build) {
            this.built.set(index, found);
        }

        return found;
    }
}

/**
 * One entry of a cross-reference section: free (type 0), an object in the file (type 1: its offset and generation) or
 * in an object stream (type 2: the stream's number and the index in it).
 */
export interface PdfXrefEntry {
    /** The type: 0, 1 or 2. */
    readonly type: number;
    /**
     * The offset (type 1) or the object stream's number (type 2). A free entry (type 0) keeps what stands in that place,
     * the number of the next free object: pdf.js compares it with an object stream's number too (review R6-A01,
     * {@link PdfFile.checkHeld}).
     */
    readonly value: number;
    /** The generation (types 0 and 1) or the index in the object stream (type 2). */
    readonly extra: number;
}

/**
 * Tells whether two entries are the same.
 * @param a One.
 * @param b The other, or undefined.
 * @returns Whether they are.
 */
function sameEntry(a: PdfXrefEntry, b: PdfXrefEntry | undefined): boolean {
    return b !== undefined && a.type === b.type && a.value === b.value && a.extra === b.extra;
}

/**
 * One cross-reference section: a table with its trailer, or a cross-reference stream whose dictionary is the trailer.
 * A section lists every number at most once. Object 0 heads the list of free objects and is never in use, and no
 * subsection of a table begins at 1 with a free entry before one in use (review R6-Z01): pdf.js gives up a table with
 * the first and counts the entries of the second from 0 (a mistake of old writers it corrects), and either way rebuilds
 * the cross-reference from the text of the file.
 *
 * Two forms of a table that common writers produce and every viewer reads alike are taken as the viewers take them
 * (review R6-D02, the server's `PdfXrefSection`). A row `0000000000 00000 n` is a number its writer reserved and never
 * wrote (Quartz of macOS and iOS, Skia of Google Docs): pdf.js, PDFium, MuPDF and qpdf read no object at offset 0, so
 * the number is free, and the row becomes a free entry — free, then, wherever the readers ask
 * ({@link PdfFile.everUsed}, {@link PdfFile.lastDefinition}, the rules of an update). Only that very row: generation 0
 * (PDFium remembers the generation of such a row and would pass over a later definition under a lower one), never
 * object 0, never a subsection pdf.js counts from 0, and only where the caller takes such rows ({@link PdfFile} for the
 * version that is signed; never an update, whose row would end an object PDFium still shows). And the head of the free
 * list, object 0, may carry generation 65536 (MuPDF writes it): nothing refers to object 0, so no viewer reads that
 * generation; every other row keeps the limit of 65535.
 */
export interface PdfXrefSection {
    /** The offset of its `xref` keyword or of its stream's header. */
    readonly offset: number;
    /** The trailer: the dictionary after `trailer`, or the stream's dictionary. */
    readonly trailer: PdfValue;
    /** The entries by object number. */
    readonly entries: ReadonlyMap<number, PdfXrefEntry>;
    /** The number of the cross-reference stream, or -1 for a table. */
    readonly streamNumber: number;
    /** The offset of a table's keyword `trailer`, or -1 for a cross-reference stream. */
    readonly trailerOffset: number;
    /**
     * Whether the table held a row of a number its writer reserved and never wrote (`0000000000 00000 n`), which became
     * a free entry (review R6-D02).
     */
    readonly reserves: boolean;
}

/**
 * The offset of the previous section (/Prev).
 * @param section The section.
 * @returns The offset, or null.
 */
function previousOf(section: PdfXrefSection): number | null {
    const previous = entryOf(section.trailer, "Prev");
    if (previous === undefined) {
        return null;
    }

    const offset = integerOf(previous);
    if (offset === null) {
        throw malformed("/Prev is no integer.");
    }

    return offset;
}

/**
 * Fills a section with its entries; a number listed twice makes it ambiguous and is refused.
 * @param offset The offset of the section.
 * @param trailer The trailer.
 * @param streamNumber The cross-reference stream's number, or -1.
 * @param entries The entries in order.
 * @param trailerOffset The offset of a table's keyword `trailer`, or -1.
 * @param budget The budget of the reading.
 * @param reserves Whether a row of a reserved number became one of the free entries.
 * @returns The section.
 */
function sectionOf(
    offset: number,
    trailer: PdfValue,
    streamNumber: number,
    entries: readonly (readonly [number, PdfXrefEntry])[],
    trailerOffset: number,
    budget: PdfBudget,
    reserves = false,
): PdfXrefSection {
    if (entries.length > budget.limits.maxObjects) {
        throw limit("A cross-reference section lists too many objects.");
    }

    const map = new Map<number, PdfXrefEntry>();
    for (const [number, entry] of entries) {
        if (map.has(number)) {
            throw malformed("A cross-reference section lists an object twice.");
        }

        if (number === 0 && entry.type !== 0) {
            throw malformed("A cross-reference section lists object 0 in use.");
        }

        map.set(number, entry);
    }

    return { offset, trailer, entries: map, streamNumber, trailerOffset, reserves };
}

/** The generation MuPDF writes for object 0, the head of the free list: one above the highest a row may carry. */
const headGeneration = 0x10000;

/**
 * Reads a cross-reference table: the subsections after `xref`, then `trailer` and its dictionary.
 * @param parser The parser, right after the keyword `xref`.
 * @param offset The offset of the keyword.
 * @param budget The budget of the reading.
 * @param reserves Tells whether a row "in use at offset 0, generation 0" of a number is taken as free, a number its
 * writer reserved and never wrote (review R6-D02); left out where no such row is taken (an update), so the row stays an
 * entry in use that names no object.
 * @returns The section.
 */
function readTable(parser: PdfParser, offset: number, budget: PdfBudget, reserves?: (number: number) => boolean): PdfXrefSection {
    const entries: (readonly [number, PdfXrefEntry])[] = [];
    let reserved = false;
    while (!parser.tryReadKeyword("trailer")) {
        const first = parser.readInteger();
        const count = parser.readInteger();
        if (first < 0 || count < 0) {
            throw malformed("A cross-reference subsection is out of range.");
        }

        let shifted = false;
        for (let k = 0; k < count; k++) {
            budget.xrefEntry();
            if (entries.length >= budget.limits.maxObjects) {
                throw limit("A cross-reference section lists too many objects.");
            }

            const number = first + k;
            const position = parser.readInteger();
            const generation = parser.readInteger();
            const inUse = parser.tryReadKeyword("n");
            if (!inUse && !parser.tryReadKeyword("f")) {
                throw malformed("A cross-reference entry is neither n nor f.");
            }

            // Only the free row of object 0 may carry the generation MuPDF gives it (review R6-D02).
            const highest = number === 0 && !inUse ? headGeneration : 0xffff;
            if (position < 0 || generation < 0 || generation > highest) {
                throw malformed("A cross-reference entry is out of range.");
            }

            // By the row's keyword, not by what the row is taken for: pdf.js counts a subsection from 0 only when its
            // first row says f, and gives the table up when the row of object 0 says n.
            shifted ||= first === 1 && k === 0 && !inUse;
            if (inUse && (shifted || number === 0)) {
                throw malformed(
                    "A cross-reference table lists object 0 in use, or begins at 1 with a free entry: viewers count its entries differently.",
                );
            }

            let entry: PdfXrefEntry;
            if (!inUse) {
                entry = { type: 0, value: position, extra: generation };
            } else if (position === 0 && generation === 0 && reserves?.(number) === true) {
                // A number reserved and never written: no viewer reads an object at offset 0, so it is free.
                entry = { type: 0, value: 0, extra: 0 };
                reserved = true;
            } else {
                entry = { type: 1, value: position, extra: generation };
            }

            entries.push([number, entry]);
        }
    }

    const trailerOffset = parser.position - "trailer".length;
    const trailer = parser.readValue(true);
    if (trailer.kind !== "dictionary") {
        throw malformed("The trailer is no dictionary.");
    }

    // pdf.js reads two tokens after the dictionary with it (review R6-A01).
    parser.checkReadAhead(2);
    return sectionOf(offset, trailer, -1, entries, trailerOffset, budget, reserved);
}

/**
 * Reads the integers of an array.
 * @param value The array.
 * @returns The integers, or null when it is no array of integers.
 */
function integers(value: PdfValue | undefined): number[] | null {
    if (value?.kind !== "array") {
        return null;
    }

    const numbers: number[] = [];
    for (const item of value.items) {
        const number = integerOf(item);
        if (number === null) {
            return null;
        }

        numbers.push(number);
    }

    return numbers;
}

/**
 * Reads a big-endian field of a cross-reference stream row.
 * @param data The data.
 * @param at The first byte.
 * @param width The width in bytes.
 * @returns The value.
 */
function field(data: Uint8Array, at: number, width: number): number {
    let value = 0;
    for (let i = 0; i < width; i++) {
        value = value * 256 + (data[at + i] ?? 0);
    }

    return value;
}

/**
 * Reads the entries of a cross-reference stream (/W, /Index or /Size).
 * @param offset The offset of the stream's header.
 * @param number The stream's object number.
 * @param dictionary The stream's dictionary.
 * @param data The decoded data.
 * @param budget The budget of the reading.
 * @returns The section.
 */
function readXrefStream(offset: number, number: number, dictionary: PdfValue, data: Uint8Array, budget: PdfBudget): PdfXrefSection {
    const widths = integers(entryOf(dictionary, "W"));
    const [w0, w1, w2] = widths ?? [];
    if (
        widths?.length !== 3 ||
        w0 === undefined ||
        w1 === undefined ||
        w2 === undefined ||
        w0 < 0 ||
        w0 > 4 ||
        w1 < 0 ||
        w1 > 8 ||
        w2 < 0 ||
        w2 > 4 ||
        w0 + w1 + w2 === 0
    ) {
        throw malformed("A cross-reference stream has no valid /W.");
    }

    const size = integerOf(entryOf(dictionary, "Size"));
    const index = entryOf(dictionary, "Index") !== undefined ? integers(entryOf(dictionary, "Index")) : size !== null ? [0, size] : null;
    if (index === null || index.length % 2 !== 0) {
        throw malformed("A cross-reference stream has no valid /Index or /Size.");
    }

    const width = w0 + w1 + w2;
    let rows = 0;
    const entries: (readonly [number, PdfXrefEntry])[] = [];
    for (let pair = 0; pair < index.length; pair += 2) {
        const first = index[pair] ?? -1;
        const length = index[pair + 1] ?? -1;
        if (first < 0 || length < 0 || (rows + length) * width > data.length) {
            throw malformed("A cross-reference stream is shorter than its /Index.");
        }

        for (let k = 0; k < length; k++, rows++) {
            budget.xrefEntry();
            if (entries.length >= budget.limits.maxObjects) {
                throw limit("A cross-reference section lists too many objects.");
            }

            const at = rows * width;
            const type = w0 === 0 ? 1 : field(data, at, w0);
            const second = field(data, at + w0, w1);
            const third = field(data, at + w0 + w1, w2);
            if (!Number.isSafeInteger(second) || third > 0xffff || type > 2) {
                throw malformed("A cross-reference stream entry is out of range or of an unknown type.");
            }

            entries.push([first + k, { type, value: second, extra: third }]);
        }
    }

    return sectionOf(offset, dictionary, number, entries, -1, budget);
}

/**
 * Finds the last occurrence of an ASCII word before a position.
 * @param data The data.
 * @param word The word.
 * @param before Where the search ends.
 * @returns Its offset, or -1.
 */
function lastIndexOf(data: Uint8Array, word: string, before: number): number {
    for (let at = before - word.length; at >= 0; at--) {
        let found = true;
        for (let i = 0; i < word.length && found; i++) {
            found = data[at + i] === word.charCodeAt(i);
        }

        if (found) {
            return at;
        }
    }

    return -1;
}

/**
 * Finds the first occurrence of an ASCII word in a range of bytes.
 * @param data The bytes.
 * @param word The word.
 * @param from Where the search starts.
 * @param to Where the range ends.
 * @returns Its offset, or -1.
 */
function indexOf(data: Uint8Array, word: string, from: number, to: number): number {
    for (let at = from; at + word.length <= to; at++) {
        let found = true;
        for (let i = 0; i < word.length && found; i++) {
            found = data[at + i] === word.charCodeAt(i);
        }

        if (found) {
            return at;
        }
    }

    return -1;
}

/**
 * Adds the numbers a built value refers to.
 * @param value The value.
 * @param references The numbers.
 */
export function collectReferences(value: PdfValue, references: Set<number>): void {
    eachReference(value, (number) => references.add(number));
}

/**
 * Finds the references in a built value, without recursion. The items are pushed one by one, never spread into a
 * call: an array of 100 000 values passed as arguments goes past what Safari takes (review R6-X03).
 * @param value The value.
 * @param found Called with each reference.
 */
function eachReference(value: PdfValue, found: ReferenceSink): void {
    const pending: PdfValue[] = [value];
    for (let current = pending.pop(); current !== undefined; current = pending.pop()) {
        if (current.kind === "reference") {
            found(current.number, current.generation);
        } else if (current.kind === "array") {
            pushEach(pending, current.items);
        } else if (current.kind === "dictionary") {
            pushEach(pending, current.entries.values());
        }
    }
}

/**
 * Appends items to a list one by one (review R6-X03): `list.push(...items)` passes every item as an argument, and an
 * engine refuses or slows down on a call with tens of thousands of them (JavaScriptCore stops at 65 536).
 * @param list The list.
 * @param items The items.
 */
export function pushEach<T>(list: T[], items: Iterable<T>): void {
    for (const item of items) {
        list.push(item);
    }
}

/**
 * Refuses a reference that names an object in use under another generation (review R6-Z01, the server's
 * `PdfFile.CheckGeneration`): for pdf.js the cross-reference is broken then, and it rebuilds the file from its text. A
 * reference to a number not in use is the null object for every viewer.
 * @param generation The generation of the reference.
 * @param current The current entry of the number it names, when in use.
 */
function checkGeneration(generation: number, current: PdfXrefEntry | undefined): void {
    if (current !== undefined && current.type !== 0 && generationOf(current) !== generation) {
        throw malformed("A reference names an object under another generation than its own.");
    }
}

/**
 * A PDF up to a length (the signed version a signature follows) as a viewer reads it: through its cross-reference
 * sections, from the last `startxref` along /Prev, the newest entry of a number winning (the server's `PdfFile`).
 * Object streams are decoded when the file is read; objects are read when asked for. A stream's /Length given by
 * reference names an integer object, never a stream, and the numbers being resolved are tracked and their chain bounded
 * (review R3-W01: a length that named its own stream, or a cycle of them, recursed until the stack overflowed). The
 * file's header `%PDF-` must stand at its first byte (review R3-W03: a viewer that finds it further on counts every
 * offset from there). A number a newer section frees while an older one defines it is free, and its newest definition
 * in use is kept for the rules of an update (review R3-X01, {@link PdfFile.merge}): it is read for the references of
 * the file and laid beside the other objects as if it were in use (review R6-Y01, R6-Y04: the server's
 * `PdfFile.LastEntry`); a hybrid file whose table and cross-reference stream place a number differently is refused,
 * and so is one whose table frees a number its stream places when anything refers to that number (review R6-A02).
 *
 * Three forms common writers produce are read as every viewer reads them (review R6-D02, as on the server; the reader
 * refused them, and with them most files of Acrobat, macOS, iOS and Google Docs). A table's row `0000000000 00000 n`
 * is a number reserved and never written, so it is a free entry here ({@link readTable}): free for
 * {@link PdfFile.entry} and {@link PdfFile.inUse}, and under it an older definition is kept like under any free row
 * ({@link PdfFile.everUsed}, {@link PdfFile.lastDefinition}: PDFium keeps an older definition of a higher generation
 * or in an object stream), so an update that defines the number changes that object or adds a new one by the usual
 * rules. Not the number of the file's first object, which poppler would read for it ({@link PdfFile.isReserved}), and
 * not in a hybrid file's table, where pdf.js and PDFium keep the row over the stream's entry. The free row of object 0
 * may carry generation 65536 (MuPDF). And an object stream's /Extends is not followed, as no viewer follows it
 * ({@link PdfObjectStream}): an object stands in an object stream only where an entry names it.
 *
 * The structures known to send pdf.js to rebuild the cross-reference from the text of the file are refused too (reviews
 * R6-Z01, R6-A01, R6-A02, found in the source of pdf.js 6.5): the rebuilt file may show an object no entry names, which
 * refers to a number an update adds later, unseen by the check. Besides what the sections and streams refuse: a
 * reference of an object in use or of a trailer to an object in use under another generation (a /Length's too); a
 * hybrid file's /XRefStm with a /Prev of its own (pdf.js follows it, others do not); an object stream with a slot that
 * is not exactly one value, whether or not an entry names the slot; one holding a number that its entry places elsewhere
 * in a way pdf.js, which compares an entry's offset alone, takes for that stream; a catalog or a root of the page tree
 * that is no dictionary; and, after one of these two, an object stream or a section, a token pdf.js cannot read (it
 * reads ahead). Nothing proves this list complete, so an update is refused as well when its own bytes hold what such a
 * rebuilding would take for an object or a trailer ({@link checkNothingHidden}).
 */
export class PdfFile {
    /** The offset the last `startxref` names. */
    startXref = 0;

    /** The current entry of every number. */
    private readonly entries = new Map<number, PdfXrefEntry>();

    /**
     * The newest entry in use of every number a newer section frees (review R3-X01). Viewers do not agree on such a
     * number: a free row of a classic table, whatever its generation, frees nothing for PDFium, which keeps the older
     * definition (review R6-Z05), while a free entry of a cross-reference stream does free it there, and pdf.js takes
     * every one of them as free. The reading keeps the object alive in all of them (its last definition is read
     * for references, compared by the rules of an update and laid beside the other objects), so it sees at least what
     * any viewer sees.
     */
    private readonly lastInUse = new Map<number, PdfXrefEntry>();

    /** The objects read so far. */
    private readonly objects = new Map<number, PdfObject>();

    /** The decoded object streams. */
    private readonly streams = new Map<number, PdfObjectStream>();

    /**
     * Why an object stream that holds only last definitions of freed numbers could not be opened: told only when one
     * of them is read, as the server opens such a stream only then (review R6-Y01).
     */
    private readonly streamFailures = new Map<number, PdfStructureError>();

    /** The trailers of the sections, newest first. */
    private readonly trailers: PdfValue[] = [];

    /** How often the objects in use refer to each number, once read. */
    private references: Map<number, number> | null = null;

    /** The numbers the trailers refer to, once read. */
    private trailerReferences: Set<number> | null = null;

    /** The offsets the entries of objects in the file name, in ascending order, once an object is read. */
    private offsets: Int32Array | null = null;

    /** The numbers of the object streams the entries name, once asked for. */
    private containers: Set<number> | null = null;

    /**
     * The numbers a hybrid file's table frees while its /XRefStm places them (review R6-A02): in use for this reader
     * and for PDFium, free for pdf.js.
     */
    private readonly freedByTable = new Set<number>();

    /** The numbers of the /Length objects being resolved (review R3-W01). */
    private readonly resolvingLengths = new Set<number>();

    /** The number the file's first object is written under, once asked for; -1 when the file begins with no integer. */
    private firstNumber: number | null = null;

    /**
     * Creates the file.
     * @param pdf The whole file.
     * @param length The length of the part read.
     * @param budget The budget of the reading.
     */
    private constructor(
        private readonly pdf: Uint8Array,
        readonly length: number,
        private readonly budget: PdfBudget,
    ) {}

    /** The newest trailer. */
    get trailer(): PdfValue {
        return this.trailers[0] ?? nullValue;
    }

    /**
     * Reads the cross-reference sections of the first `length` bytes of a file and decodes its object streams.
     * @param pdf The whole file.
     * @param length The length of the part to read.
     * @param budget The budget of the reading.
     * @returns The file.
     */
    static async read(pdf: Uint8Array, length: number, budget: PdfBudget): Promise<PdfFile> {
        if (indexOf(pdf, "%PDF-", 0, Math.min(length, 5)) !== 0) {
            throw malformed("The file does not begin with its header %PDF-.");
        }

        const keyword = lastIndexOf(pdf, "startxref", length);
        if (keyword < 0) {
            throw malformed("No startxref.");
        }

        const file = new PdfFile(pdf, length, budget);
        file.startXref = new PdfParser(pdf, keyword + "startxref".length, length, budget).readInteger();
        // Every section is merged as soon as it is read and then let go (review R3-Q01): many sections listing the same
        // numbers cost the memory of one file, never of every section.
        const visited = new Set<number>();
        for (let next: number | null = file.startXref; next !== null;) {
            const section = await file.sectionAt(next, visited, false);
            file.merge(section, null);

            // A hybrid file's table names a cross-reference stream whose entries come after the table's own.
            const stream = entryOf(section.trailer, "XRefStm");
            if (section.streamNumber < 0 && stream !== undefined) {
                const at = integerOf(stream);
                if (at === null) {
                    throw malformed("/XRefStm is no integer.");
                }

                // A row "in use at offset 0" is an entry in use for pdf.js and PDFium, which keep it over whatever the
                // stream says of the number; taken as free here, the stream would place the number (review R6-D02).
                // No writer of hybrid files reserves numbers so.
                if (section.reserves) {
                    throw malformed("A hybrid file's table lists an object in use at offset 0.");
                }

                const hybrid = await file.sectionAt(at, visited, true);
                file.merge(hybrid, section);
                const own = previousOf(hybrid);
                if (own !== null && own !== previousOf(section)) {
                    throw malformed("A hybrid file's cross-reference stream names sections of its own.");
                }
            }

            next = previousOf(section);
        }

        for (const entry of file.entries.values()) {
            if (entry.type === 2 && !file.streams.has(entry.value)) {
                budget.step();
                file.streams.set(entry.value, await file.openObjectStream(entry.value));
            }
        }

        return file;
    }

    /**
     * Merges a section read: its trailer and the entries of numbers no newer section listed.
     *
     * A number a newer section frees while an older one lists it in use is free for this reader, but not for every
     * viewer: PDFium skips a classic table's free row whatever its generation (the older definition stands for it,
     * review R6-Z05), while a cross-reference stream's free entry frees it there too, and pdf.js frees it in every case
     * (review R3-X01). Writers free deleted objects so (an incremental save of Acrobat), and such a history stays
     * readable: its newest definition in use is kept in all of them ({@link PdfFile.lastDefinition}), so the reading
     * sees at least what any viewer sees, and a definition of the number after a signature is a change of that object,
     * never a new one.
     *
     * In a hybrid file the /XRefStm decides over its table, as the specification and PDFium have it: a number the table
     * frees and the stream places is in use there. pdf.js keeps the first entry it reads, the table's, so for it the
     * number is free (review R6-A02): such a number is remembered, and the file refused when anything refers to it
     * ({@link PdfFile.checkFreedByTable}). Word does not write that: its newest section is an empty table whose stream
     * comes before the older table with the free rows, for pdf.js too. A table and a stream that place a number
     * differently, or a table that places a number the stream frees, cannot be read alike by every viewer and are
     * refused; both may free it.
     * @param section The section.
     * @param table The table of a hybrid file whose /XRefStm the section is, else null.
     */
    private merge(section: PdfXrefSection, table: PdfXrefSection | null): void {
        if (section.streamNumber < 0 || entryOf(section.trailer, "Root") !== undefined || this.trailers.length === 0) {
            this.trailers.push(section.trailer);
        }

        for (const [number, entry] of section.entries) {
            const listed = table?.entries.get(number);
            if (listed !== undefined && listed.type !== 0 && !sameEntry(entry, listed)) {
                throw malformed("A hybrid file's table and its cross-reference stream disagree about an object.");
            }

            const current = this.entries.get(number);
            if (current === undefined) {
                this.entries.set(number, entry);
                this.budget.entriesKept(1);
            } else if (current === listed && entry.type !== 0) {
                // The table of this very revision freed it: its cross-reference stream places it.
                this.entries.set(number, entry);
                this.freedByTable.add(number);
                this.budget.offsetsKept(1);
            } else if (current.type === 0 && entry.type !== 0 && !this.lastInUse.has(number)) {
                this.lastInUse.set(number, entry);
                this.budget.entriesKept(1);
            }
        }

        if (this.entries.size > this.budget.limits.maxObjects) {
            throw limit("The file has too many objects.");
        }
    }

    /**
     * The numbers in use, in ascending order.
     * @returns The numbers.
     */
    numbers(): number[] {
        return [...this.entries]
            .filter(([, entry]) => entry.type !== 0)
            .map(([number]) => number)
            .sort((a, b) => a - b);
    }

    /**
     * The current entry of an object in use.
     * @param number The object number.
     * @returns The entry, or undefined when the number is free or unknown.
     */
    entry(number: number): PdfXrefEntry | undefined {
        const entry = this.entries.get(number);
        return entry !== undefined && entry.type !== 0 ? entry : undefined;
    }

    /**
     * Tells whether an object number is in use.
     * @param number The object number.
     * @returns Whether it is.
     */
    inUse(number: number): boolean {
        return this.entry(number) !== undefined;
    }

    /**
     * The highest number in use or freed with a last definition in use (the server's `PdfFile.HighestInUse`): a
     * trailer's /Size must stay above it (review R6-Y03).
     * @returns The number, or -1 when there is none.
     */
    highestInUse(): number {
        let highest = -1;
        for (const [number, entry] of this.entries) {
            if (number > highest && (entry.type !== 0 || this.lastInUse.has(number))) {
                highest = number;
            }
        }

        return highest;
    }

    /**
     * Tells whether an object number is in use or was in use before a newer section freed it (review R3-X01): a viewer
     * that skips that free row still reads it, so a definition after a signature changes it.
     * @param number The object number.
     * @returns Whether it is or was.
     */
    everUsed(number: number): boolean {
        return this.inUse(number) || this.lastInUse.has(number);
    }

    /**
     * Reads the newest definition of an object in use: the current one, or for a number a newer section freed the one
     * before the free entry, which PDFium still reads behind a classic table's free row (review R3-X01). Its object stream must have been opened ({@link PdfFile.openLastDefinitions}).
     * @param number The object number.
     * @returns The object, or undefined when the number was never in use.
     */
    lastDefinition(number: number): PdfObject | undefined {
        if (this.inUse(number)) {
            return this.get(number);
        }

        const entry = this.lastInUse.get(number);
        return entry === undefined ? undefined : this.readAt(number, entry);
    }

    /**
     * Tells whether a number is that of an object stream some entry of the file places an object in.
     * @param number The number.
     * @returns Whether it is.
     */
    isContainer(number: number): boolean {
        if (this.containers === null) {
            this.containers = new Set();
            for (const [listed, current] of this.entries) {
                this.budget.step();
                const entry = this.lastEntry(listed, current);
                if (entry.type === 2) {
                    this.containers.add(entry.value);
                }
            }
        }

        return this.containers.has(number);
    }

    /**
     * Opens the object streams that hold the newest definitions in use of freed numbers, so that
     * {@link PdfFile.lastDefinition} and the references of the file can read them (decoding is asynchronous, the rules
     * are not; review R6-Y01). One that cannot be opened (freed itself, broken, beyond a limit) fails only the reading
     * of a definition it holds, as on the server, which opens it only then.
     */
    async openLastDefinitions(): Promise<void> {
        for (const entry of this.lastInUse.values()) {
            const container = entry.value;
            if (entry.type !== 2 || this.streams.has(container) || this.streamFailures.has(container)) {
                continue;
            }

            this.budget.step();
            try {
                this.streams.set(container, await this.openObjectStream(container));
            } catch (error) {
                if (!(error instanceof PdfStructureError)) {
                    throw error;
                }

                this.streamFailures.set(container, error);
            }
        }
    }

    /**
     * The entry of the last definition in use of a number (the server's `PdfFile.LastEntryInUse`, review R6-Y02).
     * @param number The object number.
     * @returns The current entry in use, or for a number a newer section freed the entry in use before, or undefined
     * when the number was never in use.
     */
    lastEntryInUse(number: number): PdfXrefEntry | undefined {
        return this.entry(number) ?? this.lastInUse.get(number);
    }

    /**
     * The entry of a number's last definition: its current entry, or for a number a newer section freed the entry in
     * use before the free one (the server's `PdfFile.LastEntry`, review R6-Y01).
     * @param number The object number.
     * @param entry Its current entry.
     * @returns The entry.
     */
    private lastEntry(number: number, entry: PdfXrefEntry): PdfXrefEntry {
        return entry.type !== 0 ? entry : (this.lastInUse.get(number) ?? entry);
    }

    /**
     * Reads the current definition of an object (kept for later reads).
     * @param number The object number.
     * @returns The object, or undefined when the number is not in use.
     */
    get(number: number): PdfObject | undefined {
        const known = this.objects.get(number);
        if (known) {
            return known;
        }

        const found = this.read(number);
        if (found) {
            this.objects.set(number, found);
        }

        return found;
    }

    /**
     * Reads the current definition of an object without keeping it.
     * @param number The object number.
     * @returns The object, or undefined when the number is not in use.
     */
    read(number: number): PdfObject | undefined {
        const entry = this.entry(number);
        return entry === undefined ? undefined : this.readAt(number, entry);
    }

    /**
     * Reads an object where an entry in use places it.
     * @param number The object number.
     * @param entry Its entry.
     * @returns The object.
     */
    private readAt(number: number, entry: PdfXrefEntry): PdfObject {
        const found =
            entry.type === 1
                ? this.readInFile(number, entry, true, undefined, (value) => this.indirectLength(value))
                : this.objectStream(entry.value).read(entry.extra, true);
        if (found.number !== number) {
            throw malformed("An object stream holds another object where the cross-reference points.");
        }

        return found;
    }

    /**
     * Follows a reference to the value it names; any other value stays as it is. A reference to a number not in use,
     * or of another generation, is the null object.
     * @param value The value.
     * @returns The value it names.
     */
    resolve(value: PdfValue | undefined): PdfValue | undefined {
        if (value?.kind !== "reference") {
            return value;
        }

        const found = this.get(value.number);
        return found !== undefined && found.generation === value.generation ? found.value : nullValue;
    }

    /**
     * Tells whether an object or a trailer of the file refers to a number: a viewer would follow that reference to a
     * definition an update adds.
     * @param number The object number.
     * @returns Whether one does.
     */
    isReferenced(number: number): boolean {
        const [references, trailers] = this.scanReferences();
        return references.has(number) || trailers.has(number);
    }

    /**
     * Tells how often the objects of the file refer to a number.
     * @param number The object number.
     * @returns The count.
     */
    referenceCount(number: number): number {
        return this.scanReferences()[0].get(number) ?? 0;
    }

    /**
     * Checks every object a viewer may read (review R6-A01, {@link PdfFile.scanReferences}), whether or not a rule asked
     * what refers to what, so no update is accepted over a signed version read in part.
     */
    checkObjects(): void {
        this.scanReferences();
    }

    /**
     * Reads every object in use and the last definition of every freed number, each where its entry says, with every
     * slot of the object streams that hold them, and counts the numbers they refer to (the trailers' apart). Only the
     * catalog and the root of the page tree are built. A freed number's last definition counts as the
     * server counts it (review R6-Y01): a viewer that keeps that object follows its references, so a number it names is
     * no new object an update may add unseen.
     * @returns The counts and the trailers' numbers.
     */
    private scanReferences(): readonly [Map<number, number>, Set<number>] {
        if (this.references !== null && this.trailerReferences !== null) {
            return [this.references, this.trailerReferences];
        }

        const trailers = new Set<number>();
        this.trailers.forEach((trailer) =>
            eachReference(trailer, (number, generation) => {
                trailers.add(number);
                checkGeneration(generation, this.entry(number));
            }),
        );
        // Every reference counts for the reading (review R3-W04), a number counted for the first time for its memory too;
        // the distinct numbers are at most those a file may have.
        const counts = new Map<number, number>();
        const count = (number: number) => {
            const known = counts.get(number);
            this.budget.reference(known === undefined);
            if (known === undefined && counts.size >= this.budget.limits.maxObjects) {
                throw limit("The file refers to too many numbers.");
            }

            counts.set(number, (known ?? 0) + 1);
        };
        // What a freed number's last definition names is no viewer's broken reference: its history may have used the
        // numbers again.
        const follow = (number: number, generation: number) => {
            count(number);
            checkGeneration(generation, this.entry(number));
        };
        const compressed = new Map<number, Map<number, number>>();
        for (const [number, current] of this.entries) {
            const entry = this.lastEntry(number, current);
            this.budget.step();
            if (entry.type === 1) {
                this.readInFile(number, entry, false, current.type !== 0 ? follow : count, (value) => this.indirectLength(value));
            } else if (entry.type === 2) {
                const slots = compressed.get(entry.value) ?? new Map<number, number>();
                if (slots.has(entry.extra)) {
                    throw malformed("An object stream holds another object where the cross-reference points.");
                }

                compressed.set(entry.value, slots.set(entry.extra, number));
                this.budget.entriesKept(1);
            }
        }

        for (const [container, slots] of compressed) {
            this.readSlots(container, slots, (number) => (this.inUse(number) ? follow : count));
        }

        this.checkFreedByTable(counts, trailers);
        this.checkCatalog();
        this.references = counts;
        this.trailerReferences = trailers;
        return [counts, trailers];
    }

    /**
     * Reads every slot of an object stream once (review R6-A01, the server's `PdfFile.ReadSlots`): pdf.js reads them all
     * when it opens the stream, and one it cannot read makes it give up the stream, whether or not an entry names the
     * slot. What a slot no entry names refers to counts for nothing: it is no object of the file.
     * @param container The object stream's number.
     * @param slots The numbers the entries place in it, by index.
     * @param sinkOf What counts the references of the object of a number.
     */
    private readSlots(container: number, slots: ReadonlyMap<number, number>, sinkOf: (number: number) => ReferenceSink): void {
        const stream = this.objectStream(container);
        let named = 0;
        for (let index = 0; index < stream.count; index++) {
            this.budget.step();
            const held = stream.numberAt(index);
            const number = slots.get(index);
            named += number === undefined ? 0 : 1;
            if (number !== undefined && number !== held) {
                throw malformed("An object stream holds another object where the cross-reference points.");
            }

            stream.read(index, false, number === undefined ? undefined : sinkOf(number));
            this.checkHeld(container, held, index);
        }

        if (named !== slots.size) {
            throw malformed("An index outside the object stream.");
        }
    }

    /**
     * Refuses a number a hybrid file's table frees and its /XRefStm places when anything refers to it (review R6-A02,
     * the server's `PdfFile.CheckFreedByTable`): an object in use, the last definition of a freed number, a trailer, or
     * an entry that places an object in it. For pdf.js the number is free: without the catalog, the page tree or an
     * object stream it rebuilds the cross-reference from the text of the file, and without any other object it shows
     * another document than PDFium. A number nothing refers to shows nothing in either.
     * @param counts The numbers the objects refer to.
     * @param trailers The numbers the trailers refer to.
     */
    private checkFreedByTable(counts: ReadonlyMap<number, number>, trailers: ReadonlySet<number>): void {
        for (const number of this.freedByTable) {
            this.budget.step();
            if (counts.has(number) || trailers.has(number) || this.isContainer(number)) {
                throw malformed("A hybrid file's table frees an object its cross-reference stream places.");
            }
        }
    }

    /**
     * Checks the catalog and the root of the page tree as pdf.js opens a file (review R6-A01, the server's
     * `PdfFile.CheckCatalog`): when one is no dictionary, or cannot be read with the token after it, pdf.js rebuilds the
     * cross-reference from the text of the file.
     */
    private checkCatalog(): void {
        this.checkDictionary(entryOf(this.checkDictionary(entryOf(this.trailer, "Root")), "Pages"));
    }

    /**
     * Checks that a value is a dictionary, or names one pdf.js can read with the token after its object.
     * @param value The value.
     * @returns The dictionary.
     */
    private checkDictionary(value: PdfValue | undefined): PdfValue {
        const found = value?.kind === "reference" ? this.get(value.number) : undefined;
        const dictionary = this.resolve(value);
        if (dictionary?.kind !== "dictionary" || found?.isStream === true) {
            throw malformed("The catalog or the root of the page tree is no dictionary.");
        }

        if (found !== undefined && found.container < 0) {
            this.checkReadAhead(found);
        }

        return dictionary;
    }

    /**
     * Checks the token after an object of the file, which pdf.js reads with it ({@link PdfParser.checkReadAhead}).
     * @param found The object, built.
     */
    private checkReadAhead(found: PdfObject): void {
        new PdfParser(this.pdf, found.end, this.length, this.budget).checkReadAhead(1);
    }

    /**
     * Checks a number an object stream holds as pdf.js takes it (review R6-Z01, the server's `PdfFile.CheckHeld`):
     * reading one object of the stream, it keeps every object of it whose entry's offset equals the stream's number,
     * whatever the entry's type. So a number listed at another index than its entry names, or one that stands in the
     * file at that very offset, would be another object for it; and a number whose free entry names the stream as the
     * next free object, its generation being the index, would be in use (review R6-A01).
     * @param container The object stream's number.
     * @param number The number it holds.
     * @param index Where it holds it.
     */
    private checkHeld(container: number, number: number, index: number): void {
        const entry = this.lastEntryInUse(number);
        if (entry?.value === container && (entry.type === 1 || entry.extra !== index)) {
            throw malformed("An object stream holds a number its entry places elsewhere.");
        }

        const current = this.entries.get(number);
        if (current?.type === 0 && current.value === container && current.extra === index) {
            throw malformed("An object stream holds a number whose free entry names that very place.");
        }
    }

    /**
     * Reads a cross-reference section at an offset: a table, or a cross-reference stream.
     * @param at The offset.
     * @param visited The offsets read so far (a loop of /Prev is refused).
     * @param streamOnly Whether only a cross-reference stream may stand there.
     * @returns The section.
     */
    private async sectionAt(at: number, visited: Set<number>, streamOnly: boolean): Promise<PdfXrefSection> {
        if (at < 0 || at >= this.length || visited.has(at)) {
            throw malformed("A cross-reference offset is outside the file or loops.");
        }

        visited.add(at);
        if (visited.size > this.budget.limits.maxSections) {
            throw limit("The file has too many cross-reference sections.");
        }

        const parser = this.at(at);
        const start = parser.position;
        if (!streamOnly && parser.tryReadKeyword("xref")) {
            return readTable(parser, start, this.budget, (number) => this.isReserved(number));
        }

        const stream = readObject(parser, true, undefined, directLength);
        if (!stream.isStream || typeOf(stream) !== "XRef") {
            throw malformed("No cross-reference where startxref or /Prev points.");
        }

        parser.checkReadAhead(1);
        const data = await decode(this.pdf, stream.dataStart, stream.dataLength, stream.value, this.budget);
        return readXrefStream(start, stream.number, stream.value, data, this.budget);
    }

    /**
     * Tells whether a table's row "in use at offset 0, generation 0" of a number is a number its writer reserved and
     * never wrote, free for every viewer (review R6-D02, the server's `PdfFile.IsReserved`): any number but the one the
     * file's first object is written under. pdf.js, PDFium, MuPDF and qpdf read nothing at offset 0, but poppler reads
     * on from there past the header's comments and takes the first object of the file when it carries that number,
     * whatever the entries say of it; no writer reserves the number of an object it wrote.
     * @param number The object number.
     * @returns Whether it is.
     */
    private isReserved(number: number): boolean {
        if (this.firstNumber === null) {
            const parser = new PdfParser(this.pdf, 0, this.length, this.budget);
            parser.skipBlank();
            const first = parser.tryReadInteger();
            this.firstNumber = first !== null && first >= 0 ? first : -1;
        }

        return number !== this.firstNumber;
    }

    /**
     * Reads an object at the offset its entry names; the header must name the same number and generation.
     * @param number The object number.
     * @param entry Its entry.
     * @param build Whether to build the value.
     * @param references Called with the numbers it refers to.
     * @param length Resolves a stream's /Length.
     * @returns The object.
     */
    private readInFile(
        number: number,
        entry: PdfXrefEntry,
        build: boolean,
        references: ReferenceSink | undefined,
        length: (value: PdfValue | undefined) => number,
    ): PdfObject {
        if (entry.value >= this.length) {
            throw malformed("A cross-reference entry points outside the file.");
        }

        const found =
            (build ? this.budget.findObject(this.pdf, entry.value, this.length) : undefined) ??
            readObject(this.at(entry.value), build, references, length);
        if (found.number !== number || found.generation !== entry.extra) {
            throw malformed("Another object stands where the cross-reference points.");
        }

        this.checkAlone(entry.value, found.end);
        if (build) {
            this.budget.keepObject(this.pdf, entry.value, this.length, found);
        }

        return found;
    }

    /**
     * Refuses an object that holds where another entry points (review R3-V01): an entry that points inside an object —
     * into one of its literal strings, say — makes that string part of two objects, and a chain of such objects made
     * the reading build the same bytes once per object. No writer lays objects over one another. The last definitions
     * of freed numbers count among the objects (review R6-Y04, the server's `CheckAlone` over `LastEntry`): they are
     * read too.
     * @param offset The offset the object's entry names.
     * @param end The byte after the object as read.
     */
    private checkAlone(offset: number, end: number): void {
        if (this.offsets === null) {
            this.offsets = Int32Array.from(
                [...this.entries]
                    .map(([number, entry]) => this.lastEntry(number, entry))
                    .filter((e) => e.type === 1)
                    .map((e) => e.value),
            ).sort();
            this.budget.offsetsKept(this.offsets.length);
        }

        // The first offset after the object's own.
        let low = 0;
        let high = this.offsets.length;
        while (low < high) {
            const middle = (low + high) >>> 1;
            if ((this.offsets[middle] ?? 0) <= offset) {
                low = middle + 1;
            } else {
                high = middle;
            }
        }

        if (low < this.offsets.length && (this.offsets[low] ?? 0) < end) {
            throw malformed("A cross-reference entry points inside another object.");
        }
    }

    /**
     * A decoded object stream.
     * @param container The object stream's number.
     * @returns The object stream.
     */
    private objectStream(container: number): PdfObjectStream {
        const stream = this.streams.get(container);
        if (stream === undefined) {
            throw this.streamFailures.get(container) ?? malformed("An object stream is not in the file.");
        }

        return stream;
    }

    /**
     * Decodes an object stream, which must stand in the file itself.
     * @param container The object stream's number.
     * @returns The object stream.
     */
    private async openObjectStream(container: number): Promise<PdfObjectStream> {
        const entry = this.entry(container);
        if (entry?.type !== 1 || entry.value >= this.length) {
            throw malformed("An object stream is not in the file.");
        }

        const found =
            this.budget.findObject(this.pdf, entry.value, this.length) ??
            readObject(this.at(entry.value), true, undefined, (value) => this.inFileLength(value));
        if (found.number !== container || found.generation !== entry.extra) {
            throw malformed("Another object stands where the cross-reference points.");
        }

        this.checkAlone(entry.value, found.end);
        this.checkReadAhead(found);
        this.budget.keepObject(this.pdf, entry.value, this.length, found);
        return PdfObjectStream.open(this.pdf, found, this.budget);
    }

    /**
     * A parser at an offset; white space before an object is tolerated, nothing else.
     * @param offset The offset.
     * @returns The parser.
     */
    private at(offset: number): PdfParser {
        let position = offset;
        while (position < this.length && isWhite(this.pdf[position] ?? -1)) {
            position++;
        }

        return new PdfParser(this.pdf, position, this.length, this.budget);
    }

    /**
     * A stream length written directly or as an integer object in the file (object streams: nothing is decoded to
     * learn it, so no chain of streams can form).
     * @param value The /Length value.
     * @returns The length.
     */
    private inFileLength(value: PdfValue | undefined): number {
        return value?.kind === "reference" ? this.lengthObject(value.number, value.generation, false) : directLength(value);
    }

    /**
     * A stream length written directly or as an integer object anywhere (in the file, or in an object stream).
     * @param value The /Length value.
     * @returns The length.
     */
    private indirectLength(value: PdfValue | undefined): number {
        return value?.kind === "reference" ? this.lengthObject(value.number, value.generation, true) : directLength(value);
    }

    /**
     * Reads the integer object a /Length names (review R3-W01, the server's `PdfFile.LengthObject`): it is read with a
     * resolver that refuses a stream, so it never asks for another length in the file. A number named again while it is
     * resolved, or a chain longer than {@link maxLengthChain}, is refused as unreadable.
     * @param number The number of the length object.
     * @param generation The generation the reference names.
     * @param inObjectStream Whether the object may stand in an object stream.
     * @returns The length.
     */
    private lengthObject(number: number, generation: number, inObjectStream: boolean): number {
        if (this.resolvingLengths.size >= maxLengthChain || this.resolvingLengths.has(number)) {
            throw malformed("A stream's /Length refers back to a length being read.");
        }

        this.resolvingLengths.add(number);
        try {
            const entry = this.entry(number);
            let found: PdfObject;
            if (entry?.type === 1) {
                found = this.readInFile(number, entry, true, undefined, noLengthOfALength);
            } else if (entry?.type === 2 && inObjectStream) {
                found = this.objectStream(entry.value).read(entry.extra, true);
            } else {
                throw malformed("A stream's /Length names no object the file holds where it may stand.");
            }

            if (found.number !== number) {
                throw malformed("Another object stands where the cross-reference points.");
            }

            checkGeneration(generation, entry);

            // An object an earlier reading kept may be a stream: a length is an integer, never a stream.
            if (found.isStream) {
                throw malformed("A stream's /Length names a stream.");
            }

            return directLength(found.value);
        } finally {
            this.resolvingLengths.delete(number);
        }
    }
}

/**
 * How many /Length objects one length may go through: a stream's length object inside an object stream, and that
 * object stream's own length object in the file (review R3-W01).
 */
const maxLengthChain = 2;

/**
 * The length resolver of a /Length object itself: it must be an integer, so a stream there is refused before its own
 * length is ever asked for (review R3-W01).
 * @returns Never.
 */
function noLengthOfALength(): number {
    throw malformed("A stream's /Length names a stream.");
}

/**
 * One revision of an update: its objects, its cross-reference section and where it lies.
 */
export interface PdfRevision {
    /** The first byte of the revision. */
    readonly start: number;
    /** Where its keyword `startxref` stands. */
    startxref: number;
    /** The byte after its `startxref` offset. */
    end: number;
    /** The objects it defines, in the order of the file. */
    readonly objects: PdfObject[];
    /** Its cross-reference section. */
    section: PdfXrefSection | null;
}

/**
 * How many bytes at the end of a file the last `startxref` must stand in (review R3-W03, the server's
 * `PdfUpdate.TailLength`).
 */
export const pdfTailLength = 1024;

/**
 * Checks that a viewer takes the `startxref` that closes the last revision (review R6-V01): the last occurrence of the
 * keyword in the bytes read, wherever it stands (a comment, a string, a stream's data), is that one; and a file read to
 * its end ends as every viewer finds it (review R3-W03): the keyword within the last {@link pdfTailLength} bytes,
 * followed only by its offset, `%%EOF` and white space, and no first object that is a linearization dictionary whose
 * /L is the file's length (a viewer would read the cross-reference after it).
 * @param pdf The whole file.
 * @param from Where the update starts.
 * @param end Where the part read ends.
 * @param lastStartxref Where the keyword that closes the last revision stands.
 * @param budget The budget of the reading.
 */
function checkViewersStartxref(pdf: Uint8Array, from: number, end: number, lastStartxref: number, budget: PdfBudget): void {
    const keyword = lastIndexOf(pdf, "startxref", end);
    if (keyword !== lastStartxref || keyword < from) {
        throw malformed("A viewer would take another startxref than the one of the last revision.");
    }

    if (end === pdf.length) {
        checkFileEnd(pdf, lastStartxref);
        checkLinearization(pdf, budget);
    }
}

/**
 * Checks that a whole file ends as every viewer finds its last revision (review R3-W03): its last `startxref` within the
 * last {@link pdfTailLength} bytes, followed only by its offset, `%%EOF` and white space, and no current linearization
 * dictionary. {@link PdfUpdate.read} checks it for an update read to the end of the file; a file whose newest signature
 * covers it to its last byte is checked with this.
 * @param pdf The whole file.
 * @param budget The budget of the reading.
 */
export function checkFileEndsAsViewersRead(pdf: Uint8Array, budget: PdfBudget): void {
    const from = Math.max(0, pdf.length - pdfTailLength);
    const keyword = lastIndexOf(pdf.subarray(from), "startxref", pdf.length - from);
    if (keyword < 0) {
        throw malformed("The last startxref is too far from the end of the file.");
    }

    checkFileEnd(pdf, from + keyword);
    checkLinearization(pdf, budget);
}

/**
 * Checks the end of a file read to its end (review R3-W03, the server's `PdfUpdate.CheckFileEnd`).
 * @param pdf The whole file.
 * @param lastStartxref Where the keyword that closes the last revision stands.
 */
function checkFileEnd(pdf: Uint8Array, lastStartxref: number): void {
    if (pdf.length - lastStartxref > pdfTailLength) {
        throw malformed("The last startxref is too far from the end of the file.");
    }

    const skipWhite = (from: number) => {
        let at = from;
        while (at < pdf.length && isWhite(pdf[at] ?? -1)) {
            at++;
        }

        return at;
    };
    let at = skipWhite(lastStartxref + "startxref".length);
    const digits = at;
    while (at < pdf.length && (pdf[at] ?? 0) >= 0x30 && (pdf[at] ?? 0) <= 0x39) {
        at++;
    }

    at = skipWhite(at);
    if (at === digits || indexOf(pdf, "%%EOF", at, at + 5) !== at || skipWhite(at + 5) !== pdf.length) {
        throw malformed("The file does not end with startxref, its offset and %%EOF.");
    }
}

/**
 * Refuses a file whose first object is a linearization dictionary whose /L is the file's length (review R3-W03, the
 * server's `PdfUpdate.CheckLinearization`): an update always leaves a true /L shorter than the file, so a document saved
 * for fast web view can still be signed.
 *
 * Numbers count in any form, as viewers read them (review R3-X02): pdf.js takes `1.` and `12345.0` for integers, so the
 * header's numbers may be written as reals and a whole /L is compared by its value (`12345`, `12345.0`, `+12345`).
 * Nothing is truncated silently: a /L that is no number (a reference, say) or a real that is no whole number
 * (`12345.5`: PDFium truncates it, pdf.js takes the file for not linearized) cannot be read alike by every viewer and is
 * refused; a /L that names another length (stale) or none at all is used by no viewer and ignored.
 * @param pdf The whole file.
 * @param budget The budget of the reading.
 */
function checkLinearization(pdf: Uint8Array, budget: PdfBudget): void {
    const first = budget.firstObject(pdf, () => {
        const parser = new PdfParser(pdf, 0, pdf.length, budget);
        parser.skipBlank();
        return parser.tryReadNumber() !== null && parser.tryReadNumber() !== null && parser.tryReadKeyword("obj")
            ? parser.readValue(true)
            : nullValue;
    });
    const length = entryOf(first, "L");
    if (entryOf(first, "Linearized") === undefined || length === undefined) {
        return;
    }

    if (length.kind !== "number" || !Number.isInteger(length.value)) {
        throw malformed("The file's linearization dictionary names its length otherwise than by a whole number.");
    }

    if (length.value === pdf.length) {
        throw malformed("The file's linearization dictionary names its whole length: a viewer would read another cross-reference.");
    }
}

/**
 * Tells whether an entry names exactly this definition.
 * @param entry The entry.
 * @param defined The definition.
 * @returns Whether it does.
 */
function names(entry: PdfXrefEntry, defined: PdfObject): boolean {
    return defined.container < 0
        ? entry.type === 1 && entry.value === defined.offset && entry.extra === defined.generation
        : entry.type === 2 && entry.value === defined.container && entry.extra === defined.index;
}

/**
 * The generation of an entry in use (the server's `PdfXrefEntry.Generation`): an object in an object stream has
 * generation 0, its entry's third field is its index.
 * @param entry The entry.
 * @returns The generation.
 */
function generationOf(entry: PdfXrefEntry): number {
    return entry.type === 2 ? 0 : entry.extra;
}

/**
 * A stream length of an update: written in its dictionary.
 * @param value The /Length value.
 * @returns The length.
 */
function updateStreamLength(value: PdfValue | undefined): number {
    const length = integerOf(value);
    if (length === null) {
        throw malformed("A stream of the update has no direct /Length.");
    }

    return length;
}

/**
 * Tells whether a byte is a word character of a regular expression: a letter, a digit or `_`.
 * @param b The byte, or undefined outside the file.
 * @returns Whether it is.
 */
function isWord(b: number | undefined): boolean {
    return b !== undefined && ((b >= 0x30 && b <= 0x39) || (b >= 0x41 && b <= 0x5a) || b === 0x5f || (b >= 0x61 && b <= 0x7a));
}

/**
 * Tells whether a byte is white space for anything that searches the text of a file: tab to carriage return, space and
 * no-break space, as a regular expression has it, and NUL, which the PDF syntax counts as white space (ISO 32000-2
 * §7.2.3) and a regular expression does not (review R3-B01).
 * @param b The byte, or undefined outside the file.
 * @returns Whether it is.
 */
function isSpace(b: number | undefined): boolean {
    return b !== undefined && (b === 0 || (b >= 9 && b <= 13) || b === 0x20 || b === 0xa0);
}

/**
 * Tells whether a byte is a decimal digit.
 * @param b The byte, or undefined outside the file.
 * @returns Whether it is.
 */
function isDigit(b: number | undefined): boolean {
    return b !== undefined && b >= 0x30 && b <= 0x39;
}

/**
 * Where the header `12 0 obj` whose keyword stands at a position begins, as the expression `\b\d+\s+\d+\s+obj` finds it,
 * a NUL being white space too ({@link isSpace}). The bytes gone over hold no keyword, so looking back from every one of
 * them takes time linear in the file.
 * @param pdf The file.
 * @param keyword Where `obj` stands.
 * @returns The offset of its first digit, or -1 when the keyword ends no such header.
 */
function headerBefore(pdf: Uint8Array, keyword: number): number {
    let at = keyword;
    for (const expected of [isSpace, isDigit, isSpace, isDigit]) {
        const from = at;
        while (expected(pdf[at - 1])) {
            at--;
        }

        if (at === from) {
            return -1;
        }
    }

    return isWord(pdf[at - 1]) ? -1 : at;
}

/**
 * Where the objects and sections of an update stand: the offsets of their headers, of `endobj`, `xref` (also the one in
 * `startxref`) and `trailer`. An object that holds `/XRef` as pdf.js looks for it (`/XRefStm` is another name) without
 * being the cross-reference stream of its revision is refused: a rebuilding would read it as one.
 * @param pdf The file.
 * @param revisions The revisions of the update.
 * @param budget The budget of the reading.
 * @returns The offsets.
 */
function structureOf(pdf: Uint8Array, revisions: readonly PdfRevision[], budget: PdfBudget): Set<number> {
    const own = new Set<number>();
    for (const { objects, section, startxref } of revisions) {
        own.add(startxref + "start".length);
        if (section !== null && section.streamNumber < 0) {
            own.add(section.offset).add(section.trailerOffset);
        }

        for (const found of objects) {
            budget.step();
            if (found.container >= 0) {
                continue;
            }

            own.add(found.offset).add(found.end - "endobj".length);
            if (found.number === section?.streamNumber) {
                continue;
            }

            budget.bytes(found.end - found.offset);
            for (let at = indexOf(pdf, "/XRef", found.offset, found.end); at >= 0; at = indexOf(pdf, "/XRef", at + 1, found.end)) {
                if ((pdf[at + "/XRef".length] ?? 0xff) < 0x40) {
                    throw malformed("An object of the update holds /XRef: a viewer may read it as a cross-reference.");
                }
            }
        }
    }

    return own;
}

/**
 * Refuses an update whose bytes hold what a viewer that rebuilds the cross-reference from the text of the file would
 * take for an object or a trailer beside the ones read here (reviews R6-A01, R6-A02; the server's
 * `PdfUpdate.CheckNothingHidden`): a defence in depth for the whole class. Every such attack hid `4 0 obj` in a stream of
 * the update (the bytes of a certificate) and found one more structure that makes pdf.js rebuild. So wherever it stands —
 * in a stream's data as they stand in the file, a string, a name, a comment — the update holds none of these but where
 * its own objects and sections stand ({@link structureOf}):
 *
 * - `endobj` and `12 0 obj` as words, alternatives of the expression pdf.js 6.5 looks for while it rebuilds,
 *   `\b(endobj|\d+\s+\d+\s+obj|xref|trailer\s*<<)\b`;
 * - `trailer` before white space or `<<`, and any `trailer` after an `xref`. What follows the white space does not
 *   matter: pdf.js takes the word at the beginning of a line for a trailer and only then reads a dictionary after it, by
 *   its own idea of white space and comments (review R3-B01: a NUL before the `<<` passed). An `xref` alone is let
 *   through: it only makes pdf.js look for the next `trailer`, which is the update's own, and four bytes do occur by
 *   chance — once in some four billion bytes of random data, so in one of a few thousand large revocation lists, which
 *   every later signature would meet;
 * - `/XRef` in an object that is no cross-reference stream of the update.
 *
 * White space is every byte either pdf.js's expressions or the PDF syntax take for it ({@link isSpace}). In compressed or
 * DER data `12 0 obj`, the likeliest of these, occurs by chance about five times in 10^14 bytes.
 * @param pdf The whole file.
 * @param from Where the update starts.
 * @param end Where the part read ends.
 * @param revisions The revisions read.
 * @param budget The budget of the reading.
 */
function checkNothingHidden(pdf: Uint8Array, from: number, end: number, revisions: readonly PdfRevision[], budget: PdfBudget): void {
    const own = structureOf(pdf, revisions, budget);
    const holds = (word: string, at: number) => indexOf(pdf, word, at, Math.min(at + word.length, end)) === at;
    let table = false;
    for (let at = from; at < end; at++) {
        if ((at & 0xffff) === 0) {
            budget.bytes(0x10000);
        }

        let hidden = false;
        const b = pdf[at];
        if (b === 0x6f && holds("obj", at) && !isWord(pdf[at + 3])) {
            const closes = at - 3 >= from && holds("endobj", at - 3) && !isWord(pdf[at - 4]);
            const start = closes ? at - 3 : headerBefore(pdf, at);
            hidden = start >= 0 && !own.has(start);
        } else if (b === 0x78 && holds("xref", at)) {
            table ||= !own.has(at);
        } else if (b === 0x74 && holds("trailer", at) && !own.has(at)) {
            const next = at + "trailer".length;
            hidden = table || (next < end && (isSpace(pdf[next]) || holds("<<", next)));
        }

        if (hidden) {
            throw malformed("The update hides what a viewer searching the text of the file takes for an object or a trailer.");
        }
    }
}

/**
 * The incremental updates that follow a signed version, read byte by byte (the server's `PdfUpdate`): the part may
 * hold nothing but indirect objects (a stream's data skipped by its length, so nothing inside it is ever an object),
 * cross-reference sections, `startxref` and comments. Each revision is its objects, one section that lists every one
 * of them exactly where it stands and nothing else of its own, and `startxref` naming that section; the first
 * section's /Prev is the signed version's newest section and each next one's the one before. An entry that points
 * before the revision must repeat the current entry of that number, never an older definition, and no object in use
 * is freed. So every object a viewer can reach is one the check sees, and every object the check sees is the one a
 * viewer uses.
 *
 * The revisions are those a viewer reaches from the `startxref` it takes (review R6-V01): viewers search the file
 * backwards for the last `startxref`, wherever it stands, and follow it and the /Prev chain. So no comment of the
 * update may hold `startxref`, only white space may stand between the keyword and its offset, the last `startxref` of
 * the bytes read must be the one that closes the last revision, and the last `%%EOF` of a file read to its end must
 * come after it. A revision hidden in a stream's data and named by a `startxref` in a comment reaches no viewer then:
 * such a file is refused. A file read to its end must also end as every viewer finds it, and its first object may not
 * be a current linearization dictionary (review R3-W03, {@link checkViewersStartxref}).
 *
 * The update may hold none of the structures known to send a viewer to rebuild the cross-reference from the text of the
 * file (review R6-Z01): a reference to an object in use names its generation, an object stream has generation 0 and its
 * number is not used again, and the number of an object stream is neither the offset of an object of the update nor the
 * next free object of a free entry (pdf.js compares these numbers alone; review R6-A01). And whatever else might make a
 * viewer rebuild it, the update's bytes hold nothing a rebuilding would find beside the objects checked here
 * ({@link checkNothingHidden}).
 *
 * The update may have at most {@link PdfLimits.maxRevisions} revisions (review R3-W02), and the entries it keeps count
 * against the memory of the reading (review R3-W04).
 */
export class PdfUpdate {
    /** The revisions, oldest first. */
    readonly revisions: PdfRevision[] = [];

    /** The newest definition of every number the update defines. */
    private readonly newestDefinitions = new Map<number, PdfObject>();

    /** The numbers of the object streams of the revisions read so far. */
    private readonly containers = new Set<number>();

    /** Creates an empty update. */
    private constructor() {}

    /** Every object the update defines, in the order of the file. */
    get objects(): PdfObject[] {
        return this.revisions.flatMap((r) => r.objects);
    }

    /**
     * Reads the update that follows the signed version.
     * @param pdf The whole file.
     * @param from Where the update starts (the length of the signed version).
     * @param end Where the part read ends.
     * @param before The signed version.
     * @param budget The budget of the reading.
     * @returns The update.
     */
    static async read(pdf: Uint8Array, from: number, end: number, before: PdfFile, budget: PdfBudget): Promise<PdfUpdate> {
        const update = new PdfUpdate();
        const state = new Map<number, PdfXrefEntry>();
        const parser = new PdfParser(pdf, from, end, budget);
        parser.refusesStartxrefInComments = true;
        let revision: PdfRevision = { start: from, startxref: -1, end: -1, objects: [], section: null };
        let lastStartxref = -1;
        while (!parser.atEnd()) {
            budget.step();
            const at = parser.position;
            if (parser.tryReadKeyword("xref")) {
                // A row "in use at offset 0" is not taken for a reserved number here, unlike in the version that is
                // signed (review R6-D02): no writer of an update reserves numbers, and over a number the signed version
                // freed such a row would end the object PDFium still shows. It stays an entry that names no object.
                const table = readTable(parser, at, budget);
                if (revision.section !== null || entryOf(table.trailer, "XRefStm") !== undefined) {
                    throw malformed("A revision of the update has two cross-reference sections.");
                }

                revision.section = table;
                continue;
            }

            if (parser.tryReadKeyword("startxref")) {
                // A viewer reads the offset right after the keyword: nothing but white space may stand between them.
                let offset = parser.position;
                while (offset < end && isWhite(pdf[offset] ?? -1)) {
                    offset++;
                }

                if (
                    revision.section === null ||
                    (offset < end && pdf[offset] === 0x25) ||
                    parser.readInteger() !== revision.section.offset
                ) {
                    throw malformed("startxref does not name the revision's cross-reference.");
                }

                if (update.revisions.length >= budget.limits.maxRevisions) {
                    throw limit("The update has too many revisions.");
                }

                lastStartxref = at;
                revision.startxref = at;
                revision.end = parser.position;
                update.close(revision, before, state, budget);
                revision = { start: parser.position, startxref: -1, end: -1, objects: [], section: null };
                continue;
            }

            const found = readObject(parser, true, undefined, updateStreamLength);
            revision.objects.push(found);
            if (typeOf(found) === "XRef") {
                if (!found.isStream || revision.section !== null) {
                    throw malformed("A revision of the update has two cross-reference sections.");
                }

                const data = await decode(pdf, found.dataStart, found.dataLength, found.value, budget);
                revision.section = readXrefStream(found.offset, found.number, found.value, data, budget);
            } else if (typeOf(found) === "ObjStm") {
                const stream = await PdfObjectStream.open(pdf, found, budget);
                for (let index = 0; index < stream.count; index++) {
                    revision.objects.push(stream.read(index, true));
                }
            }
        }

        if (revision.objects.length > 0 || revision.section !== null || update.revisions.length === 0) {
            throw malformed("The update ends without a cross-reference and startxref.");
        }

        checkViewersStartxref(pdf, from, end, lastStartxref, budget);
        checkNothingHidden(pdf, from, end, update.revisions, budget);
        return update;
    }

    /**
     * The part of the update before one of its revisions, as a reading that ended where that revision starts reads it
     * (its revisions were read and checked the same way), so the part is not read again.
     * @param revision The revision.
     * @returns The revisions before it.
     */
    before(revision: PdfRevision): PdfUpdate {
        const part = new PdfUpdate();
        for (const earlier of this.revisions) {
            if (earlier === revision) {
                break;
            }

            part.revisions.push(earlier);
            for (const found of earlier.objects) {
                part.newestDefinitions.set(found.number, found);
            }
        }

        return part;
    }

    /**
     * The newest definition of a number in the update.
     * @param number The object number.
     * @returns The object, or undefined when the update does not define it.
     */
    newest(number: number): PdfObject | undefined {
        return this.newestDefinitions.get(number);
    }

    /**
     * Checks a finished revision against its cross-reference section and adds it.
     * @param revision The revision.
     * @param before The signed version.
     * @param state The entries the update's earlier revisions made current.
     * @param budget The budget of the reading.
     */
    private close(revision: PdfRevision, before: PdfFile, state: Map<number, PdfXrefEntry>, budget: PdfBudget): void {
        const section = revision.section;
        if (section === null) {
            throw malformed("A revision without a cross-reference.");
        }

        budget.entriesKept(section.entries.size);

        const previous = this.revisions.at(-1)?.section?.offset ?? before.startXref;
        if (previousOf(section) !== previous) {
            throw malformed("The update's /Prev does not name the cross-reference before it.");
        }

        const defined = new Map<number, PdfObject>();
        for (const found of revision.objects) {
            if (defined.has(found.number)) {
                throw malformed("A revision defines an object twice.");
            }

            defined.set(found.number, found);
            if (this.containers.has(found.number)) {
                throw malformed("The update uses the number of one of its object streams again.");
            }

            // Every object stands in the section where it is (the cross-reference stream may leave itself out).
            const entry = section.entries.get(found.number);
            if (entry !== undefined ? !names(entry, found) : found.number !== section.streamNumber || found.container >= 0) {
                throw malformed("An object of the update is not where its cross-reference points.");
            }

            // An object in use is defined again under its generation (review R6-Y02, the server's `PdfUpdate.Close`):
            // the references to it name that generation, and pdf.js, finding the trailer's /Root under another one,
            // rebuilds the cross-reference from the text of the file and reads other objects than this check. A number
            // the signed version freed keeps the generation of its last definition: the update changes the object a
            // viewer that skips the free row still reads, and the references to it name that generation.
            const current = state.get(found.number) ?? before.lastEntryInUse(found.number);
            if (current !== undefined && generationOf(current) !== found.generation) {
                throw malformed("An object of the update is defined again with another generation.");
            }
        }

        for (const [number, entry] of section.entries) {
            if (defined.has(number)) {
                continue;
            }

            if (entry.type === 0 && entry.value > 0 && (this.containers.has(entry.value) || before.isContainer(entry.value))) {
                // pdf.js may take an object that stream holds for the number, though its entry is free (review R6-A01).
                throw malformed("A free entry of the update names an object stream as the next free object.");
            }

            const current = state.get(number) ?? before.entry(number);
            if (entry.type !== 0 ? !sameEntry(entry, current) : number !== 0 && current !== undefined) {
                // An entry of an object this revision does not define repeats its current place; nothing is freed.
                throw malformed("The update's cross-reference points at another definition or frees an object.");
            }
        }

        for (const [number, entry] of section.entries) {
            if (entry.type !== 0) {
                if (!state.has(number)) {
                    budget.entriesKept(1);
                }

                state.set(number, entry);
            }
        }

        for (const found of revision.objects) {
            if (found.container >= 0) {
                this.containers.add(found.container);
            }
        }

        this.checkReferences(revision, section, before, state, budget);
        for (const found of revision.objects) {
            this.newestDefinitions.set(found.number, found);
        }

        this.revisions.push(revision);
    }

    /**
     * Checks the generations of every reference of a revision ({@link checkGeneration}) and that no object of it stands
     * at an offset that is the number of an object stream (review R6-Z01, the server's `PdfUpdate.CheckReferences`).
     * @param revision The revision.
     * @param section Its cross-reference section.
     * @param before The signed version.
     * @param state The entries of the update up to this revision.
     * @param budget The budget of the reading.
     */
    private checkReferences(
        revision: PdfRevision,
        section: PdfXrefSection,
        before: PdfFile,
        state: ReadonlyMap<number, PdfXrefEntry>,
        budget: PdfBudget,
    ): void {
        const follow = (number: number, generation: number) => {
            budget.step();
            checkGeneration(generation, state.get(number) ?? before.entry(number));
        };
        eachReference(section.trailer, follow);
        revision.objects.forEach((found) => eachReference(found.value, follow));

        // An object stream among the numbers an offset may name: one of the update up to this revision, or one the
        // entries of the signed version place an object in.
        for (const found of revision.objects) {
            budget.step();
            if (found.container < 0 && (this.containers.has(found.offset) || before.isContainer(found.offset))) {
                throw malformed("An object of the update stands at the number of an object stream.");
            }
        }
    }
}
