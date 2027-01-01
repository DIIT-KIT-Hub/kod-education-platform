/**
 * Reads the signatures of a signed PDF and tells whether the newest one covers the file but its long-term data (review
 * R6-Q01, M25). The file is read through its cross-reference ({@link PdfFile}), never by searching its text: the
 * signature dictionaries are the ones a viewer reaches — the values of the form's signature fields and every object in
 * use that is a signature dictionary — and what follows the bytes the newest signature covers is read revision by
 * revision ({@link PdfUpdate}), each object where its cross-reference says, and checked by the server's rules
 * (`PdfIncrement.CheckLongTerm`): validation data (PAdES B-LT) and document time-stamps (B-LTA) that change nothing the
 * signed version shows. What the reader cannot read (an encrypted file, a broken structure, one beyond its limits)
 * decides nothing: the reading says so ({@link PdfSignatureReading.readable}) and the caller warns or stops. The server
 * checks every signature and every update again.
 */

import {
    PdfBudget,
    PdfFile,
    type PdfLimits,
    type PdfObject,
    PdfStructureError,
    PdfUpdate,
    type PdfRevision,
    type PdfValue,
    checkFileEndsAsViewersRead,
    collectReferences,
    decode,
    entryOf,
    integerOf,
    latin1,
    malformed,
    nameAt,
    nullValue,
    pdfLimits,
    pushEach,
    same,
    typeOf,
} from "./pdfStructure";
import { changesOnlyDates } from "./pdfMetadata";

/**
 * What the reading of a signed PDF found.
 */
export interface PdfSignatureReading {
    /**
     * Whether the structure could be read. False for an encrypted file, a structure the reader cannot read (an object
     * hidden from the cross-reference, a broken update) or one beyond its limits: then nothing else is known, and
     * nothing may be taken for checked.
     */
    readonly readable: boolean;
    /** The signatures: dictionaries whose byte range is a signature's and that are no document time-stamp. */
    readonly signatures: number;
    /** The document time-stamps (PAdES B-LTA): no signer, but the library may count them. */
    readonly timeStamps: number;
    /**
     * Whether the newest signature covers every byte but its long-term data: the validation data (B-LT) and the
     * document time-stamps (B-LTA), each update changing nothing the signed version shows.
     */
    readonly signedToTheEnd: boolean;
    /**
     * The signing times the signature dictionaries claim (/M, as written: `D:20261208120000+02'00'`), of every
     * signature dictionary with a byte range in the order of the file (null where one has none).
     */
    readonly signingTimes: readonly (string | null)[];
}

/** The reading of a PDF whose structure cannot be read. */
const unreadable: PdfSignatureReading = { readable: false, signatures: 0, timeStamps: 0, signedToTheEnd: false, signingTimes: [] };

/** The byte range of a signature: `[0 first second rest]`, the gap between the parts being its /Contents. */
interface PdfByteRange {
    /** The length of the first part. */
    readonly first: number;
    /** Where the second part starts. */
    readonly second: number;
    /** The length of the second part. */
    readonly rest: number;
}

/** A signature dictionary the viewer reaches. */
interface FoundSignature {
    /** The object holding it. */
    readonly object: PdfObject;
    /** Its byte range, when it is a signature's (see {@link isValidSignature}). */
    readonly range: PdfByteRange | null;
    /** A signature, a document time-stamp, or a dictionary that claims to be a time-stamp and is none. */
    readonly kind: "signature" | "timeStamp" | "brokenTimeStamp";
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

/** The entries that make a widget draw something: its appearance, appearance characteristics, colour and border. */
const drawingKeys = ["AP", "MK", "C", "BS"];

/** The entries of the document information a signer may write again. */
const changingInfoKeys = new Set(["Producer", "Creator", "CreationDate", "ModDate"]);

/**
 * Reads the signatures of a PDF and tells whether the newest one covers it to the end.
 * @param bytes The PDF.
 * @param limits The limits of the reading (the server's by default).
 * @returns What it found; `readable` is false when the structure cannot be read.
 */
export async function readPdfSignatures(bytes: Uint8Array, limits: PdfLimits = pdfLimits): Promise<PdfSignatureReading> {
    try {
        const budget = new PdfBudget(limits);
        const file = await PdfFile.read(bytes, bytes.length, budget);
        if (entryOf(file.trailer, "Encrypt") !== undefined) {
            // Encrypted strings and object streams cannot be read without the key.
            return unreadable;
        }

        const found = findSignatures(bytes, file, budget);
        const signed = found.filter((s) => s.range !== null);
        return {
            readable: true,
            signatures: signed.filter((s) => s.kind === "signature").length,
            timeStamps: signed.filter((s) => s.kind === "timeStamp").length,
            signedToTheEnd: await signedToTheEnd(bytes, signed, budget),
            signingTimes: found
                .filter((s) => entryOf(s.object.value, "ByteRange") !== undefined)
                .map((s) => {
                    const time = entryOf(s.object.value, "M");
                    return time?.kind === "string" ? latin1(time.bytes) : null;
                }),
        };
    } catch (error) {
        if (error instanceof PdfStructureError) {
            return unreadable;
        }

        throw error;
    }
}

/**
 * Tells whether the library counted the signatures the reading found: the same number, or (when it counts document
 * time-stamps as signatures) those and the time-stamps. A signature dictionary in an update nobody signed makes the
 * reading find one more than the library knows (or the server, when the library counts it too). An unreadable
 * structure agrees with nothing.
 * @param reading What the reading found.
 * @param library What the library counted.
 * @returns Whether they agree.
 */
export function agreesWithLibrary(reading: PdfSignatureReading, library: unknown): boolean {
    return (
        reading.readable &&
        typeof library === "number" &&
        (library === reading.signatures || (reading.timeStamps > 0 && library === reading.signatures + reading.timeStamps))
    );
}

/**
 * Tells whether the newest signature of a PDF covers the whole file: the structure is readable, every signature the
 * reading finds is one the library counts, and after the bytes the newest one covers come only the validation data of
 * a long-term signature (B-LT) and document time-stamps (B-LTA).
 * @param bytes The PDF.
 * @param librarySignatures The number of signatures the library counts in it.
 * @returns True when the newest signature covers every byte but its long-term data.
 */
export async function pdfSignedToTheEnd(bytes: Uint8Array, librarySignatures: number): Promise<boolean> {
    const reading = await readPdfSignatures(bytes);
    return reading.signedToTheEnd && agreesWithLibrary(reading, librarySignatures);
}

/**
 * Finds the signature dictionaries a viewer reaches: the values of the form's signature fields (walked without
 * recursion, the field type inherited from the parents) and every object in use that is a signature dictionary, in the
 * order of the file (objects of object streams last).
 * @param pdf The file.
 * @param file The file read through its cross-reference.
 * @param budget The budget of the reading.
 * @returns What it found.
 */
function findSignatures(pdf: Uint8Array, file: PdfFile, budget: PdfBudget): FoundSignature[] {
    const objects = new Map<number, PdfObject>();
    for (const number of file.numbers()) {
        budget.step();
        const object = file.read(number);
        if (object && isSignatureDictionary(object.value)) {
            objects.set(number, object);
        }
    }

    // The form's signature fields: a value that is a signature dictionary of its own object is found above; one written
    // inside the field is no object of the file, so no byte range can leave out its /Contents (never a signature).
    const catalog = file.resolve(entryOf(file.trailer, "Root"));
    const form = file.resolve(entryOf(catalog, "AcroForm"));
    const fields = file.resolve(entryOf(form, "Fields"));
    const pending: { value: PdfValue; fieldType: string | null }[] =
        fields?.kind === "array" ? fields.items.map((value) => ({ value, fieldType: null })) : [];
    const visited = new Set<number>();
    for (let next = pending.pop(); next !== undefined; next = pending.pop()) {
        budget.step();
        if (next.value.kind === "reference" && (visited.has(next.value.number) || visited.size >= budget.limits.maxObjects)) {
            continue;
        }

        if (next.value.kind === "reference") {
            visited.add(next.value.number);
        }

        const node = file.resolve(next.value);
        const fieldType = nameAt(node, "FT") ?? next.fieldType;
        const kids = file.resolve(entryOf(node, "Kids"));
        if (kids?.kind === "array") {
            for (const value of kids.items) {
                pending.push({ value, fieldType });
            }
        }

        const value = entryOf(node, "V");
        const signature = value?.kind === "reference" ? file.get(value.number) : undefined;
        if (
            fieldType === "Sig" &&
            signature !== undefined &&
            signature.generation === (value?.kind === "reference" ? value.generation : -1)
        ) {
            objects.set(signature.number, signature);
        }
    }

    return [...objects.values()]
        .sort(
            (a, b) =>
                (a.offset < 0 ? Number.MAX_SAFE_INTEGER : a.offset) - (b.offset < 0 ? Number.MAX_SAFE_INTEGER : b.offset) ||
                a.number - b.number,
        )
        .map((object) => {
            const claimsStamp = claimsTimeStamp(object.value);
            return {
                object,
                range: isValidSignature(pdf, object),
                kind: !claimsStamp ? "signature" : isDocumentTimeStamp(object.value) ? "timeStamp" : "brokenTimeStamp",
            };
        });
}

/**
 * Tells whether a signature dictionary's byte range is a signature's: an object of the file itself (never inside an
 * object stream), its /ByteRange `[0 a b c]` within the file, its /Contents a hexadecimal string standing exactly
 * between `a` and `b`, and the whole object (its /ByteRange too) inside the bytes the range covers.
 * @param pdf The file.
 * @param object The object holding the dictionary.
 * @returns The byte range, or null when it is no signature's.
 */
function isValidSignature(pdf: Uint8Array, object: PdfObject): PdfByteRange | null {
    const range = rangeOf(object.value);
    const contents = entryOf(object.value, "Contents");
    if (
        range === null ||
        object.container >= 0 ||
        object.isStream ||
        contents?.kind !== "string" ||
        contents.start !== range.first ||
        contents.end !== range.second ||
        pdf[range.first] !== 0x3c ||
        range.second + range.rest > pdf.length ||
        object.end > range.second + range.rest
    ) {
        return null;
    }

    return range;
}

/**
 * Tells whether the newest signature covers the file but its long-term data (the server's
 * `PdfIncrement.CheckLongTerm`): from where its bytes end, revisions of validation data and of document time-stamps
 * (each covering everything before it to the end of its update) follow one another to the end of the file. What follows
 * the signed bytes is read once to the end of the file ({@link PdfUpdate}): every byte belongs to a revision a viewer
 * reaches from the last `startxref` it takes, and no comment hides another (review R6-V01).
 * @param pdf The file.
 * @param found The signature dictionaries whose byte range is a signature's.
 * @param budget The budget of the reading.
 * @returns Whether it does.
 */
async function signedToTheEnd(pdf: Uint8Array, found: readonly FoundSignature[], budget: PdfBudget): Promise<boolean> {
    const signers = found.filter((s) => s.kind === "signature");
    if (signers.length === 0) {
        return false;
    }

    // A signature lies inside the bytes it covers, so none stands after those of the newest one (a loop, never
    // Math.max(...): the signers are not spread into a call, review R6-X03).
    let at = 0;
    for (const signer of signers) {
        at = Math.max(at, signer.range ? signer.range.second + signer.range.rest : 0);
    }

    if (at === pdf.length) {
        // No update follows to check the end of the file: the server checks it with the signature's own update
        // (review R3-W03).
        checkFileEndsAsViewersRead(pdf, budget);
    }

    while (at < pdf.length) {
        // The validation data before the next time-stamp (all of it when there is none) is judged on this very reading.
        const before = await PdfFile.read(pdf, at, budget);
        const rest = await PdfUpdate.read(pdf, at, pdf.length, before, budget);
        await before.openLastDefinitions();
        const stamped = rest.revisions.find((r) => r.objects.some((o) => isSignatureDictionary(o.value)));
        if (stamped === undefined) {
            return isValidationData(new Change(before, rest, budget));
        }

        if (stamped.start > at && !isValidationData(new Change(before, rest.before(stamped), budget))) {
            return false;
        }

        const dictionary = stamped.objects.find((o) => isSignatureDictionary(o.value))?.value ?? nullValue;
        const range = rangeOf(dictionary);
        if (
            !isDocumentTimeStamp(dictionary) ||
            range === null ||
            range.second + range.rest <= stamped.start ||
            range.second + range.rest > pdf.length
        ) {
            return false;
        }

        if (!(await run(pdf, stamped.start, range.second + range.rest, budget, (change) => isHarmlessTimeStamp(change, range)))) {
            return false;
        }

        at = range.second + range.rest;
    }

    return true;
}

/**
 * Reads the signed version and the update after it and applies a rule to them.
 * @param pdf The file.
 * @param boundary Where the signed version ends.
 * @param end Where the update ends.
 * @param budget The budget of the reading.
 * @param rule The rule.
 * @returns Whether the update passes it.
 */
async function run(pdf: Uint8Array, boundary: number, end: number, budget: PdfBudget, rule: (change: Change) => boolean): Promise<boolean> {
    if (boundary <= 0 || boundary >= end || end > pdf.length) {
        throw malformed("The update is out of the file.");
    }

    const before = await PdfFile.read(pdf, boundary, budget);
    const update = await PdfUpdate.read(pdf, boundary, end, before, budget);
    await before.openLastDefinitions();
    const change = new Change(before, update, budget);
    await change.decodeMetadata(pdf);
    return rule(change);
}

/**
 * The rules of the update of a document time-stamp: the trailers keep the signed version's, exactly one signature
 * dictionary — the time-stamp whose byte range is verified — and every other object allowed.
 * @param change The signed version and the update.
 * @param range The time-stamp's byte range.
 * @returns Whether the update changes nothing the signed version shows.
 */
function isHarmlessTimeStamp(change: Change, range: PdfByteRange): boolean {
    if (!trailersKeep(change)) {
        return false;
    }

    let signatures = 0;
    for (const defined of change.update.objects) {
        if (
            isSignatureDictionary(defined.value) &&
            (++signatures > 1 || !isTheSignature(defined, range) || !isDocumentTimeStamp(defined.value))
        ) {
            return false;
        }

        const allowed = change.before.everUsed(defined.number)
            ? isAllowedRedefinition(change, defined, false)
            : isAllowedNewObject(change, defined, false);
        if (!allowed) {
            return false;
        }
    }

    if (signatures !== 1) {
        return false;
    }

    change.before.checkObjects();
    return true;
}

/**
 * The rules of the validation data after the signed bytes: new objects that are no page, annotation, field or
 * signature, the catalog with only its /DSS changed, the document information's producer and dates; and every new
 * object part of the document security store (review R3-X01, {@link servesTheStore}).
 * @param change The signed bytes and what follows them.
 * @returns Whether it is validation data only.
 */
function isValidationData(change: Change): boolean {
    const accepted =
        trailersKeep(change) &&
        change.update.objects.every((defined) =>
            change.before.everUsed(defined.number)
                ? isAllowedRedefinition(change, defined, true)
                : isAllowedNewObject(change, defined, true),
        ) &&
        servesTheStore(change);
    if (accepted) {
        change.before.checkObjects();
    }

    return accepted;
}

/**
 * Tells whether every new object of validation data belongs to the document security store (review R3-X01): reached
 * from the /DSS of a catalog the update writes (the store, its certificates, OCSP responses, CRLs and VRI entries),
 * through new objects only, or the update's own structure — a cross-reference stream of a revision, an object stream
 * holding its objects — or a new document information its trailers name (whose content {@link trailersKeep} judges),
 * or a copy of the document information nothing refers to that holds only its producer, creator and dates (which the
 * IIT library writes beside the validation data: {@link isInformationCopy}). Validation data adds nothing else: a new object the store does not name can only be reached from what the signed
 * version shows, so it is refused. (A number the signed version freed after it had been in use is no new object at all:
 * a viewer that skips the free row still reads it, so defining it again is a change of it, judged by
 * {@link isAllowedRedefinition}; and the references of its last definition count, review R6-Y01.)
 * @param change The signed bytes and the validation data.
 * @returns Whether it does.
 */
function servesTheStore(change: Change): boolean {
    // Every definition of each new number (one per revision at most), and the update's own structure.
    const definitions = new Map<number, PdfValue[]>();
    const streams = new Set<number>();
    const own = new Set<number>();
    const pending: PdfValue[] = [];
    for (const defined of change.update.objects) {
        change.budget.step();
        if (defined.number === change.rootNumber) {
            pending.push(entryOf(defined.value, "DSS") ?? nullValue);
        } else if (!change.before.everUsed(defined.number)) {
            const values = definitions.get(defined.number) ?? [];
            values.push(defined.value);
            definitions.set(defined.number, values);
            if (defined.isStream) {
                streams.add(defined.number);
            }
        }

        if (defined.container >= 0) {
            own.add(defined.container);
        }
    }

    // What the update itself refers to: its trailers and every object it defines.
    const referencedByUpdate = new Set<number>();
    for (const revision of change.update.revisions) {
        own.add(revision.section?.streamNumber ?? -1).add(numberOf(entryOf(revision.section?.trailer, "Info")));
        if (revision.section?.trailer !== undefined) {
            collectReferences(revision.section.trailer, referencedByUpdate);
        }
    }

    for (const defined of change.update.objects) {
        change.budget.step();
        collectReferences(defined.value, referencedByUpdate);
    }

    // A copy of the document information nothing refers to (the IIT library writes one beside the validation data):
    // it draws nothing and nobody reads it.
    for (const [number, values] of definitions) {
        change.budget.step();
        if (
            !streams.has(number) &&
            !referencedByUpdate.has(number) &&
            !change.before.isReferenced(number) &&
            values.every(isInformationCopy)
        ) {
            own.add(number);
        }
    }

    // What the stores reach through new objects (the values of a number taken once).
    for (let value = pending.pop(); value !== undefined; value = pending.pop()) {
        const references = new Set<number>();
        collectReferences(value, references);
        for (const number of references) {
            change.budget.step();
            const values = definitions.get(number);
            if (values !== undefined) {
                definitions.delete(number);
                pushEach(pending, values);
            }
        }
    }

    // Whatever is left is a new object no store reaches.
    return [...definitions.keys()].every((number) => own.has(number));
}

/**
 * Checks the trailers of the update: the same root and encryption; the document information the same or a new one
 * that changes only what {@link isAllowedInfo} allows.
 *
 * And a /Size above every object (review R6-Y03, the server's rule of review R3-X04): ISO 32000-2 §7.5.5 makes /Size
 * one more than the highest number of the whole file, and a reader ignores an entry whose number is not below it —
 * PDFium drops every object from the newest trailer's /Size on. So each revision's /Size is a direct integer, never
 * smaller than the signed version's, and above every number in use after that revision (the signed version's, its
 * freed numbers' last definitions and the update's, objects in object streams too); and when the signed version names
 * a /Size, every object it uses lies below it.
 * @param change The change.
 * @returns Whether they keep it.
 */
function trailersKeep(change: Change): boolean {
    const was = change.before.trailer;
    const given = entryOf(was, "Size");
    const signedSize = given === undefined ? 0 : integerOf(given);
    let highest = change.before.highestInUse();
    if (signedSize === null || (given !== undefined && signedSize <= highest)) {
        return false;
    }

    return change.update.revisions.every((revision: PdfRevision) => {
        const trailer = revision.section?.trailer;
        for (const defined of revision.objects) {
            highest = Math.max(highest, defined.number);
        }

        const size = integerOf(entryOf(trailer, "Size"));
        if (size === null || size < signedSize || size <= highest) {
            return false;
        }

        if (
            !same(entryOf(trailer, "Root"), entryOf(was, "Root"), change.budget) ||
            !same(entryOf(trailer, "Encrypt"), entryOf(was, "Encrypt"), change.budget)
        ) {
            return false;
        }

        const info = entryOf(trailer, "Info");
        const former = entryOf(was, "Info");
        if (info === undefined || same(info, former, change.budget)) {
            return true;
        }

        if (namesNothing(change, info) && (former === undefined || namesNothing(change, former))) {
            return true;
        }

        const written = info.kind === "reference" ? change.update.newest(info.number) : undefined;
        return (
            info.kind === "reference" &&
            change.isNew(info.number) &&
            written !== undefined &&
            isAllowedInfo(change.before.resolve(entryOf(was, "Info")), written, change.budget)
        );
    });
}

/**
 * Tells whether a trailer's /Info names an object nobody wrote: a reference to a number the signed version never used
 * and the update does not define, the null object for every viewer under any generation. The IIT library writes such a
 * trailer when the file it signs has no document information (`/Info N 0 R` with the signed version's /Size as the
 * number, then `/Info N 1 R` with the validation data). Accepted only while the signed version has no information
 * either; the number stays unwritten, since a later update that defines it defines an object the file refers to (the
 * server's `NamesNothing`).
 * @param change The change.
 * @param info The trailer's /Info.
 * @returns Whether it names nothing.
 */
function namesNothing(change: Change, info: PdfValue): boolean {
    return info.kind === "reference" && !change.before.everUsed(info.number) && change.update.newest(info.number) === undefined;
}

/**
 * Decides whether an object of the signed version may be defined again: one in use, or one a section of the signed
 * version freed after it had been in use, compared with its newest definition in use (review R3-X01: PDFium skips a
 * classic table's free row whatever its generation, so for it that definition stands and the update's replaces it; a
 * cross-reference stream's free entry frees it there, but the reading keeps the object alive in every case, so it sees at
 * least what any viewer sees; review R6-Z05).
 * @param change The change.
 * @param defined The new definition.
 * @param validationData Whether only validation data may follow.
 * @returns Whether it is allowed.
 */
function isAllowedRedefinition(change: Change, defined: PdfObject, validationData: boolean): boolean {
    const number = defined.number;
    const was = change.before.lastDefinition(number);
    if (was === undefined || isSignatureDictionary(defined.value)) {
        return false;
    }

    if (number === change.rootNumber) {
        return isAllowedCatalog(change, defined, validationData);
    }

    if (number === change.infoNumber) {
        return isAllowedInfo(was.value, defined, change.budget);
    }

    if (validationData || was.isStream !== defined.isStream) {
        return false;
    }

    // The form, its list of fields, the metadata and a page's list of annotations, each only where nothing else of the
    // signed version refers to it.
    if (number === change.formNumber) {
        return isAllowedForm(change, was.value, defined.value);
    }

    if (number === change.fieldsNumber) {
        return (
            change.before.referenceCount(number) === 1 &&
            growsBy(was.value, defined.value, (r) => change.isNewSignatureField(r), change.budget)
        );
    }

    if (number === change.metadataNumber) {
        // The stream's dictionary keeps every entry but how its data is written, and the XMP only its dates, tool,
        // producer and instance (review R3-V05).
        return (
            was.isStream &&
            typeOf(was) === "Metadata" &&
            typeOf(defined) === "Metadata" &&
            change.before.referenceCount(number) === 1 &&
            sameExcept(defined.value, was.value, ["Length", "Filter", "DecodeParms"], change.budget) &&
            change.metadataChangesOnlyDates()
        );
    }

    if (was.isStream) {
        return false;
    }

    if (typeOf(was) === "Page") {
        return isAllowedPage(change, was.value, defined.value);
    }

    if (was.value.kind === "array" && change.isAnnotationList(number)) {
        return (
            change.before.referenceCount(number) === 1 &&
            growsBy(was.value, defined.value, (r) => change.isNewSignatureWidget(r), change.budget)
        );
    }

    return isSigning(change, was.value, defined.value);
}

/**
 * Decides whether a new object is allowed.
 * @param change The change.
 * @param defined The object.
 * @param validationData Whether only validation data may follow.
 * @returns Whether it is allowed.
 */
function isAllowedNewObject(change: Change, defined: PdfObject, validationData: boolean): boolean {
    // The signed version refers to it already: a viewer follows that reference to what the update defines.
    if (change.before.isReferenced(defined.number)) {
        return false;
    }

    const value = defined.value;
    const type = typeOf(defined);
    if (isSignatureDictionary(value)) {
        return !validationData;
    }

    if (type === "Catalog" || type === "Page") {
        return false;
    }

    if (type === "Pages") {
        // Some signers write the catalog again with an exact copy of the root of the page tree.
        return !validationData && !defined.isStream && same(value, change.pageRoot, change.budget);
    }

    const subtype = nameAt(value, "Subtype");
    if (!defined.isStream && subtype !== null && drawingAnnotations.has(subtype)) {
        return false;
    }

    if (type === "Annot" || isFieldOrWidget(value)) {
        return !validationData && change.isNewSignatureFieldOrWidget(defined);
    }

    return true;
}

/**
 * Checks the catalog written again: every entry the same but the document security store and, with a time-stamp, the
 * form and a copy of the page tree's root.
 * @param change The change.
 * @param defined The new catalog.
 * @param validationData Whether only the store may change.
 * @returns Whether it is allowed.
 */
function isAllowedCatalog(change: Change, defined: PdfObject, validationData: boolean): boolean {
    const now = defined.value;
    const was = change.catalog;
    if (
        defined.isStream ||
        now.kind !== "dictionary" ||
        !sameExcept(now, was, validationData ? ["DSS"] : ["DSS", "AcroForm", "Pages"], change.budget)
    ) {
        return false;
    }

    if (validationData) {
        return true;
    }

    const pages = entryOf(now, "Pages");
    if (
        !same(pages, entryOf(was, "Pages"), change.budget) &&
        !(pages?.kind === "reference" && change.isNew(pages.number) && same(change.resolve(pages), change.pageRoot, change.budget))
    ) {
        return false;
    }

    const form = entryOf(now, "AcroForm");
    if (same(form, entryOf(was, "AcroForm"), change.budget)) {
        return true;
    }

    return (
        form !== undefined &&
        (form.kind !== "reference" || change.isNew(form.number)) &&
        isAllowedForm(change, change.before.resolve(entryOf(was, "AcroForm")), change.resolve(form))
    );
}

/**
 * Checks the form: every entry the same (no /XFA, no /NeedAppearances added) but the signature flags and the fields,
 * which only grow by new signature fields.
 * @param change The change.
 * @param was The signed version's form, or undefined.
 * @param now The new form.
 * @returns Whether it is allowed.
 */
function isAllowedForm(change: Change, was: PdfValue | undefined, now: PdfValue | undefined): boolean {
    const before: PdfValue = was?.kind === "dictionary" ? was : { kind: "dictionary", entries: new Map() };
    const flags = entryOf(now, "SigFlags");
    if (
        now?.kind !== "dictionary" ||
        !sameExcept(now, before, ["Fields", "SigFlags"], change.budget) ||
        (flags !== undefined && integerOf(flags) === null)
    ) {
        return false;
    }

    return growsBy(
        change.before.resolve(entryOf(before, "Fields")),
        change.resolve(entryOf(now, "Fields")),
        (r) => change.isNewSignatureField(r),
        change.budget,
    );
}

/**
 * Checks a page written again: every entry the same but the annotations, which only grow by signature widgets.
 * @param change The change.
 * @param was The signed version's page.
 * @param now The new page.
 * @returns Whether it is allowed.
 */
function isAllowedPage(change: Change, was: PdfValue, now: PdfValue): boolean {
    return (
        now.kind === "dictionary" &&
        sameExcept(now, was, ["Annots"], change.budget) &&
        growsBy(
            change.before.resolve(entryOf(was, "Annots")),
            change.resolve(entryOf(now, "Annots")),
            (r) => change.isNewSignatureWidget(r),
            change.budget,
        )
    );
}

/**
 * Checks the document information written again: only its producer, creator and dates change, as strings.
 * @param was The signed version's information, or undefined.
 * @param defined The new information.
 * @param budget The budget of the reading.
 * @returns Whether it is allowed.
 */
function isAllowedInfo(was: PdfValue | undefined, defined: PdfObject, budget: PdfBudget): boolean {
    const now = defined.value;
    const before = was?.kind === "dictionary" ? was.entries : new Map<string, PdfValue>();
    if (defined.isStream || now.kind !== "dictionary") {
        return false;
    }

    return [...new Set([...now.entries.keys(), ...before.keys()])].every((key) => {
        budget.step();
        const value = now.entries.get(key);
        return changingInfoKeys.has(key) ? value === undefined || value.kind === "string" : same(value, before.get(key), budget);
    });
}

/**
 * Tells whether a value is a copy of the document information that holds only what an update may change in it: the
 * producer, the creator and the dates, each a string (the IIT library writes one, referred to by nothing, beside the
 * validation data of a B-LT signature).
 * @param value The value of the object (never a stream's: the caller leaves streams out).
 * @returns Whether it is such a copy.
 */
function isInformationCopy(value: PdfValue): boolean {
    return value.kind === "dictionary" && [...value.entries].every(([key, entry]) => changingInfoKeys.has(key) && entry.kind === "string");
}

/**
 * Checks an unsigned signature field of the signed version that is signed now: only its value is added, a new
 * signature dictionary.
 * @param change The change.
 * @param was The signed version's definition.
 * @param now The new definition.
 * @returns Whether it is allowed.
 */
function isSigning(change: Change, was: PdfValue, now: PdfValue): boolean {
    const signature = entryOf(now, "V");
    return (
        was.kind === "dictionary" &&
        nameAt(was, "FT") === "Sig" &&
        entryOf(was, "V") === undefined &&
        now.kind === "dictionary" &&
        sameExcept(now, was, ["V"], change.budget) &&
        signature?.kind === "reference" &&
        change.isNew(signature.number) &&
        isSignatureDictionary(change.resolve(signature))
    );
}

/** A reference: an object number and a generation. */
interface Reference {
    /** The object number. */
    readonly number: number;
    /** The generation. */
    readonly generation: number;
}

/**
 * Reads the references of a list.
 * @param list The list: an array of references, null or absent (empty).
 * @param budget The budget of the reading: every item counts (review R3-W02).
 * @returns The references by `number generation`, or null when it is no such list.
 */
function referencesOf(list: PdfValue | undefined, budget: PdfBudget): Map<string, Reference> | null {
    if (list === undefined || list.kind === "null") {
        return new Map();
    }

    if (list.kind !== "array") {
        return null;
    }

    const references = new Map<string, Reference>();
    for (const item of list.items) {
        budget.step();
        if (item.kind !== "reference") {
            return null;
        }

        references.set(`${item.number} ${item.generation}`, item);
    }

    return references;
}

/**
 * Checks that a list (of fields or annotations) keeps every reference it had and adds only references to new objects
 * the rule accepts.
 * @param was The signed version's list, or undefined.
 * @param now The new list, or undefined.
 * @param accepts Accepts an added object by its reference.
 * @param budget The budget of the reading.
 * @returns Whether it does.
 */
function growsBy(
    was: PdfValue | undefined,
    now: PdfValue | undefined,
    accepts: (reference: Reference) => boolean,
    budget: PdfBudget,
): boolean {
    const before = referencesOf(was, budget);
    const after = referencesOf(now, budget);
    if (before === null || after === null || [...before.keys()].some((key) => !after.has(key))) {
        return false;
    }

    return [...after].every(([key, reference]) => before.has(key) || accepts(reference));
}

/**
 * Compares two dictionaries entry by entry, but for some keys.
 * @param now One dictionary.
 * @param was The other.
 * @param except The keys left out.
 * @param budget The budget of the reading: every key counts (review R3-W02: the rules compare the dictionaries of every
 * revision, so a large one compared again and again spends the deadline).
 * @returns Whether every other entry is the same (or absent in both).
 */
function sameExcept(now: PdfValue, was: PdfValue, except: readonly string[], budget: PdfBudget): boolean {
    const keys = new Set([
        ...(now.kind === "dictionary" ? now.entries.keys() : []),
        ...(was.kind === "dictionary" ? was.entries.keys() : []),
    ]);
    return [...keys].every((key) => {
        budget.step();
        return except.includes(key) || same(entryOf(now, key), entryOf(was, key), budget);
    });
}

/**
 * Tells whether a value is a signature dictionary (a signature or a document time-stamp).
 * @param value The value.
 * @returns Whether it is.
 */
function isSignatureDictionary(value: PdfValue | undefined): boolean {
    const type = nameAt(value, "Type");
    return value?.kind === "dictionary" && (value.entries.has("ByteRange") || type === "Sig" || type === "DocTimeStamp");
}

/**
 * Tells whether a signature dictionary says it is a document time-stamp (its type or its sub-filter).
 * @param value The signature dictionary.
 * @returns Whether it does.
 */
function claimsTimeStamp(value: PdfValue): boolean {
    return nameAt(value, "Type") === "DocTimeStamp" || nameAt(value, "SubFilter") === "ETSI.RFC3161";
}

/**
 * Tells whether a signature dictionary is a document time-stamp: the sub-filter /ETSI.RFC3161 and the type
 * /DocTimeStamp or none.
 * @param value The signature dictionary.
 * @returns Whether it is.
 */
function isDocumentTimeStamp(value: PdfValue): boolean {
    return (
        nameAt(value, "SubFilter") === "ETSI.RFC3161" && (entryOf(value, "Type") === undefined || nameAt(value, "Type") === "DocTimeStamp")
    );
}

/**
 * Reads the byte range of a signature dictionary: `[0 a b c]` with a gap between the two parts.
 * @param value The signature dictionary.
 * @returns The byte range, or null when it is no such range.
 */
function rangeOf(value: PdfValue): PdfByteRange | null {
    const range = entryOf(value, "ByteRange");
    if (range?.kind !== "array" || range.items.length !== 4) {
        return null;
    }

    const [start, first, second, rest] = range.items.map(integerOf);
    if (start !== 0 || first == null || second == null || rest == null || first <= 0 || second <= first || rest < 0) {
        return null;
    }

    return { first, second, rest };
}

/**
 * Checks that a signature dictionary is the one whose byte range is verified: in the file itself, its /ByteRange that
 * range and its /Contents exactly the bytes the range leaves out.
 * @param defined The signature dictionary.
 * @param range The byte range.
 * @returns Whether it is.
 */
function isTheSignature(defined: PdfObject, range: PdfByteRange): boolean {
    const own = rangeOf(defined.value);
    const contents = entryOf(defined.value, "Contents");
    return (
        defined.container < 0 &&
        own !== null &&
        own.first === range.first &&
        own.second === range.second &&
        own.rest === range.rest &&
        contents?.kind === "string" &&
        contents.start === range.first &&
        contents.end === range.second
    );
}

/**
 * Tells whether a dictionary is a form field or a widget.
 * @param value The value.
 * @returns Whether it is.
 */
function isFieldOrWidget(value: PdfValue): boolean {
    return (
        value.kind === "dictionary" &&
        (value.entries.has("FT") ||
            nameAt(value, "Subtype") === "Widget" ||
            (value.entries.has("T") && (value.entries.has("Kids") || value.entries.has("Parent"))))
    );
}

/**
 * Tells whether a widget draws nothing a viewer shows: a rectangle of no area, or hidden (or not shown on screen and not
 * printed).
 * @param widget The widget.
 * @returns Whether it does.
 */
function isInvisible(widget: PdfValue): boolean {
    const rect = entryOf(widget, "Rect");
    if (rect?.kind === "array" && rect.items.length === 4 && rect.items.every((item) => item.kind === "number")) {
        const [x1, y1, x2, y2] = rect.items.map((item) => (item.kind === "number" ? item.value : NaN));
        if (x1 === x2 || y1 === y2) {
            return true;
        }
    }

    const flags = integerOf(entryOf(widget, "F"));
    const hidden = 2;
    const print = 4;
    const noView = 32;
    const toggleNoView = 256;
    return flags !== null && ((flags & hidden) !== 0 || ((flags & noView) !== 0 && (flags & (print | toggleNoView)) === 0));
}

/**
 * The signed version and the update being compared, with what the rules look up in them.
 */
class Change {
    /** The lists of annotations of the signed version's pages, once read. */
    private annotationLists: Set<number> | null = null;

    /** The decoded metadata of the signed version and of the update, when the update writes it again. */
    private metadata: { readonly was: Uint8Array; readonly now: Uint8Array } | null = null;

    /**
     * Creates the change.
     * @param before The signed version.
     * @param update The update.
     * @param budget The budget of the reading.
     */
    constructor(
        readonly before: PdfFile,
        readonly update: PdfUpdate,
        readonly budget: PdfBudget,
    ) {}

    /** The number of the catalog. */
    get rootNumber(): number {
        const root = entryOf(this.before.trailer, "Root");
        if (root?.kind !== "reference") {
            throw malformed("The trailer has no /Root.");
        }

        return root.number;
    }

    /** The signed version's catalog. */
    get catalog(): PdfValue {
        const catalog = this.before.resolve(entryOf(this.before.trailer, "Root"));
        if (catalog?.kind !== "dictionary") {
            throw malformed("The catalog is no dictionary.");
        }

        return catalog;
    }

    /** The number of the document information, or -1. */
    get infoNumber(): number {
        return numberOf(entryOf(this.before.trailer, "Info"));
    }

    /** The number of the form, or -1 when it is no object of its own. */
    get formNumber(): number {
        return numberOf(entryOf(this.catalog, "AcroForm"));
    }

    /** The number of the form's list of fields, or -1 when it is no object of its own. */
    get fieldsNumber(): number {
        return numberOf(entryOf(this.before.resolve(entryOf(this.catalog, "AcroForm")), "Fields"));
    }

    /** The number of the document's metadata stream, or -1. */
    get metadataNumber(): number {
        return numberOf(entryOf(this.catalog, "Metadata"));
    }

    /**
     * Decodes the metadata of the signed version and of the update when the update writes it again (decoding is
     * asynchronous, the rules are not).
     * @param pdf The file.
     */
    async decodeMetadata(pdf: Uint8Array): Promise<void> {
        const number = this.metadataNumber;
        const was = number >= 0 ? this.before.get(number) : undefined;
        const now = number >= 0 ? this.update.newest(number) : undefined;
        if (was?.isStream === true && now?.isStream === true) {
            this.metadata = {
                was: await decode(pdf, was.dataStart, was.dataLength, was.value, this.budget),
                now: await decode(pdf, now.dataStart, now.dataLength, now.value, this.budget),
            };
        }
    }

    /**
     * Tells whether the update's metadata differs from the signed version's only in the properties a signer may write
     * again ({@link Change.decodeMetadata} must have run).
     * @returns Whether it does.
     */
    metadataChangesOnlyDates(): boolean {
        return this.metadata !== null && changesOnlyDates(this.metadata.was, this.metadata.now, this.budget);
    }

    /** The root of the signed version's page tree. */
    get pageRoot(): PdfValue | undefined {
        return this.before.resolve(entryOf(this.catalog, "Pages"));
    }

    /**
     * Tells whether the update defines a number the signed version never used (a freed number it once used is no new
     * one: review R3-X01).
     * @param number The object number.
     * @returns Whether it does.
     */
    isNew(number: number): boolean {
        return !this.before.everUsed(number) && this.update.newest(number) !== undefined;
    }

    /**
     * Follows a reference to the value it names after the update.
     * @param value The value.
     * @returns The value it names (the null object for a number nobody defines).
     */
    resolve(value: PdfValue | undefined): PdfValue | undefined {
        if (value?.kind !== "reference") {
            return value;
        }

        const found = this.update.newest(value.number);
        if (found === undefined) {
            return this.before.resolve(value);
        }

        return found.generation === value.generation ? found.value : nullValue;
    }

    /**
     * Tells whether an object of the signed version is the list of annotations of one of its pages.
     * @param number The object number.
     * @returns Whether it is.
     */
    isAnnotationList(number: number): boolean {
        this.annotationLists ??= this.readAnnotationLists();
        return this.annotationLists.has(number);
    }

    /**
     * Tells whether a reference names a new signature field.
     * @param reference The reference.
     * @returns Whether it does.
     */
    isNewSignatureField(reference: Reference): boolean {
        const field = this.update.newest(reference.number);
        return (
            this.isNew(reference.number) &&
            field !== undefined &&
            field.generation === reference.generation &&
            nameAt(field.value, "FT") === "Sig" &&
            this.isNewSignatureFieldOrWidget(field)
        );
    }

    /**
     * Tells whether a reference names a new widget of a signature field.
     * @param reference The reference.
     * @returns Whether it does.
     */
    isNewSignatureWidget(reference: Reference): boolean {
        const widget = this.update.newest(reference.number);
        return (
            this.isNew(reference.number) &&
            widget !== undefined &&
            widget.generation === reference.generation &&
            nameAt(widget.value, "Subtype") === "Widget" &&
            this.isNewSignatureFieldOrWidget(widget)
        );
    }

    /**
     * Checks a new signature field or widget: only the entries of a signature field, a signature field itself or the
     * widget of a new one, its value a new signature dictionary, and nothing drawn unless it is invisible.
     * @param defined The object.
     * @returns Whether it is allowed.
     */
    isNewSignatureFieldOrWidget(defined: PdfObject): boolean {
        const value = defined.value;
        if (
            defined.isStream ||
            value.kind !== "dictionary" ||
            ![...value.entries.keys()].every((key) => fieldKeys.has(key)) ||
            (value.entries.has("Type") && nameAt(value, "Type") !== "Annot") ||
            (value.entries.has("Subtype") && nameAt(value, "Subtype") !== "Widget")
        ) {
            return false;
        }

        if (!value.entries.has("FT")) {
            // A widget of a new signature field, without fields of its own.
            const parent = entryOf(value, "Parent");
            if (
                value.entries.has("Kids") ||
                parent?.kind !== "reference" ||
                !this.isNew(parent.number) ||
                nameAt(this.resolve(parent), "FT") !== "Sig"
            ) {
                return false;
            }
        } else {
            const kids = entryOf(value, "Kids");
            const widgets = kids === undefined ? null : referencesOf(kids, this.budget);
            if (
                nameAt(value, "FT") !== "Sig" ||
                (kids !== undefined && (widgets === null || [...widgets.values()].some((kid) => !this.isNew(kid.number))))
            ) {
                return false;
            }
        }

        const signature = entryOf(value, "V");
        if (
            signature !== undefined &&
            !(signature.kind === "reference" && this.isNew(signature.number) && isSignatureDictionary(this.resolve(signature)))
        ) {
            return false;
        }

        return !drawingKeys.some((key) => value.entries.has(key)) || isInvisible(value);
    }

    /**
     * Reads the lists of annotations of the signed version's pages that are objects of their own, walking the page
     * tree without recursion.
     * @returns Their numbers.
     */
    private readAnnotationLists(): Set<number> {
        const lists = new Set<number>();
        const visited = new Set<number>();
        const root = entryOf(this.catalog, "Pages");
        const pending: PdfValue[] = root?.kind === "reference" ? [root] : [];
        for (let node = pending.pop(); node !== undefined; node = pending.pop()) {
            this.budget.step();
            if (node.kind !== "reference" || visited.has(node.number)) {
                continue;
            }

            visited.add(node.number);
            const page = this.before.resolve(node);
            const kids = entryOf(page, "Kids");
            const annotations = entryOf(page, "Annots");
            if (kids?.kind === "array") {
                pushEach(
                    pending,
                    kids.items.filter((kid) => kid.kind === "reference"),
                );
            } else if (annotations?.kind === "reference") {
                lists.add(annotations.number);
            }
        }

        return lists;
    }
}

/**
 * The object number a value refers to.
 * @param value The value.
 * @returns The number, or -1 when it is no reference.
 */
function numberOf(value: PdfValue | undefined): number {
    return value?.kind === "reference" ? value.number : -1;
}
