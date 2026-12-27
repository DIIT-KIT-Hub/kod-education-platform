import { i18n, type MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { SignAlgorithm, SignFormat, SignLevel, SignPackaging } from "./client";
import { isCumulative } from "./previousVersion";

/**
 * A format of a qualified signature the library makes.
 */
export interface FormatInfo {
    readonly id: SignFormat;
    /** The short name (summaries, the card of a document). */
    readonly title: string;
    /** The description of the format, shown in the choice. */
    readonly label: MessageDescriptor;
    /** Whether the format has a packaging choice (CAdES, XAdES). */
    readonly packaging: boolean;
    /** Whether it signs several files at once. */
    readonly multiple: boolean;
    /** Whether it signs PDF files only. */
    readonly pdf: boolean;
    /** Whether it is the recommended format (ASiC-E). */
    readonly recommended: boolean;
}

/**
 * Every format of a qualified signature, in the order of the choice.
 */
export const formats: readonly FormatInfo[] = [
    {
        id: "XAdES",
        title: "XAdES",
        label: msg`XAdES. Дані та підпис зберігаються в XML-файлі (*.xml)`,
        packaging: true,
        multiple: true,
        pdf: false,
        recommended: false,
    },
    {
        id: "PAdES",
        title: "PAdES",
        label: msg`PAdES. Дані та підпис зберігаються в PDF-файлі (*.pdf)`,
        packaging: false,
        multiple: false,
        pdf: true,
        recommended: false,
    },
    {
        id: "CAdES",
        title: "CAdES",
        label: msg`CAdES. Дані та підпис зберігаються в CMS-файлі (*.p7s)`,
        packaging: true,
        multiple: false,
        pdf: false,
        recommended: false,
    },
    {
        id: "AsicE",
        title: "ASiC-E",
        label: msg`ASiC-E. Дані та підпис зберігаються в архіві (розширений формат)`,
        packaging: false,
        multiple: true,
        pdf: false,
        recommended: true,
    },
    {
        id: "AsicS",
        title: "ASiC-S",
        label: msg`ASiC-S. Дані та підпис зберігаються в архіві (простий формат)`,
        packaging: false,
        multiple: false,
        pdf: false,
        recommended: false,
    },
];

/** The recommended format, ASiC-E: the file wizard chooses it first. */
export const recommendedFormat: SignFormat = "AsicE";

/**
 * The packagings of CAdES and XAdES («Розміщення підпису»): detached, or enveloped — the data in the CAdES file, the XAdES
 * signature inside the signed XML document.
 */
export const packagings: readonly { readonly id: SignPackaging; readonly title: MessageDescriptor }[] = [
    { id: "Detached", title: msg`Підпис та дані в окремих файлах (detached)` },
    { id: "Enveloped", title: msg`Підпис та дані в одному файлі (enveloped)` },
];

/**
 * The signing algorithms of a DSTU 4145 key («Алгоритм підпису»); the first is the default. ECDSA and RSA keys
 * sign with their own algorithm whatever is chosen.
 */
export const algorithms: readonly { readonly id: SignAlgorithm; readonly title: MessageDescriptor }[] = [
    { id: "DSTU7564", title: msg`ДСТУ 4145 з ДСТУ 7564` },
    { id: "GOST34311", title: msg`ДСТУ 4145 з ГОСТ 34.311` },
];

/** The algorithm chosen until the signer picks another. */
export const defaultAlgorithm: SignAlgorithm = "DSTU7564";

/**
 * The kind of a signature: CAdES and XAdES stand alone or inside an ASiC container, PAdES only in a PDF. It decides
 * which levels («Рівень підпису») are offered.
 */
export type SignatureKind = "CAdES" | "XAdES" | "PAdES";

/**
 * The kinds of signature an ASiC container may hold («Формат підпису в контейнері»).
 */
export const containerKinds: readonly ("CAdES" | "XAdES")[] = ["CAdES", "XAdES"];

/**
 * A signature level with its name in the choice.
 */
export interface LevelInfo {
    readonly id: SignLevel;
    /** The name of the level, shown in the choice. */
    readonly title: MessageDescriptor;
}

/**
 * The levels of each kind of signature, highest first; the default of CAdES is the first, of XAdES and PAdES B-LT.
 */
export const levels: Readonly<Record<SignatureKind, readonly LevelInfo[]>> = {
    CAdES: [
        { id: "XL-CSK", title: msg`CAdES-X Long — довгостроковий, з повними даними надавача для перевірки` },
        { id: "XL", title: msg`CAdES-X Long — довгостроковий, з повними даними для перевірки` },
        { id: "C", title: msg`CAdES-C — додається посилання на повні дані для перевірки` },
        { id: "T", title: msg`CAdES-T — додається позначка часу` },
        { id: "BES", title: msg`CAdES-BES — базова перевірка достовірності й цілісності даних` },
    ],
    XAdES: [
        { id: "B-LTA", title: msg`XAdES-B-LTA — підпис для тривалого (архівного) зберігання` },
        { id: "B-LT", title: msg`XAdES-B-LT — додаються повні дані для перевірки` },
        { id: "B-T", title: msg`XAdES-B-T — додається позначка часу` },
        { id: "B-B", title: msg`XAdES-B-B — базова перевірка достовірності й цілісності даних` },
    ],
    PAdES: [
        { id: "B-LTA", title: msg`PAdES-B-LTA — підпис для тривалого (архівного) зберігання` },
        { id: "B-LT", title: msg`PAdES-B-LT — додаються повні дані для перевірки` },
        { id: "B-T", title: msg`PAdES-B-T — додається позначка часу` },
        { id: "B-B", title: msg`PAdES-B-B — базова перевірка достовірності й цілісності даних` },
    ],
};

/**
 * The signature the author of a document's route chose: every signer signs with it.
 */
export interface FixedParameters {
    readonly format: SignFormat;
    readonly packaging: SignPackaging;
    readonly level: SignLevel;
    /** Whether the document goes to recipients in the EU: only an ECDSA or RSA key signs it. */
    readonly international?: boolean | undefined;
}

/**
 * Tells whether a format is an ASiC container (its signature inside is CAdES or XAdES, as its level says).
 * @param format The format.
 * @returns Whether it is ASiC-S or ASiC-E.
 */
export function isContainer(format: string): boolean {
    return format === "AsicS" || format === "AsicE";
}

/**
 * Tells whether a level is one of CAdES (the others are the baseline levels of XAdES and PAdES).
 * @param level The level.
 * @returns Whether it is a CAdES level.
 */
export function isCadesLevel(level: string | null | undefined): boolean {
    return levels.CAdES.some((item) => item.id === level);
}

/**
 * The kind of a signature: that of the format, for ASiC the one its level belongs to.
 * @param format The format.
 * @param level The level.
 * @returns The kind.
 */
export function signatureKind(format: SignFormat, level: string | null | undefined): SignatureKind {
    switch (format) {
        case "CAdES":
        case "XAdES":
        case "PAdES":
            return format;
        default:
            return isCadesLevel(level) ? "CAdES" : "XAdES";
    }
}

/**
 * The level chosen until the user picks another: X Long with the full CA data for CAdES, B-LT for XAdES and PAdES.
 * @param kind The kind of signature.
 * @returns The level.
 */
export function defaultLevelOf(kind: SignatureKind): SignLevel {
    return kind === "CAdES" ? "XL-CSK" : "B-LT";
}

/**
 * The level of a format when nothing was chosen (the server's defaults): CAdES and ASiC-S (CAdES inside) X Long with
 * the full CA data, PAdES, XAdES and ASiC-E (XAdES inside) B-LT.
 * @param format The format.
 * @returns The level.
 */
export function defaultLevel(format: SignFormat): SignLevel {
    return format === "CAdES" || format === "AsicS" ? "XL-CSK" : "B-LT";
}

/**
 * The levels offered for a signature: those of its kind, for recipients in the EU only the ones that carry the data for
 * long-term validation (the server's SignatureChain.InternationalLevels).
 * @param format The format.
 * @param level The chosen level (for ASiC it decides the kind inside).
 * @param international Whether the document goes to recipients in the EU.
 * @returns The levels, highest first.
 */
export function levelsOf(format: SignFormat, level: string | null | undefined, international = false): readonly LevelInfo[] {
    return levels[signatureKind(format, level)].filter((item) => !international || item.id === "B-LTA" || item.id === "B-LT");
}

/**
 * Reads a level the server sent or the user chose: one that fits the format (ASiC takes the levels of CAdES and of
 * XAdES), else the format's default.
 * @param format The format.
 * @param value The level.
 * @param international Whether the document goes to recipients in the EU, who take only some of the levels.
 * @returns The level.
 */
export function asLevel(format: SignFormat, value: string | null | undefined, international = false): SignLevel {
    const all = isContainer(format) ? [...levels.CAdES, ...levels.XAdES] : levels[signatureKind(format, value)];
    const allowed = international ? levelsOf(format, "B-LT", true) : all;
    return allowed.find((item) => item.id === value)?.id ?? defaultLevel(format);
}

/**
 * Tells whether a new signature of a route cannot continue the signatures made: another format, packaging or (ASiC)
 * kind of signature inside annuls them, and so does a route that begins to ask for a signature readable in the EU; another
 * level of the same kind keeps them (the server's rule).
 * @param previous The signature the route had.
 * @param previous.format Its format.
 * @param previous.packaging Its packaging.
 * @param previous.level Its level.
 * @param previous.international Whether it was for recipients in the EU.
 * @param next The signature the route will have.
 * @returns Whether the signatures made would be annulled.
 */
export function breaksChain(
    previous: {
        readonly format: SignFormat;
        readonly packaging: SignPackaging;
        readonly level: string | null | undefined;
        readonly international?: boolean | undefined;
    },
    next: FixedParameters,
): boolean {
    if (previous.format !== next.format || previous.packaging !== next.packaging || (next.international && !previous.international)) {
        return true;
    }

    return (
        isContainer(next.format) &&
        signatureKind(previous.format, asLevel(previous.format, previous.level)) !== signatureKind(next.format, next.level)
    );
}

/**
 * The short name of a signature level for summaries and cards: «CAdES-X Long (повні дані надавача)», «CAdES-T»,
 * «XAdES-B-LT», «PAdES-B-LTA». A level that does not fit the format (stored by an earlier version) is shown as it is.
 * @param format The format of the signature (XAdES or PAdES names its baseline levels; ASiC follows the level).
 * @param level The level.
 * @returns The name, empty without a level.
 */
export function levelName(format: string, level: string | null | undefined): string {
    if (!level) {
        return "";
    }

    switch (level) {
        case "XL-CSK":
            return format === "CAdES" || isContainer(format) ? i18n._(msg`CAdES-X Long (повні дані надавача)`) : level;
        case "XL":
            return format === "CAdES" || isContainer(format) ? "CAdES-X Long" : level;
        case "C":
        case "T":
        case "BES":
            return format === "CAdES" || isContainer(format) ? `CAdES-${level}` : level;
        case "E-A":
            // Only the cabinet's long-term copies have it; it is no level a route may ask for.
            return format === "CAdES" ? i18n._(msg`CAdES з архівною позначкою часу`) : level;
        case "B-LTA":
        case "B-LT":
        case "B-T":
        case "B-B":
            if (format === "PAdES") {
                return `PAdES-${level}`;
            }

            return format === "XAdES" || isContainer(format) ? `XAdES-${level}` : level;
        default:
            return level;
    }
}

/**
 * The name of a signature for cards and lists: the level's name, which names the kind (an ASiC container adds its own
 * name before it); a level shown as it is follows the format's name; without a level, the format alone.
 * @param format The format.
 * @param level The level.
 * @returns The name, e.g. «CAdES-T», «PAdES-B-LT», «ASiC-E XAdES-B-LT».
 */
export function signatureName(format: SignFormat, level: string | null | undefined): string {
    const title = formats.find((info) => info.id === format)?.title ?? format;
    const name = levelName(format, level);
    if (!name) {
        return title;
    }

    // A known level's name differs from its identifier; one shown as it is needs the format's name before it.
    return name === level || isContainer(format) ? `${title} ${name}` : name;
}

/**
 * The formats a route may ask for: the cumulative ones (CAdES, PAdES, ASiC-E), whose newest signature file holds the
 * document with every signature; the library appends nothing to XAdES and ASiC-S. PAdES only for a PDF. A route an
 * earlier version set to XAdES or ASiC-S keeps that format on offer (the server lets it stay).
 * @param pdf Whether the document is a PDF.
 * @param kept The format the route has now, if any.
 * @param international Whether the document goes to recipients in the EU: only PAdES and ASiC-E then.
 * @returns The format identifiers in the order of {@link formats}.
 */
export function routeFormats(pdf: boolean, kept?: SignFormat | null, international = false): SignFormat[] {
    return formats
        .filter((format) => isCumulative(format.id) || format.id === kept)
        .filter((format) => (!format.pdf || pdf) && (!international || format.id === "PAdES" || format.id === "AsicE"))
        .map((format) => format.id);
}

/**
 * The format of a route whose author chose none (the server's SignatureChain.DefaultFormat): a PDF stays a PDF, anything
 * else gets CAdES, for recipients in the EU ASiC-E.
 * @param pdf Whether the document is a PDF.
 * @param international Whether the document goes to recipients in the EU.
 * @returns The format.
 */
export function defaultRouteFormat(pdf: boolean, international = false): SignFormat {
    if (pdf) {
        return "PAdES";
    }

    return international ? "AsicE" : "CAdES";
}

/**
 * The formats available for the files: PAdES only when every file is a PDF, single-file formats only for one file;
 * only the route's format for a document.
 * @param names The file names.
 * @param fixed The signature the document's route asks for.
 * @returns The available format identifiers in the order of {@link formats}.
 */
export function availableFormats(names: readonly string[], fixed: FixedParameters | null): SignFormat[] {
    if (fixed) {
        return [fixed.format];
    }

    const allPdf = names.length > 0 && names.every((name) => /\.pdf$/i.test(name));
    return formats.filter((format) => (!format.pdf || allPdf) && (format.multiple || names.length <= 1)).map((format) => format.id);
}

/**
 * The format to sign with: the chosen one when it is available, else the recommended ASiC-E, else the first available.
 * @param chosen The format the user chose.
 * @param available The available formats.
 * @returns The format.
 */
export function preferredFormat(chosen: SignFormat, available: readonly SignFormat[]): SignFormat {
    if (available.includes(chosen)) {
        return chosen;
    }

    return available.includes(recommendedFormat) ? recommendedFormat : (available[0] ?? recommendedFormat);
}

/**
 * Tells whether a file is an XML document: its extension is .xml or its content type is one of XML.
 * @param name The file name.
 * @param contentType The content type, when known.
 * @returns Whether it is XML.
 */
export function isXmlFile(name: string, contentType?: string | null): boolean {
    return /\.xml$/i.test(name) || /^(application|text)\/([\w.-]+\+)?xml\s*(;|$)/i.test(contentType ?? "");
}

/**
 * The packagings offered for a format («Розміщення підпису»), as Дія offers them: detached and enveloped for CAdES and XAdES,
 * none for the formats without a choice. XAdES enveloped puts the signature inside the signed XML document, so it
 * signs one XML file only: {@link packagingProblem} says so when anything else is chosen, instead of hiding the type.
 * @param format The format.
 * @returns The packagings.
 */
export function packagingsOf(format: SignFormat): typeof packagings {
    return formats.find((info) => info.id === format)?.packaging ? packagings : [];
}

/**
 * The packaging that goes with a format: the formats without a choice are always enveloped (the data is in the signed
 * file or the container), CAdES and XAdES keep the one chosen.
 * @param format The format.
 * @param packaging The chosen packaging.
 * @returns The packaging to sign with.
 */
export function effectivePackaging(format: SignFormat, packaging: SignPackaging): SignPackaging {
    return packagingsOf(format).length === 0 ? "Enveloped" : packaging;
}

/**
 * Why a packaging cannot sign the files, as Дія refuses it: XAdES enveloped needs exactly one XML file (the signature
 * goes inside that document), and several files are signed only detached.
 * @param format The format.
 * @param packaging The packaging (as {@link effectivePackaging} gives it).
 * @param count The number of files (0 while none is chosen: nothing is refused yet).
 * @param xml Whether exactly one file is signed and it is XML.
 * @returns The reason, or null when it signs them.
 */
export function packagingProblem(format: SignFormat, packaging: SignPackaging, count: number, xml: boolean): MessageDescriptor | null {
    if (format !== "XAdES" || packaging !== "Enveloped" || count === 0) {
        return null;
    }

    if (count > 1) {
        return msg`Кілька файлів у форматі XAdES можна підписати, лише якщо розміщення — «Підпис та дані в окремих файлах (detached)».`;
    }

    return xml
        ? null
        : msg`За розміщення «Підпис та дані в одному файлі (enveloped)» підпис XAdES вкладається в сам документ XML. Оберіть файл XML або розміщення «Підпис та дані в окремих файлах (detached)».`;
}

/**
 * Suggests the file name of a signature: a signed PDF keeps the document's name, containers add their extension (the
 * same rule as the server's SignedFileName).
 * @param format The format.
 * @param names The signed file names.
 * @returns The file name.
 */
export function signatureFileName(format: SignFormat, names: readonly string[]): string {
    const first = names[0] ?? "document";
    const base = first.replace(/\.[^.]+$/, "");
    switch (format) {
        case "XAdES":
            return names.length === 1 ? `${first}.xml` : "signature.xml";
        case "PAdES":
            return `${base}.pdf`;
        case "AsicS":
            return `${first}.asics`;
        case "AsicE":
            return `${base}.asice`;
        default:
            return `${first}.p7s`;
    }
}

/**
 * The largest file the library signs in the browser (matches EU_MAX_DATA_SIZE_MB of the worker), so also the largest file
 * of a document (FileRules.MaxDocumentSize of the server).
 */
export const maxDataBytes = 25 * 1024 * 1024;

/** Extensions of file keys. */
export const keyAccept = ".dat,.pfx,.p12,.pk8,.jks,.zs2,.key";

/**
 * Computes the SHA-256 digest of bytes as lowercase hex.
 * @param buffer The data.
 * @returns The digest.
 */
export async function sha256(buffer: ArrayBuffer): Promise<string> {
    const digest = await crypto.subtle.digest("SHA-256", buffer);
    return Array.from(new Uint8Array(digest), (byte) => byte.toString(16).padStart(2, "0")).join("");
}
