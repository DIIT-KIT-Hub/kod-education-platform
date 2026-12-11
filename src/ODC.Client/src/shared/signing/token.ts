import { i18n, type MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import {
    SigningError,
    type KeyCertificate,
    type KeyOwner,
    type KeyType,
    type SignAlgorithm,
    type SignFile,
    type SignFormat,
    type SignLevel,
    type SignPackaging,
    type SignResult,
} from "./client";
import { isCumulative } from "./previousVersion";
import { readTrustList as readCheckedTrustList, trustListChanged, trustListUrls, type TrustList } from "./trustList";

/**
 * Signing with a key on a secure carrier (a token or a smart card: Алмаз-1К, Кристал-1, SecureToken, ... ) through the IIT
 * web library, as the providers' own sites do it: the IIT EndUser library runs on the page (`web/euscp.enduser.js` of
 * the IIT library folder, pinned by its SHA-256), talks to the IIT browser extension through `window.postMessage`, and
 * the extension to the native library on the computer, which works with the carrier. The PIN goes that way to the
 * carrier, and the key never leaves it; the native library talks to the provider (certificates, OCSP, time-stamps)
 * from the computer, not through the cabinet's relay. The server verifies the signature as it verifies every other.
 */

/** The library's own address: the script beside the IIT library (the trust list comes from `trustListUrls`). */
const config = {
    script: "/lib/eusign/web/euscp.enduser.js",
};

/**
 * Where the parts of the IIT web library come from (the IIT site): the native library for each system and the browser
 * extension for each browser.
 */
export const tokenSoftware = {
    windows: "https://iit.com.ua/download/productfiles/EUSignWebInstall.exe",
    windowsUpdate: "https://iit.com.ua/download/productfiles/EUSignWebUpdate.exe",
    macos: "https://iit.com.ua/download/productfiles/EUSignWebInstall.pkg",
    linux: "https://iit.com.ua/download/productfiles/euswi.64.deb",
    chrome: "https://chromewebstore.google.com/detail/jffafkigfgmjafhpkoibhfefeaebmccg",
    firefox: "https://eu.iit.com.ua/download/productfiles/eusw@iit.com.ua.xpi",
} as const;

/** The classes of the element the IIT extension adds to every page (Chromium, Firefox): it is installed and running. */
const extensionMarkers = ["chrome-extension://jffafkigfgmjafhpkoibhfefeaebmccg/", "eusw@iit.com.ua"];

/** How long a step may wait for the computer: the extension asks the user once to trust the site, a carrier is slow. */
const timeouts = {
    start: 180_000,
    devices: 60_000,
    key: 120_000,
    sign: 300_000,
    reset: 10_000,
};

/** What is missing on the computer for keys on secure carriers. */
export type TokenMissing = "browser" | "extension" | "library" | "update";

/**
 * The web library cannot be used: the browser has no extension for it (`browser`), or the extension (`extension`) or
 * the native library (`library`, or an older one: `update`) is not installed.
 */
export class TokenUnavailableError extends SigningError {
    /**
     * Creates the error.
     * @param missing What is missing.
     */
    constructor(readonly missing: TokenMissing) {
        super(-1, i18n._(missingMessages[missing]));
        this.name = "TokenUnavailableError";
    }
}

/** The messages of what is missing. */
const missingMessages: Record<TokenMissing, MessageDescriptor> = {
    browser: msg`Цей браузер не підтримує захищені носії ключів. Відкрийте кабінет у Chrome, Edge, Opera чи Firefox на комп'ютері.`,
    extension: msg`Не знайдено розширення «ІІТ Користувач ЦСК» у браузері. Встановіть його та веб-бібліотеку ІІТ, тоді перезавантажте сторінку.`,
    library: msg`Не вдалося з'єднатися з веб-бібліотекою ІІТ на комп'ютері. Встановіть її, тоді перезапустіть браузер.`,
    update: msg`Веб-бібліотека ІІТ на комп'ютері застаріла. Оновіть її, тоді перезапустіть браузер.`,
};

/** The library's errors the page explains in its own words, by code. */
const libraryMessages: Record<number, MessageDescriptor> = {
    5: msg`Немає зв'язку з сервером надавача (ЦСК). Перевірте з'єднання та спробуйте ще раз.`,
    12: msg`Дію скасовано.`,
    17: msg`Не вдалося звернутися до носія ключа. Перевірте, що його під'єднано, і спробуйте ще раз.`,
    18: msg`Не вдалося відкрити носій ключа: перевірте PIN-код і чи під'єднано носій.`,
    19: msg`Не вдалося прочитати ключ з носія. Перевірте, що його під'єднано, і спробуйте ще раз.`,
    24: msg`Неправильний PIN-код або на носії немає ключа.`,
    51: msg`Не вдалося знайти сертифікат ключа ні на носії, ні в надавача.`,
    52: msg`Строк дії сертифіката ключа закінчився або ще не настав.`,
    53: msg`Сертифікат ключа скасовано (у списку відкликаних).`,
    65: msg`Не вдалося отримати позначку часу. Оберіть базовий формат підпису (CAdES-BES, XAdES-B-B чи PAdES-B-B) або повторіть пізніше.`,
    81: msg`Не вдалося перевірити статус сертифіката (OCSP). Спробуйте пізніше.`,
    83: msg`Сертифікат ключа визнано недійсним за відповіддю OCSP.`,
    4097: missingMessages.library,
    4098: missingMessages.update,
};

/** The library's code of a communication failure with the native library. */
const COMMUNICATION_FAILED = 4097;

/** The library's code of a native library older than the EndUser library. */
const VERSION_NOT_SUPPORTED = 4098;

/** The library's code of a certificate it did not find. */
const CERT_NOT_FOUND = 51;

/** A carrier the native library sees. */
export interface KeyDevice {
    /** The carrier's identifier for {@link TokenSigningClient.readKey}. */
    readonly id: string;
    /** The kind of carrier (e.g. "е.ключ ІІТ Алмаз-1К"). */
    readonly type: string;
    /** The device (e.g. its serial number). */
    readonly device: string;
}

/** A carrier as the EndUser library lists it. */
interface EndUserKeyMedia {
    readonly typeIndex: number;
    readonly devIndex: number;
    readonly type: string;
    readonly device: string;
    readonly visibleName: string;
    password: string | null;
}

/** The owner of the key the library read. */
interface EndUserOwnerInfo {
    readonly subjFullName?: string;
    readonly subjCN?: string;
    readonly subjOrg?: string;
    readonly subjTitle?: string;
    readonly subjDRFOCode?: string;
    readonly subjEDRPOUCode?: string;
    readonly issuerCN?: string;
    readonly issuer?: string;
    readonly serial?: string;
}

/** A certificate of the key the library read. */
interface EndUserCertificate {
    readonly infoEx: {
        readonly publicKeyType: number;
        readonly keyUsageType: number;
        readonly certHashType?: number;
        readonly certBeginTime?: Date | string | number | null;
        readonly certEndTime?: Date | string | number | null;
        readonly serial?: string;
        readonly issuerCN?: string;
        readonly issuer?: string;
        readonly subjCountry?: string;
    };
    /** The certificate (DER), when the library hands it over. */
    readonly data?: Uint8Array | null;
}

/** A named file of the library: the input and the result of ASiC and XAdES. */
interface NamedData {
    readonly name: string;
    readonly val: Uint8Array | string;
}

/** The information about the library and the computer. */
interface EndUserLibraryInfo {
    readonly supported: boolean;
    readonly loaded: boolean;
    readonly isNativeLibraryNeedUpdate: boolean;
}

/** The part of the EndUser library (classVersion 1.3.108) the client uses. Every call returns a promise. */
export interface EndUserApi {
    GetLibraryInfo(): Promise<EndUserLibraryInfo>;
    IsInitialized(): Promise<boolean>;
    Initialize(settings: object): Promise<void>;
    GetKeyMedias(): Promise<EndUserKeyMedia[]>;
    ReadPrivateKey(media: EndUserKeyMedia): Promise<EndUserOwnerInfo>;
    GetOwnCertificates(): Promise<EndUserCertificate[]>;
    ResetPrivateKey(): Promise<void>;
    SetRuntimeParameter(name: string, value: number): Promise<void>;
    SignDataEx(
        algorithm: number,
        data: Uint8Array,
        external: boolean,
        appendCertificate: boolean,
        asBase64: boolean,
    ): Promise<Uint8Array | string>;
    AppendSign(
        algorithm: number,
        data: Uint8Array | null,
        previous: Uint8Array,
        appendCertificate: boolean,
        asBase64: boolean,
    ): Promise<Uint8Array | string>;
    XAdESSignData(algorithm: number, type: number, level: number, files: NamedData[], asBase64: boolean): Promise<NamedData>;
    PDFSignData(algorithm: number, data: Uint8Array, level: number, asBase64: boolean): Promise<Uint8Array | string>;
    ASiCSignData(
        algorithm: number,
        type: number,
        signType: number,
        level: number,
        files: NamedData[],
        asBase64: boolean,
    ): Promise<NamedData>;
    ASiCAppendSign(
        algorithm: number,
        level: number,
        files: NamedData[] | null,
        previous: Uint8Array,
        asBase64: boolean,
    ): Promise<NamedData>;
}

/** The global the EndUser library defines (`EUSignEndUser`). */
export interface EndUserModule {
    readonly EndUser: new (path: string, libraryType: number) => EndUserApi;
}

/** What the client needs from the page; the tests put stand-ins in. */
export interface TokenEnvironment {
    /** Whether the IIT extension marked the page. */
    readonly extensionInstalled: () => boolean;
    /** Runs the EndUser library and returns its global. */
    readonly loadLibrary: () => Promise<EndUserModule>;
    /** Reads the server's trust list, checked against the digests the server gave it (`trustList.ts`). */
    readonly trustList: () => Promise<TrustList>;
}

/** The library's constants (`EndUserConstants`). */
const constants = {
    libraryTypeSW: 2,
    signTypeParameter: "SignType",
    keyType: { dstu4145: 1, rsa: 2, ecdsa: 4 },
    keyUsageDigitalSignature: 1,
    algorithm: { dstuGost: 1, rsa: 2, ecdsa: 3, dstuKupyna: 4 },
    xades: { detached: 1, enveloped: 3 },
    asic: { s: 1, e: 2, cades: 1, xades: 2 },
} as const;

/** The CAdES levels (also inside ASiC): X Long with the full CA data, X Long, C, T and BES. */
const cadesLevels: Readonly<Record<string, number>> = { "XL-CSK": 16 | 128, XL: 16, C: 8, T: 4, BES: 1 };

/** The baseline levels of XAdES and PAdES (also XAdES inside ASiC). */
const baselineLevels: Readonly<Record<string, number>> = { "B-LTA": 32, "B-LT": 16, "B-T": 4, "B-B": 1 };

/**
 * Looks a level up (only the table's own entries).
 * @param table The values by level.
 * @param level The level.
 * @returns The value, or undefined.
 */
function levelOf(table: Readonly<Record<string, number>>, level: string): number | undefined {
    return Object.hasOwn(table, level) ? table[level] : undefined;
}

/**
 * Whether the IIT extension marked the page.
 * @returns True when one of its markers is there.
 */
function extensionMarked(): boolean {
    // The classes are addresses, so they are compared as words rather than read as a selector.
    return Array.from(document.querySelectorAll("[class]")).some((element) =>
        extensionMarkers.some((marker) => element.classList.contains(marker)),
    );
}

/**
 * Keeps out every reply of the extension that another window posted: the extension's content script posts its replies
 * from this page's own window, while the EndUser library would take any message with the right sender (a window this
 * page opened or that opened it could answer for the extension). Installed once, before the library's own listener.
 */
function guardReplies(): void {
    window.addEventListener(
        "message",
        (event: MessageEvent<unknown>) => {
            const data = event.data;
            const reply = typeof data === "object" && data !== null && "callback_id" in data;
            if (reply && event.source !== window) {
                event.stopImmediatePropagation();
            }
        },
        { capture: true },
    );
}

/** The global of the EndUser library once it ran. */
let library: Promise<EndUserModule> | null = null;

/** Whether the filter of the extension's replies is in place. */
let guarded = false;

/**
 * Runs the EndUser library once per page from the server, with its pinned SHA-256 as the script's integrity: the
 * browser runs it only if the bytes match (`Native/iit/manifest.json`, built in by `vite.config.ts`).
 * @returns The library's global.
 */
function runLibrary(): Promise<EndUserModule> {
    if (!guarded) {
        guardReplies();
        guarded = true;
    }

    library ??= new Promise<EndUserModule>((resolve, reject) => {
        const script = document.createElement("script");
        /**
         * Fails the attempt and forgets it, so the next one runs the script again.
         * @param message The message for the user.
         */
        const fail = (message: string) => {
            library = null;
            script.remove();
            reject(new SigningError(-1, message));
        };
        script.src = config.script;
        script.integrity = __EUSIGN_WRAPPER_INTEGRITY__;
        script.crossOrigin = "anonymous";
        script.onload = () => {
            const module = (globalThis as { EUSignEndUser?: EndUserModule }).EUSignEndUser;
            if (module) {
                resolve(module);
            } else {
                fail(i18n._(msg`Не вдалося завантажити бібліотеку підпису.`));
            }
        };
        // A script whose bytes do not have the pinned hash is refused by the browser before it runs.
        script.onerror = () =>
            fail(
                i18n._({
                    ...msg`Файл бібліотеки підпису {0} не збігається з перевіреною версією. Підписання неможливе: повідомте адміністратора кабінету.`,
                    values: { 0: "euscp.enduser.js" },
                }),
            );
        document.head.append(script);
    });
    return library;
}

/**
 * Reads the server's trust list the way the worker does (review R6-V02): each file is checked against the SHA-256 the
 * server gave it, so the native library on the computer, which contacts the providers' servers directly, gets only the
 * list the server approved.
 * @returns The providers and the CA certificates.
 * @throws {SigningError} When a file could not be fetched or is not the one the server approved.
 */
async function readTrustList(): Promise<TrustList> {
    const absolute = (path: string) => new URL(path, window.location.origin).href;
    try {
        return await readCheckedTrustList({
            providers: absolute(trustListUrls.providers),
            certificates: absolute(trustListUrls.certificates),
        });
    } catch (error) {
        const args = error instanceof Error && "args" in error && Array.isArray(error.args) ? error.args.map(String) : [];
        const descriptor =
            error instanceof Error && error.message === trustListChanged
                ? msg`Файл списку довіри {0} не збігається з тим, що схвалив сервер. Підписання неможливе: оновіть сторінку або повідомте адміністратора кабінету.`
                : msg`Не вдалося завантажити {0} ({1}).`;
        throw new SigningError(-1, i18n._({ ...descriptor, values: { 0: args[0] ?? "", 1: args[1] ?? "" } }));
    }
}

/** The page's environment. */
const pageEnvironment: TokenEnvironment = {
    extensionInstalled: extensionMarked,
    loadLibrary: runLibrary,
    trustList: readTrustList,
};

/**
 * The code of an error of the library.
 * @param error The error.
 * @returns The code, or undefined.
 */
function codeOf(error: unknown): number | undefined {
    if (typeof error === "object" && error !== null && "code" in error && typeof error.code === "number") {
        return error.code;
    }

    return undefined;
}

/**
 * Turns an error of the library into one for the user.
 * @param error The error.
 * @returns The error.
 */
function toSigningError(error: unknown): SigningError {
    if (error instanceof SigningError) {
        return error;
    }

    const code = codeOf(error) ?? -1;
    const own = Object.hasOwn(libraryMessages, code) ? libraryMessages[code] : undefined;
    if (own) {
        return new SigningError(code, i18n._(own));
    }

    // The library's own messages follow the language it was started with.
    const text =
        typeof error === "object" && error !== null && "message" in error && typeof error.message === "string" ? error.message : "";
    return new SigningError(code, text || i18n._(msg`Невідома помилка бібліотеки підпису.`));
}

/**
 * Waits for a call of the library, which sets no limit of its own (the extension may never answer).
 * @param call The call.
 * @param milliseconds The limit.
 * @returns The result.
 */
async function within<T>(call: Promise<T>, milliseconds: number): Promise<T> {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const late = new Promise<never>((_, reject) => {
        timer = setTimeout(
            () =>
                reject(
                    new SigningError(-1, i18n._(msg`Веб-бібліотека ІІТ на комп'ютері не відповідає. Перевірте носій і спробуйте ще раз.`)),
                ),
            milliseconds,
        );
    });
    try {
        return await Promise.race([call, late]);
    } catch (error) {
        throw toSigningError(error);
    } finally {
        clearTimeout(timer);
    }
}

/**
 * A library result as bytes the page owns.
 * @param value Bytes or base64.
 * @returns The bytes.
 */
function bytesOf(value: Uint8Array | string): Uint8Array<ArrayBuffer> {
    if (typeof value === "string") {
        return Uint8Array.from(atob(value), (c) => c.charCodeAt(0));
    }

    return new Uint8Array(value);
}

/**
 * A library time as an ISO string.
 * @param value The time.
 * @returns The ISO time, or null.
 */
function isoTime(value: Date | string | number | null | undefined): string | null {
    if (value === null || value === undefined || value === "") {
        return null;
    }

    const time = new Date(value);
    return Number.isNaN(time.getTime()) ? null : time.toISOString();
}

/**
 * The name of a certificate's public key type.
 * @param type The library's key type.
 * @returns The name, or null for an unknown one.
 */
function keyTypeOf(type: number): KeyType | null {
    switch (type) {
        case constants.keyType.dstu4145:
            return "DSTU4145";
        case constants.keyType.rsa:
            return "RSA";
        case constants.keyType.ecdsa:
            return "ECDSA";
        default:
            return null;
    }
}

/**
 * Describes a certificate of the key as the signing window lists it (the file key's worker does the same).
 * @param certificate The library's certificate.
 * @returns The certificate.
 */
function describeCertificate(certificate: EndUserCertificate): KeyCertificate {
    const info = certificate.infoEx;
    const data = new Uint8Array(certificate.data?.byteLength ?? 0);
    if (certificate.data) {
        data.set(certificate.data);
    }

    return {
        usage: Number(info.keyUsageType) || 0,
        keyType: keyTypeOf(info.publicKeyType),
        serial: info.serial ?? "",
        issuer: info.issuerCN || info.issuer || "",
        validFrom: isoTime(info.certBeginTime),
        validTo: isoTime(info.certEndTime),
        data,
    };
}

/**
 * The signing certificate of a key and its algorithm: a DSTU 4145 certificate first, then RSA, then ECDSA, as the
 * signing worker picks it for a file key.
 * @param certificates The key's certificates.
 * @returns The certificate and the algorithm, or null.
 */
function signingCertificate(certificates: readonly EndUserCertificate[]): { certificate: EndUserCertificate; algorithm: number } | null {
    const signing = certificates.filter((c) => (c.infoEx.keyUsageType & constants.keyUsageDigitalSignature) !== 0);
    const of = (type: number) => signing.find((c) => c.infoEx.publicKeyType === type);
    const dstu = of(constants.keyType.dstu4145);
    if (dstu) {
        // DSTU 7564 (Kupyna) hash types are 7, 8 and 9; otherwise GOST 34.311.
        const kupyna = [7, 8, 9].includes(dstu.infoEx.certHashType ?? 0);
        return { certificate: dstu, algorithm: kupyna ? constants.algorithm.dstuKupyna : constants.algorithm.dstuGost };
    }

    const rsa = of(constants.keyType.rsa);
    if (rsa) {
        return { certificate: rsa, algorithm: constants.algorithm.rsa };
    }

    const ecdsa = of(constants.keyType.ecdsa);
    return ecdsa ? { certificate: ecdsa, algorithm: constants.algorithm.ecdsa } : null;
}

/**
 * Checks the signed version a signature is added to (the signing worker does it: `SigningClient.checkPrevious`).
 * @param format The format.
 * @param previous The newest signed version.
 * @param document The registered document.
 * @param signatures The number of signatures it must hold.
 */
export type PreviousCheck = (format: SignFormat, previous: ArrayBuffer, document: ArrayBuffer, signatures: number) => Promise<void>;

/**
 * A client of the IIT web library for keys on secure carriers, with the surface of {@link SigningClient} the signing
 * wizard uses: {@link start}, {@link devices}, {@link readKey}, {@link sign}, {@link resetKey}, {@link dispose}.
 */
export class TokenSigningClient {
    private endUser: EndUserApi | null = null;
    private ready: Promise<EndUserApi> | null = null;
    private media: EndUserKeyMedia[] = [];
    private algorithm = 0;

    /**
     * Creates the client.
     * @param checkPrevious Checks the signed version a signature is added to.
     * @param environment The page (the tests put stand-ins in).
     */
    constructor(
        private readonly checkPrevious: PreviousCheck,
        private readonly environment: TokenEnvironment = pageEnvironment,
    ) {}

    /**
     * Starts the web library: the extension must be there (else the EndUser library would turn to the IIT sign agent on
     * localhost, which the cabinet's CSP refuses), then the native library, then the trust list.
     * @returns Resolves when it is ready; fails with a {@link TokenUnavailableError} when something is missing.
     */
    async start(): Promise<void> {
        await this.started();
    }

    /**
     * Lists the carriers the native library sees (it asks the drivers; a carrier plugged in later is seen next time).
     * @returns The carriers.
     */
    async devices(): Promise<KeyDevice[]> {
        const endUser = await this.started();
        this.media = await within(endUser.GetKeyMedias(), timeouts.devices);
        return this.media.map((media) => ({ id: `${media.typeIndex}:${media.devIndex}`, type: media.type, device: media.device }));
    }

    /**
     * Reads the key on a carrier with its PIN (the PIN goes to the native library on the computer, the key stays on
     * the carrier); its certificates come from the carrier or the provider (CMP).
     * @param deviceId The carrier, from {@link devices}.
     * @param pin The PIN (password) of the carrier.
     * @returns The key owner.
     */
    async readKey(deviceId: string, pin: string): Promise<KeyOwner> {
        const endUser = await this.started();
        const media = this.media.find((m) => `${m.typeIndex}:${m.devIndex}` === deviceId);
        if (!media) {
            throw new SigningError(-1, i18n._(msg`Носій ключа не знайдено. Оновіть перелік носіїв.`));
        }

        const owner = await within(endUser.ReadPrivateKey({ ...media, password: pin }), timeouts.key);
        const own = await within(endUser.GetOwnCertificates(), timeouts.key);
        const chosen = signingCertificate(own);
        if (!chosen) {
            await this.resetKey();
            throw toSigningError({ code: CERT_NOT_FOUND });
        }

        this.algorithm = chosen.algorithm;
        const info = chosen.certificate.infoEx;
        return {
            country: info.subjCountry || null,
            fullName: owner.subjFullName || owner.subjCN || "",
            commonName: owner.subjCN || "",
            organization: owner.subjOrg || null,
            title: owner.subjTitle || null,
            drfo: owner.subjDRFOCode || null,
            edrpou: owner.subjEDRPOUCode || null,
            issuer: owner.issuerCN || owner.issuer || "",
            serial: owner.serial || "",
            validFrom: isoTime(info.certBeginTime),
            validTo: isoTime(info.certEndTime),
            certificates: own.map(describeCertificate),
        };
    }

    /**
     * Signs files with the key read before, as `SigningClient.sign` does for a file key.
     * @param format The format.
     * @param packaging The packaging.
     * @param level The level (for ASiC it decides the signature inside: CAdES or XAdES).
     * @param algorithm The signing algorithm of a DSTU 4145 key (ECDSA and RSA keys sign with their own).
     * @param files The files.
     * @param previous The signed version to add the signature to and the number of signatures it must hold.
     * @returns The signature.
     */
    async sign(
        format: SignFormat,
        packaging: SignPackaging,
        level: SignLevel,
        algorithm: SignAlgorithm,
        files: readonly SignFile[],
        previous: { readonly data: ArrayBuffer; readonly signatures: number } | null,
    ): Promise<SignResult> {
        const endUser = await this.started();
        if (this.algorithm === 0) {
            throw new SigningError(-1, i18n._(msg`Спочатку зчитайте ключ.`));
        }

        const first = files[0];
        if (!first) {
            throw new SigningError(-1, i18n._(msg`Не передано жодного файлу.`));
        }

        // The worker reads the signed version as it does for a file key (a copy: the buffers are transferred to it).
        const prior = isCumulative(format) ? previous : null;
        if (prior) {
            await this.checkPrevious(format, prior.data.slice(0), first.data.slice(0), prior.signatures);
            if (this.algorithm === 0) {
                throw new SigningError(-1, i18n._(msg`Спочатку зчитайте ключ.`));
            }
        }

        const dstu = this.algorithm === constants.algorithm.dstuGost || this.algorithm === constants.algorithm.dstuKupyna;
        const chosen = dstu ? (algorithm === "GOST34311" ? constants.algorithm.dstuGost : constants.algorithm.dstuKupyna) : this.algorithm;
        const data = new Uint8Array(first.data);
        const before = prior ? new Uint8Array(prior.data) : null;
        const named = (all: readonly SignFile[]) => all.map((file) => ({ name: file.name, val: new Uint8Array(file.data) }));
        const cades = levelOf(cadesLevels, level);
        const baseline = levelOf(baselineLevels, level);
        const required = (value: number | undefined) => {
            if (value === undefined) {
                throw new SigningError(
                    -1,
                    i18n._({ ...msg`Невідомий рівень підпису {0} для формату {1}.`, values: { 0: level, 1: format } }),
                );
            }

            return value;
        };

        const signing = (async () => {
            switch (format) {
                case "CAdES":
                    await endUser.SetRuntimeParameter(constants.signTypeParameter, required(cades));
                    return before
                        ? endUser.AppendSign(chosen, packaging === "Detached" ? data : null, before, true, false)
                        : endUser.SignDataEx(chosen, data, packaging === "Detached", true, false);
                case "XAdES": {
                    const type = packaging === "Detached" ? constants.xades.detached : constants.xades.enveloped;
                    return (await endUser.XAdESSignData(chosen, type, required(baseline), named(files), false)).val;
                }
                case "PAdES":
                    // Signing the signed PDF adds an incremental signature; the earlier ones stay intact.
                    return endUser.PDFSignData(chosen, before ?? data, required(baseline), false);
                case "AsicS":
                case "AsicE": {
                    const insideCades = cades !== undefined;
                    const value = insideCades ? cades : required(baseline);
                    if (insideCades) {
                        await endUser.SetRuntimeParameter(constants.signTypeParameter, value);
                    }

                    if (before) {
                        return (await endUser.ASiCAppendSign(chosen, value, null, before, false)).val;
                    }

                    const single = format === "AsicS";
                    const signType = insideCades ? constants.asic.cades : constants.asic.xades;
                    const containerType = single ? constants.asic.s : constants.asic.e;
                    return (await endUser.ASiCSignData(chosen, containerType, signType, value, named(single ? [first] : files), false)).val;
                }
                default:
                    throw new SigningError(-1, i18n._(msg`Невідомий формат підпису.`));
            }
        })();

        return { signature: bytesOf(await within(signing, timeouts.sign)), signedAt: new Date().toISOString() };
    }

    /**
     * Releases the key in the native library.
     * @returns Resolves when released (or when nothing was read).
     */
    async resetKey(): Promise<void> {
        this.algorithm = 0;
        if (this.endUser) {
            await within(this.endUser.ResetPrivateKey(), timeouts.reset);
        }
    }

    /**
     * Releases the key and forgets the carriers (the library itself stays for the next signing on this page).
     */
    dispose(): void {
        this.media = [];
        this.resetKey().catch(() => undefined);
    }

    /**
     * Waits for the library.
     * @returns The library.
     */
    private started(): Promise<EndUserApi> {
        if (!this.ready) {
            const ready = this.open();
            this.ready = ready;
            // A failed start leaves nothing behind: the next attempt (after installing what was missing) begins anew.
            ready.catch(() => {
                if (this.ready === ready) {
                    this.ready = null;
                }
            });
        }

        return this.ready;
    }

    /**
     * Starts the library.
     * @returns The library.
     */
    private async open(): Promise<EndUserApi> {
        if (!this.environment.extensionInstalled()) {
            throw new TokenUnavailableError("extension");
        }

        const module = await this.environment.loadLibrary();
        const endUser = (this.endUser ??= new module.EndUser("", constants.libraryTypeSW));
        const info = await within(endUser.GetLibraryInfo(), timeouts.start);
        if (!info.supported) {
            throw new TokenUnavailableError("browser");
        }

        if (!info.loaded) {
            throw new TokenUnavailableError(info.isNativeLibraryNeedUpdate ? "update" : "library");
        }

        try {
            if (!(await within(endUser.IsInitialized(), timeouts.start))) {
                const trust = await this.environment.trustList();
                await within(
                    endUser.Initialize({
                        language: i18n.locale === "en" ? "en" : "uk",
                        encoding: "utf-8",
                        CAs: trust.providers,
                        CACertificates: trust.certificates,
                    }),
                    timeouts.start,
                );
            }
        } catch (error) {
            const code = codeOf(error);
            if (code === COMMUNICATION_FAILED || code === VERSION_NOT_SUPPORTED) {
                throw new TokenUnavailableError(code === VERSION_NOT_SUPPORTED ? "update" : "library");
            }

            throw error;
        }

        return endUser;
    }
}
