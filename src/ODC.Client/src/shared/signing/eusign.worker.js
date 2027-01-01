// @ts-check
/**
 * Classic Web Worker that hosts the official IIT EUSignCP-JS library ("Користувач ЦСК", euscp.ex.js).
 *
 * Why a worker:
 *  - the library performs synchronous XHR to OCSP/TSP/CMP servers; in a worker this never freezes the page;
 *  - the private key lives only inside this worker's memory and is released on "reset" or when the worker ends.
 *
 * Security: the key file and its password arrive from the page via postMessage and are never sent anywhere.
 * Network traffic goes only to the same-origin relay (/api/v1/eusign/proxy) that forwards public protocol
 * messages (certificate status, time-stamp requests, certificate lookups) to qualified trust service providers.
 *
 * Protocol: page → { id, cmd, params }; worker → { id, result } or { id, error: { code, message, args? } }.
 * Commands: init, readKey, sign, verify, reset.
 *
 * Localization: the worker has no access to the page's translations, so its own messages stay Ukrainian (marked with the
 * `t` function, with `{0}` placeholders filled from `error.args`) and are translated by client.ts on the page.
 * Library messages follow the `language` passed to "init".
 */

"use strict";

// The rules for the version a signature is added to and the reading of a signed PDF through its cross-reference live in
// pure modules (with tests); Vite bundles them into the worker.
import { agreesWithLibrary, readPdfSignatures } from "./pdfSignatures";
import { checkPrevious, isCumulative } from "./previousVersion";
// Every script of the library runs only when its SHA-256 matches the one built into the bundle (review I10).
import { importVerified } from "./libraryIntegrity";
import { readTrustList } from "./trustList";

/**
 * A method of the IIT library (untyped JavaScript of the vendor).
 * @typedef {(...args: any[]) => any} IitMethod
 */

/**
 * The instance of the IIT library: the methods this worker uses.
 * @typedef {object} EUSignLibrary
 * @property {IitMethod} Initialize
 * @property {IitMethod} SetErrorMessageLanguage
 * @property {IitMethod} SetXMLHTTPProxyService
 * @property {IitMethod} CreateFileStoreSettings
 * @property {IitMethod} SetFileStoreSettings
 * @property {IitMethod} CreateProxySettings
 * @property {IitMethod} SetProxySettings
 * @property {IitMethod} CreateModeSettings
 * @property {IitMethod} SetModeSettings
 * @property {IitMethod} CreateTSPSettings
 * @property {IitMethod} SetTSPSettings
 * @property {IitMethod} CreateOCSPSettings
 * @property {IitMethod} SetOCSPSettings
 * @property {IitMethod} CreateCMPSettings
 * @property {IitMethod} SetCMPSettings
 * @property {IitMethod} CreateLDAPSettings
 * @property {IitMethod} SetLDAPSettings
 * @property {IitMethod} CreateOCSPAccessInfoModeSettings
 * @property {IitMethod} SetOCSPAccessInfoModeSettings
 * @property {IitMethod} CreateOCSPAccessInfoSettings
 * @property {IitMethod} SetOCSPAccessInfoSettings
 * @property {IitMethod} SaveCertificates
 * @property {IitMethod} SaveCertificate
 * @property {IitMethod} GetKeyInfoBinary
 * @property {IitMethod} GetCertificatesByKeyInfo
 * @property {IitMethod} EnumJKSPrivateKeys
 * @property {IitMethod} GetJKSPrivateKey
 * @property {IitMethod} CtxCreate
 * @property {IitMethod} CtxFree
 * @property {IitMethod} CtxReadPrivateKeyBinary
 * @property {IitMethod} CtxFreePrivateKey
 * @property {IitMethod} CtxGetOwnCertificate
 * @property {IitMethod} CtxEnumOwnCertificates
 * @property {IitMethod} CtxGetSignerInfo
 * @property {IitMethod} GetSignType
 * @property {IitMethod} PDFGetSignerInfo
 * @property {IitMethod} PDFGetSignType
 * @property {IitMethod} ASiCGetSignerInfo
 * @property {IitMethod} ASiCGetSignLevel
 * @property {IitMethod} ASiCGetSignType
 * @property {IitMethod} ASiCGetASiCType
 * @property {IitMethod} XAdESGetSignerInfo
 * @property {IitMethod} XAdESGetSignLevel
 * @property {IitMethod} CtxGetSignsCount
 * @property {IitMethod} CtxIsAlreadySigned
 * @property {IitMethod} CtxSignData
 * @property {IitMethod} CtxAppendSign
 * @property {IitMethod} CtxXAdESSignData
 * @property {IitMethod} CtxPDFSignData
 * @property {IitMethod} CtxASiCSignData
 * @property {IitMethod} CtxASiCAppendSign
 * @property {IitMethod} SetRuntimeParameter
 * @property {IitMethod} IsDataInSignedDataAvailable
 * @property {IitMethod} GetDataFromSignedData
 * @property {IitMethod} VerifyDataInternalOnTimeEx
 * @property {IitMethod} VerifyDataOnTimeEx
 * @property {IitMethod} PDFGetSignsCount
 * @property {IitMethod} PDFVerifyData
 * @property {IitMethod} ASiCGetSignsCount
 * @property {IitMethod} ASiCVerifyData
 * @property {IitMethod} XAdESGetSignsCount
 * @property {IitMethod} XAdESVerifyData
 */

/**
 * The global scope of this classic worker with what the IIT library reads (its settings) and defines once its scripts
 * ran (the factory, the reference type and the constants).
 * @typedef {object} WorkerScope
 * @property {(...urls: string[]) => void} importScripts
 * @property {(message: unknown, transfer?: Transferable[]) => void} postMessage
 * @property {((event: MessageEvent) => void) | null} onmessage
 * @property {number} EU_MAX_DATA_SIZE_MB
 * @property {boolean} EU_MODULE_INITIALIZE_ON_LOAD
 * @property {(() => void) | undefined} EUSignCPModuleLoaded
 * @property {() => EUSignLibrary} EUSignCP
 * @property {new (name: string, data: Uint8Array) => unknown} EndUserReference
 * @property {number} EU_UA_LANG
 * @property {number} EU_EN_LANG
 * @property {string} EU_SIGN_TYPE_PARAMETER
 * @property {number} EU_SIGN_TYPE_CADES_BES
 * @property {number} EU_SIGN_TYPE_CADES_T
 * @property {number} EU_SIGN_TYPE_CADES_C
 * @property {number} EU_SIGN_TYPE_CADES_X_LONG
 * @property {number} EU_SIGN_TYPE_CADES_X_LONG_TRUSTED
 * @property {number} EU_XADES_TYPE_DETACHED
 * @property {number} EU_XADES_TYPE_ENVELOPED
 * @property {number} EU_XADES_SIGN_LEVEL_B_B
 * @property {number} EU_XADES_SIGN_LEVEL_B_T
 * @property {number} EU_XADES_SIGN_LEVEL_B_LT
 * @property {number} EU_XADES_SIGN_LEVEL_B_LTA
 * @property {number} EU_PADES_SIGN_LEVEL_B_B
 * @property {number} EU_PADES_SIGN_LEVEL_B_T
 * @property {number} EU_PADES_SIGN_LEVEL_B_LT
 * @property {number} EU_PADES_SIGN_LEVEL_B_LTA
 * @property {number} EU_ASIC_TYPE_S
 * @property {number} EU_ASIC_TYPE_E
 * @property {number} EU_ASIC_SIGN_TYPE_CADES
 * @property {number} EU_ASIC_SIGN_TYPE_XADES
 * @property {number} EU_CERT_KEY_TYPE_DSTU4145
 * @property {number} EU_CERT_KEY_TYPE_RSA
 * @property {number} EU_CERT_KEY_TYPE_ECDSA
 * @property {number} EU_KEY_USAGE_DIGITAL_SIGNATURE
 * @property {number} EU_KEY_USAGE_NON_REPUDATION
 * @property {number} EU_KEY_USAGE_KEY_AGREEMENT
 * @property {number} EU_CTX_SIGN_DSTU4145_WITH_GOST34311
 * @property {number} EU_CTX_SIGN_DSTU4145_WITH_DSTU7564
 * @property {number} EU_CTX_SIGN_RSA_WITH_SHA
 * @property {number} EU_CTX_SIGN_ECDSA_WITH_SHA
 */

/**
 * A file the page sends.
 * @typedef {{name: string, data: ArrayBuffer}} WorkerFile
 */

/**
 * A file as bytes.
 * @typedef {{name: string, data: Uint8Array<ArrayBuffer>}} LoadedFile
 */

/** The global scope (the page's DOM types do not describe a worker's, nor the library's globals). */
const scope = /** @type {WorkerScope} */ (/** @type {unknown} */ (self));

/** Maximum size of data the library accepts (MB); the heap is 128 + 8 × this value. */
scope.EU_MAX_DATA_SIZE_MB = 25;

/** The library is initialized explicitly after loading. */
scope.EU_MODULE_INITIALIZE_ON_LOAD = false;

/**
 * Marks a Ukrainian message for translation; the page translates it (client.ts) when the error arrives.
 * @param {string} text The Ukrainian text.
 * @returns {string} The same text.
 */
const t = (text) => text;

/**
 * Creates an error whose message has `{0}`… placeholders, filled (after translation) on the page.
 * @param {string} message The Ukrainian message.
 * @param {...(string|number)} args The placeholder values.
 * @returns {Error & {args: (string|number)[]}} The error.
 */
function formatError(message, ...args) {
    return Object.assign(new Error(message), { args });
}

/** Error code of "end of enumeration". */
const END_OF_ENUM = 0x0007;

/** Error code of "certificate not found". */
const CERT_NOT_FOUND = 0x0033;

/** @type {EUSignLibrary | null} The EUSignCP instance. */
let euSign = null;

/** @type {Array<any>} The qualified trust service providers (CAs.json). */
let providers = [];

/** @type {any} The context that owns the private key. */
let keyContext = null;

/** @type {any} The private key context. */
let privateKey = null;

/** @type {number} The signing algorithm matching the key certificate. */
let signAlgorithm = 0;

/** @type {any} A context used for verification. */
let verifyContext = null;

/** @type {Promise<void>|null} Resolves when the core has been loaded. */
let loaded = null;

/**
 * The started library.
 * @returns {EUSignLibrary} The instance.
 * @throws {Error} Before "init" succeeded.
 */
function library() {
    if (!euSign) {
        throw new Error(t("Бібліотека підпису не працює. Перезавантажте сторінку."));
    }

    return euSign;
}

/**
 * The first file of a command.
 * @param {LoadedFile[]} files The files.
 * @returns {LoadedFile} The first one.
 * @throws {Error} When the page sent none.
 */
function firstOf(files) {
    const [first] = files;
    if (!first) {
        throw new Error(t("Не обрано жодного файлу."));
    }

    return first;
}

/**
 * Loads the library scripts and waits for the asm.js core to start. Each script is fetched, checked against the
 * SHA-256 built into the bundle and run from a `blob:` URL of the checked bytes (the worker's Content-Security-Policy
 * allows no other scripts), so a script changed on the server or on the way never runs next to the private key.
 * @param {string[]} scripts Absolute URLs: types, module, core.
 * @returns {Promise<void>} Resolves when the core is ready.
 */
function loadLibrary(scripts) {
    if (loaded) {
        return loaded;
    }

    loaded = new Promise((resolve, reject) => {
        // Called by the library (euscpm.js postRun) once the core is running.
        scope.EUSignCPModuleLoaded = () => resolve();
        importVerified(scripts, {
            fetchBytes: fetchScript,
            importScripts: (...urls) => scope.importScripts(...urls),
        }).catch(reject);
    });

    // A failed load (no network, a blocked or changed script) is tried again by the next "init" instead of failing forever.
    loaded.catch(() => {
        loaded = null;
    });

    return loaded;
}

/**
 * The code of an error of the library (it throws objects with `errorCode`).
 * @param {unknown} error The thrown value.
 * @returns {number | undefined} The code, or undefined for another error.
 */
function errorCodeOf(error) {
    return typeof error === "object" && error !== null && "errorCode" in error && typeof error.errorCode === "number"
        ? error.errorCode
        : undefined;
}

/**
 * What the library reports when a request brought no answer: no connection, no certificate found, no time-stamp, no status.
 */
const unanswered = [0x0005, CERT_NOT_FOUND, 0x0041, 0x0051];

/**
 * Converts any thrown value into a plain, transferable error. The library does not tell a provider that is silent from the
 * cabinet's relay that had no room for the request (review R6-E03): the answers of the relay do.
 * @param {any} error The error.
 * @returns {{code: number, message: string, args?: string[]}} The normalized error.
 */
function normalizeError(error) {
    const code = errorCodeOf(error) ?? -1;
    /** @type {Record<number, string>} */
    const known = {
        0x0005: t("Немає зв'язку з сервером надавача. Перевірте з'єднання та спробуйте ще раз."),
        0x0018: t("Неправильний пароль або пошкоджений файл ключа."),
        0x0033: t("Не вдалося знайти сертифікат ключа. Оберіть надавача вручну або додайте файли сертифікатів."),
        0x0034: t("Строк дії сертифіката ключа закінчився або ще не настав."),
        0x0035: t("Сертифікат ключа скасовано (у списку відкликаних)."),
        0x0041: t(
            "Не вдалося отримати позначку часу. Спробуйте пізніше. Для власних файлів можна також обрати формат без неї: CAdES-BES, XAdES-B-B чи PAdES-B-B.",
        ),
        0x0051: t("Не вдалося перевірити статус сертифіката (OCSP). Спробуйте пізніше."),
        0x0053: t("Надавач відповів, що сертифікат ключа недійсний (OCSP)."),
    };
    const busy = relayBusy && unanswered.includes(code);
    const own = busy
        ? t("Сервер зараз обробляє багато запитів підпису. Спробуйте ще раз за хвилину.")
        : Object.hasOwn(known, code)
          ? known[code]
          : undefined;
    const message =
        own ||
        (error && (error.message || (error.toString && error.toString()))) ||
        t("Бібліотека підпису повідомила про невідому помилку. Спробуйте ще раз; якщо вона повториться, створіть звернення до підтримки.");
    const args = !own && error && Array.isArray(error.args) ? error.args.map(String) : undefined;
    return { code, message: String(message), args };
}

/**
 * Fetches a script of the library from the same origin (the trust list goes through `readTrustList`, which checks it).
 * @param {string} url The URL.
 * @returns {Promise<Uint8Array<ArrayBuffer>>} The bytes.
 */
async function fetchScript(url) {
    const response = await fetch(url, { credentials: "same-origin" });
    if (!response.ok) {
        throw formatError(t("Не вдалося завантажити {0} ({1})."), url, response.status);
    }

    return new Uint8Array(await response.arrayBuffer());
}

/**
 * Applies the base settings: in-memory file store, no outgoing proxy, online mode, OCSP access points of every provider.
 * @param {string} proxy The relay URL.
 */
function applyBaseSettings(proxy) {
    library().SetXMLHTTPProxyService(proxy);

    let settings = library().CreateFileStoreSettings();
    settings.SetPath("");
    settings.SetSaveLoadedCerts(true);
    library().SetFileStoreSettings(settings);

    library().SetProxySettings(library().CreateProxySettings());

    settings = library().CreateModeSettings();
    settings.SetOfflineMode(false);
    library().SetModeSettings(settings);

    library().SetTSPSettings(library().CreateTSPSettings());

    settings = library().CreateOCSPSettings();
    settings.SetUseOCSP(true);
    settings.SetBeforeStore(true);
    settings.SetAddress("");
    settings.SetPort("80");
    library().SetOCSPSettings(settings);

    library().SetCMPSettings(library().CreateCMPSettings());
    library().SetLDAPSettings(library().CreateLDAPSettings());

    settings = library().CreateOCSPAccessInfoModeSettings();
    settings.SetEnabled(true);
    library().SetOCSPAccessInfoModeSettings(settings);

    settings = library().CreateOCSPAccessInfoSettings();
    for (const provider of providers) {
        settings.SetAddress(provider.ocspAccessPointAddress);
        settings.SetPort(provider.ocspAccessPointPort);
        for (const issuer of provider.issuerCNs) {
            settings.SetIssuerCN(issuer);
            library().SetOCSPAccessInfoSettings(settings);
        }
    }
}

/**
 * Applies the TSP, OCSP and CMP settings of a provider.
 * @param {any|null} provider The provider (CAs.json entry) or null for offline mode.
 */
function applyProviderSettings(provider) {
    const offline = !provider || provider.address === "";
    const useCmp = !offline && provider.cmpAddress !== "";

    let settings = library().CreateTSPSettings();
    if (!offline) {
        settings.SetGetStamps(true);
        settings.SetAddress(provider.tspAddress);
        settings.SetPort(provider.tspAddressPort || "80");
    }

    library().SetTSPSettings(settings);

    settings = library().CreateOCSPSettings();
    if (!offline) {
        settings.SetUseOCSP(true);
        settings.SetBeforeStore(true);
        settings.SetAddress(provider.ocspAccessPointAddress);
        settings.SetPort(provider.ocspAccessPointPort || "80");
    }

    library().SetOCSPSettings(settings);

    settings = library().CreateCMPSettings();
    settings.SetUseCMP(useCmp);
    if (useCmp) {
        settings.SetAddress(provider.cmpAddress);
        settings.SetPort("80");
    }

    library().SetCMPSettings(settings);
    library().SetLDAPSettings(library().CreateLDAPSettings());
}

/**
 * Frees the loaded private key.
 */
function releaseKey() {
    if (privateKey) {
        try {
            library().CtxFreePrivateKey(privateKey);
        } catch {
            /* Already released. */
        }
    }

    if (keyContext) {
        try {
            library().CtxFree(keyContext);
        } catch {
            /* Already released. */
        }
    }

    privateKey = null;
    keyContext = null;
    signAlgorithm = 0;
}

/**
 * The library's values of the CAdES levels (also inside ASiC): X Long with the full CA data, X Long, C, T and BES.
 * @returns {Record<string, number>} The values by level.
 */
function cadesLevels() {
    return {
        "XL-CSK": scope.EU_SIGN_TYPE_CADES_X_LONG | scope.EU_SIGN_TYPE_CADES_X_LONG_TRUSTED,
        XL: scope.EU_SIGN_TYPE_CADES_X_LONG,
        C: scope.EU_SIGN_TYPE_CADES_C,
        T: scope.EU_SIGN_TYPE_CADES_T,
        BES: scope.EU_SIGN_TYPE_CADES_BES,
    };
}

/**
 * The library's values of the XAdES baseline levels (also inside ASiC).
 * @returns {Record<string, number>} The values by level.
 */
function xadesLevels() {
    return {
        "B-LTA": scope.EU_XADES_SIGN_LEVEL_B_LTA,
        "B-LT": scope.EU_XADES_SIGN_LEVEL_B_LT,
        "B-T": scope.EU_XADES_SIGN_LEVEL_B_T,
        "B-B": scope.EU_XADES_SIGN_LEVEL_B_B,
    };
}

/**
 * The library's values of the PAdES baseline levels.
 * @returns {Record<string, number>} The values by level.
 */
function padesLevels() {
    return {
        "B-LTA": scope.EU_PADES_SIGN_LEVEL_B_LTA,
        "B-LT": scope.EU_PADES_SIGN_LEVEL_B_LT,
        "B-T": scope.EU_PADES_SIGN_LEVEL_B_T,
        "B-B": scope.EU_PADES_SIGN_LEVEL_B_B,
    };
}

/**
 * Looks a level up in a table of the library's values (only the table's own entries: a level such as "constructor"
 * finds nothing).
 * @param {Record<string, number>} table The values by level.
 * @param {string} level The level the page sent.
 * @returns {number | undefined} The value, or undefined when the table has no such level.
 */
function levelOf(table, level) {
    return Object.hasOwn(table, level) ? table[level] : undefined;
}

/**
 * The algorithm to sign with: a DSTU 4145 key signs with the hash the signer chose (DSTU 7564 unless GOST 34.311 was
 * chosen); an ECDSA or RSA key keeps the algorithm of its certificate.
 * @param {string | undefined} choice The signer's choice, `DSTU7564` or `GOST34311`.
 * @returns {number} The library's algorithm.
 */
function algorithmFor(choice) {
    const dstu = signAlgorithm === scope.EU_CTX_SIGN_DSTU4145_WITH_DSTU7564 || signAlgorithm === scope.EU_CTX_SIGN_DSTU4145_WITH_GOST34311;
    if (!dstu) {
        return signAlgorithm;
    }

    return choice === "GOST34311" ? scope.EU_CTX_SIGN_DSTU4145_WITH_GOST34311 : scope.EU_CTX_SIGN_DSTU4145_WITH_DSTU7564;
}

/**
 * Picks the signing certificate of the key and the matching signing algorithm.
 * @param {boolean} [international] Whether only an RSA or ECDSA certificate will do (a document for recipients in the EU).
 * @returns {{info: any, algorithm: number}} The certificate info and algorithm.
 */
function resolveSigningCertificate(international = false) {
    /** @type {[number, number | null][]} */
    const known = [
        [scope.EU_CERT_KEY_TYPE_DSTU4145, null],
        [scope.EU_CERT_KEY_TYPE_RSA, scope.EU_CTX_SIGN_RSA_WITH_SHA],
        [scope.EU_CERT_KEY_TYPE_ECDSA, scope.EU_CTX_SIGN_ECDSA_WITH_SHA],
    ];
    const candidates = international ? known.filter(([, algorithm]) => algorithm !== null) : known;

    for (const [keyType, algorithm] of candidates) {
        try {
            const certificate = library().CtxGetOwnCertificate(privateKey, keyType, scope.EU_KEY_USAGE_DIGITAL_SIGNATURE);
            const info = certificate.GetInfoEx();
            if (algorithm !== null) {
                return { info, algorithm };
            }

            // DSTU 7564 (Kupyna) hash types are 7, 8 and 9; otherwise GOST 34.311.
            const kupyna = [7, 8, 9].includes(info.certHashType);
            return { info, algorithm: kupyna ? scope.EU_CTX_SIGN_DSTU4145_WITH_DSTU7564 : scope.EU_CTX_SIGN_DSTU4145_WITH_GOST34311 };
        } catch {
            /* Try the next key type. */
        }
    }

    throw { errorCode: CERT_NOT_FOUND };
}

/**
 * Reads the key, downloading certificates through CMP when the key container has none.
 * @param {Uint8Array} keyBytes The key container.
 * @param {string} password The password.
 * @param {any|null} provider The chosen provider, or null for automatic detection.
 * @returns {any} The private key context.
 */
function readPrivateKey(keyBytes, password, provider) {
    keyContext = library().CtxCreate();
    try {
        return library().CtxReadPrivateKeyBinary(keyContext, keyBytes, password);
    } catch (error) {
        if (errorCodeOf(error) !== CERT_NOT_FOUND) {
            throw error;
        }
    }

    // Key-6.dat usually carries no certificates: ask the CMP servers of the chosen (or every) provider.
    const servers = (provider ? [provider] : providers).filter((p) => p.cmpAddress).map((p) => `${p.cmpAddress}:80`);
    const keyInfo = library().GetKeyInfoBinary(keyBytes, password);
    const certificates = library().GetCertificatesByKeyInfo(keyInfo, servers);
    library().SaveCertificates(certificates);
    return library().CtxReadPrivateKeyBinary(keyContext, keyBytes, password);
}

/**
 * Converts owner and certificate data into a plain object.
 * @param {any} owner The owner info.
 * @param {any|null} certificate The certificate info.
 * @returns {object} The summary.
 */
function describeOwner(owner, certificate) {
    return {
        country: (certificate && certificate.subjCountry) || null,
        fullName: owner.subjFullName || owner.subjCN || "",
        commonName: owner.subjCN || "",
        organization: owner.subjOrg || null,
        title: owner.subjTitle || null,
        drfo: owner.subjDRFOCode || null,
        edrpou: owner.subjEDRPOUCode || null,
        issuer: owner.issuerCN || owner.issuer || "",
        serial: owner.serial || "",
        validFrom: certificate && certificate.certBeginTime ? new Date(certificate.certBeginTime).toISOString() : null,
        validTo: certificate && certificate.certEndTime ? new Date(certificate.certEndTime).toISOString() : null,
    };
}

/** The object identifier of the extended key usage of an electronic seal (Ukrainian profile). */
const STAMP_USAGE = "1.2.804.2.1.1.1.3.9";

/**
 * The name of a certificate's public key type.
 * @param {number} type The library's EU_CERT_KEY_TYPE_ value.
 * @returns {"DSTU4145"|"RSA"|"ECDSA"|null} The name, or null for an unknown type.
 */
function keyTypeOf(type) {
    switch (type) {
        case scope.EU_CERT_KEY_TYPE_DSTU4145:
            return "DSTU4145";
        case scope.EU_CERT_KEY_TYPE_RSA:
            return "RSA";
        case scope.EU_CERT_KEY_TYPE_ECDSA:
            return "ECDSA";
        default:
            return null;
    }
}

/**
 * Describes a certificate of a key: what its key is for, its type, serial number, issuer, validity and its bytes (the
 * page offers it as a .cer download).
 * @param {any} info The library's extended certificate info.
 * @param {Uint8Array} data The certificate (DER).
 * @returns {object} The summary.
 */
function describeCertificate(info, data) {
    return {
        usage: Number(info.keyUsageType) || 0,
        keyType: keyTypeOf(info.publicKeyType),
        serial: info.serial || "",
        issuer: info.issuerCN || info.issuer || "",
        validFrom: isoTime(info.certBeginTime),
        validTo: isoTime(info.certEndTime),
        data: new Uint8Array(data),
    };
}

/**
 * Lists every certificate of the key read: the signature (and non-repudiation) certificate and the key agreement one
 * of a DSTU 4145 key, those of RSA and ECDSA keys.
 * @returns {object[]} The certificates, as {@link describeCertificate} describes them.
 */
function ownCertificates() {
    const list = [];
    // A key holds a handful of certificates; the bound only guards against a library that never ends the enumeration.
    for (let index = 0; index < 32; index++) {
        let certificate;
        try {
            certificate = library().CtxEnumOwnCertificates(privateKey, index);
        } catch (error) {
            if (errorCodeOf(error) === END_OF_ENUM) {
                break;
            }

            throw error;
        }

        if (!certificate) {
            break;
        }

        list.push(describeCertificate(certificate.GetInfoEx(), certificate.GetData()));
    }

    return list;
}

/**
 * What the certificate of a verified signature says about the signer, as Дія's protocol shows it: the key type
 * (the signature algorithm), whether the certificate is qualified, whether the key is on a qualified device and
 * whether it is an electronic seal.
 * @param {any|null} info The library's extended certificate info of the signer, or null when it could not be read.
 * @returns {object} The details (nulls when unknown).
 */
function signerDetails(info) {
    if (!info) {
        return { keyType: null, qualified: null, qscd: null, stamp: false };
    }

    const usages = String(info.extKeyUsages || "");
    const stamp =
        info.publicKeyType === scope.EU_CERT_KEY_TYPE_DSTU4145 &&
        (Number(info.keyUsageType) & scope.EU_KEY_USAGE_DIGITAL_SIGNATURE) !== 0 &&
        (usages.includes(STAMP_USAGE) || usages.includes("Цифрова печатка"));
    return { keyType: keyTypeOf(info.publicKeyType), qualified: Boolean(info.isPowerCert), qscd: Boolean(info.isQSCD), stamp };
}

/**
 * Runs a library call that only adds detail; a failure leaves the detail out instead of failing the verification.
 * @template T
 * @param {() => T} read The call.
 * @returns {T|null} Its result, or null.
 */
function optional(read) {
    try {
        return read();
    } catch {
        return null;
    }
}

/**
 * The level of a CAdES signature by the library's sign type (EU_SIGN_TYPE_CADES_…).
 * @param {number|null} type The sign type.
 * @returns {string|null} The level («XL-CSK», «XL», «C», «T», «BES»), or null.
 */
function cadesLevelOf(type) {
    if (type === null) {
        return null;
    }

    if ((type & scope.EU_SIGN_TYPE_CADES_X_LONG_TRUSTED) !== 0) {
        return "XL-CSK";
    }

    const levels = /** @type {[number, string][]} */ ([
        [scope.EU_SIGN_TYPE_CADES_X_LONG, "XL"],
        [scope.EU_SIGN_TYPE_CADES_C, "C"],
        [scope.EU_SIGN_TYPE_CADES_T, "T"],
        [scope.EU_SIGN_TYPE_CADES_BES, "BES"],
    ]);
    return levels.find(([value]) => (type & value) !== 0)?.[1] ?? null;
}

/**
 * The level of a XAdES or PAdES signature by the library's baseline level (B-B 1, B-T 4, B-LT 16, B-LTA 32).
 * @param {number|null} level The level.
 * @returns {string|null} The level («B-LTA», «B-LT», «B-T», «B-B»), or null.
 */
function baselineLevelOf(level) {
    switch (level) {
        case 32:
            return "B-LTA";
        case 16:
            return "B-LT";
        case 4:
            return "B-T";
        case 1:
            return "B-B";
        default:
            return null;
    }
}

/**
 * Converts a library time value into an ISO string.
 * @param {Date|string|number|null|undefined} value The time.
 * @returns {string|null} The ISO time, or null when absent or invalid.
 */
function isoTime(value) {
    if (!value) {
        return null;
    }

    const date = value instanceof Date ? value : new Date(value);
    return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

/**
 * Converts the signing time a PDF signature dictionary claims (/M, a PDF date such as `D:20261208120000+02'00'`, as the
 * reading through the cross-reference found it) into an ISO time. PAdES forbids the signing-time attribute, so without
 * a signature time-stamp this is the only time a PDF carries.
 * @param {string|null|undefined} value The PDF date.
 * @returns {string|null} The ISO time, or null when there is none.
 */
function pdfClaimedTime(value) {
    const m = /^D:(\d{4})(\d{2})?(\d{2})?(\d{2})?(\d{2})?(\d{2})?([Z+-])?(\d{2})?'?(\d{2})?'?$/.exec(value ?? "");
    if (!m) {
        return null;
    }

    const [, year, month = "01", day = "01", hour = "00", minute = "00", second = "00", sign, offsetHours = "00", offsetMinutes = "00"] = m;
    const zone = !sign || sign === "Z" ? "Z" : `${sign}${offsetHours}:${offsetMinutes}`;
    return isoTime(`${year}-${month}-${day}T${hour}:${minute}:${second}${zone}`);
}

/**
 * Describes a verified signature. The time is the signing-time attribute, otherwise the signature time-stamp,
 * otherwise (PDF only) the time the signature dictionary claims.
 * @param {any} signInfo The library sign info.
 * @param {string|null} [claimedTime] The time claimed by the container (PDF /M).
 * @param {any|null} [signer] The signer's certificate (the library's EndUserCertificate), when it could be read.
 * @param {string|null} [level] The signature's level, when the library told it.
 * @returns {object} The summary.
 */
function describeSignature(signInfo, claimedTime, signer = null, level = null) {
    const owner = signInfo.ownerInfo || {};
    const time = signInfo.timeInfo || {};
    const signed = time.isTimeAvail ? isoTime(time.time) : null;
    const stamp = time.isSignTimeStampAvail ? isoTime(time.signTimeStamp) : null;
    const info = signer ? signer.GetInfoEx() : null;
    // As Дія reads it: the qualified time-stamp of the signature first, then the time the signature holds (a
    // time-stamp of the data, or only the signing-time attribute), then what the document claims.
    return {
        signer: describeOwner(owner, info),
        time: stamp || signed || claimedTime || null,
        isTimeStamp: stamp ? true : Boolean(signed && time.isTimeStamp),
        isSignatureTimeStamp: Boolean(stamp),
        isClaimed: !signed && !stamp && Boolean(claimedTime),
        level,
        ...signerDetails(info),
    };
}

/** @type {string} The antiforgery token the relay asks for (the latest "init" brings the current one). */
let relayToken = "";

/** @type {boolean} Whether the request methods have been wrapped already. */
let relayPatched = false;

/** @type {boolean} Whether the relay refused a request of the command under way for want of room. */
let relayBusy = false;

/**
 * Remembers that the relay had no room for a request: 503, or 429 beyond the limit of a minute. A provider that fails is
 * another answer (502, 504).
 * @this {XMLHttpRequest}
 * @returns {void}
 */
function noteRelayAnswer() {
    if (this.status === 503 || this.status === 429) {
        relayBusy = true;
    }
}

/**
 * Makes every request of the library to the relay carry the antiforgery token of the signed-in person: the relay is a
 * server endpoint that makes outgoing requests, so another site must not be able to make the browser call it. The answers
 * that say the relay is busy are remembered ({@link noteRelayAnswer}).
 * @param {string} proxy The relay URL (the library adds its query to it).
 */
function sendTokenToRelay(proxy) {
    if (relayPatched) {
        return;
    }

    relayPatched = true;
    const open = XMLHttpRequest.prototype.open;
    const send = XMLHttpRequest.prototype.send;

    /** @type {WeakSet<XMLHttpRequest>} The requests that go to the relay. */
    const toRelay = new WeakSet();

    /**
     * Remembers whether the request goes to the relay.
     * @this {XMLHttpRequest}
     * @param {string} method The method.
     * @param {string | URL} url The address.
     * @param {...unknown} rest The other arguments.
     * @returns {void}
     */
    XMLHttpRequest.prototype.open = function openWithToken(method, url, ...rest) {
        if (String(url).startsWith(proxy)) {
            toRelay.add(this);
            this.addEventListener("load", noteRelayAnswer);
        } else {
            toRelay.delete(this);
            this.removeEventListener("load", noteRelayAnswer);
        }

        Reflect.apply(open, this, [method, url, ...rest]);
    };

    /**
     * Adds the token to a request to the relay.
     * @this {XMLHttpRequest}
     * @param {Document | XMLHttpRequestBodyInit | null} [body] The body.
     * @returns {void}
     */
    XMLHttpRequest.prototype.send = function sendWithToken(body) {
        if (toRelay.has(this) && relayToken) {
            this.setRequestHeader("X-CSRF-TOKEN", relayToken);
        }

        send.call(this, body);
    };
}

/**
 * The library's functions the checks of a signed version use (`previousVersion.ts`).
 * @returns {import("./previousVersion").SignedVersionReader} The functions.
 */
function previousChecks() {
    return {
        pdfSignatures: (bytes) => library().PDFGetSignsCount(bytes),
        cadesSignatures: (bytes) => library().CtxGetSignsCount(verifyContext, bytes),
        asicSignatures: (bytes) => library().ASiCGetSignsCount(bytes),
        cadesContent: (bytes) => (library().IsDataInSignedDataAvailable(bytes) ? library().GetDataFromSignedData(bytes) : null),
    };
}

/** Command handlers. */
const handlers = {
    /**
     * Loads and configures the library.
     * @param {{scripts: string[], proxy: string, casUrl: string, certificatesUrl: string, language?: string, antiforgery?: string}} params The parameters
     * (language: "uk" or "en", for the library's own error messages; antiforgery: the token the relay asks for).
     * @returns {Promise<{providers: string[]}>} The provider names.
     */
    async init(params) {
        if (euSign) {
            return { providers: providers.map((p) => p.issuerCNs[0]) };
        }

        relayToken = params.antiforgery ?? "";
        sendTokenToRelay(params.proxy);
        await loadLibrary(params.scripts);
        try {
            euSign = scope.EUSignCP();
            euSign.Initialize();
            euSign.SetErrorMessageLanguage(params.language === "en" ? scope.EU_EN_LANG : scope.EU_UA_LANG);

            // Both files of the trust list are checked against the digests the server gave them (review R6-V02).
            const trust = await readTrustList({ providers: params.casUrl, certificates: params.certificatesUrl });
            providers = trust.providers;
            applyBaseSettings(params.proxy);
            library().SaveCertificates(trust.certificates);
            verifyContext = library().CtxCreate();
        } catch (error) {
            // A half-initialized library would make the next "init" return early and every later call fail
            // strangely: forget it, so the next attempt starts over.
            euSign = null;
            verifyContext = null;
            providers = [];
            throw error;
        }

        return { providers: providers.map((p) => p.issuerCNs[0]) };
    },

    /**
     * Reads a file key (Key-6.dat, PFX/P12, PK8, JKS, ZS2).
     * @param {{fileName: string, key: ArrayBuffer, password: string, provider: number, certificates: ArrayBuffer[]}} params The parameters.
     * @returns {object} The key owner.
     */
    readKey(params) {
        releaseKey();
        const fileBytes = new Uint8Array(params.key);
        let keyBytes = fileBytes;
        const provider = params.provider >= 0 ? providers[params.provider] : null;

        try {
            for (const certificate of params.certificates || []) {
                library().SaveCertificates(new Uint8Array(certificate));
            }

            if (/\.jks$/i.test(params.fileName)) {
                const alias = library().EnumJKSPrivateKeys(keyBytes, 0);
                const jks = library().GetJKSPrivateKey(keyBytes, alias);
                for (let i = 0; i < jks.GetCertificatesCount(); i++) {
                    library().SaveCertificate(jks.GetCertificate(i));
                }

                keyBytes = jks.GetPrivateKey();
            }

            if (provider) {
                applyProviderSettings(provider);
            }

            privateKey = readPrivateKey(keyBytes, params.password, provider);
            const owner = privateKey.GetOwnerInfo();
            const detected = provider || providers.find((p) => p.issuerCNs.includes(owner.issuerCN)) || null;
            applyProviderSettings(detected);

            const { info, algorithm } = resolveSigningCertificate();
            signAlgorithm = algorithm;
            return { ...describeOwner(owner, info), certificates: ownCertificates() };
        } catch (error) {
            releaseKey();
            if (errorCodeOf(error) === END_OF_ENUM) {
                throw { errorCode: 0x0018 };
            }

            throw error;
        } finally {
            // Of a JKS container both the file and the key taken out of it.
            fileBytes.fill(0);
            keyBytes.fill(0);
        }
    },

    /**
     * Signs data with the loaded key.
     * @param {{format: string, packaging: string, level: string, algorithm?: string, files: WorkerFile[], previous?: {data: ArrayBuffer, signatures: number} | null, international?: boolean}} params
     * The parameters (level: for ASiC also the signature inside, CAdES or XAdES; algorithm: of a DSTU 4145 key,
     * `DSTU7564` or `GOST34311`; previous: the signed version to add the signature to and the number of signatures
     * it must hold; international: sign with an RSA or ECDSA certificate or not at all).
     * @returns {Promise<{signature: Uint8Array, signedAt: string}>} The signature.
     */
    async sign(params) {
        if (!privateKey) {
            throw new Error(t("Спершу зчитайте ключ."));
        }

        const files = params.files.map((f) => ({ name: f.name, data: new Uint8Array(f.data) }));
        const first = firstOf(files);
        const references = () => files.map((f) => new scope.EndUserReference(f.name, f.data));

        // A document already signed in a cumulative format (CAdES, PAdES, ASiC-E): the new signature is added to the
        // newest signed version, so one file ends up holding every signature. The library appends nothing to XAdES and
        // ASiC-S, so their signatures stay independent: every signer signs the document itself.
        const prior = isCumulative(params.format) ? params.previous : null;
        const previous = prior ? new Uint8Array(prior.data) : null;
        if (prior && previous) {
            // A signed PDF is read through its cross-reference; its streams are inflated asynchronously.
            await checkPrevious(params.format, previous, first.data, prior.signatures, previousChecks());

            // The page may have released the key ("reset") while the check was waiting.
            if (!privateKey) {
                throw new Error(t("Спершу зчитайте ключ."));
            }
        }
        const detached = params.packaging === "Detached";
        const algorithm = params.international ? resolveSigningCertificate(true).algorithm : algorithmFor(params.algorithm);
        const cades = levelOf(cadesLevels(), params.level);
        const xades = levelOf(xadesLevels(), params.level);
        const pades = levelOf(padesLevels(), params.level);
        /**
         * Fails for a level the format has no value of, instead of passing undefined to the library.
         * @param {number | undefined} value The library's value of the level.
         * @returns {number} The value.
         */
        const required = (value) => {
            if (value === undefined) {
                throw formatError(t("Невідомий рівень підпису {0} для формату {1}."), String(params.level), String(params.format));
            }

            return value;
        };

        let signature;
        switch (params.format) {
            case "CAdES":
                // The library adds no second signature of a signer the file already holds and calls that damaged data
                // (found with a real key on 2027-01-02): the person is told what is the matter instead.
                if (previous && library().CtxIsAlreadySigned(privateKey, algorithm, previous)) {
                    throw new Error(t("Цим ключем документ уже підписано: другий підпис тим самим ключем до цього файлу додати не можна."));
                }

                library().SetRuntimeParameter(scope.EU_SIGN_TYPE_PARAMETER, required(cades));
                signature = previous
                    ? library().CtxAppendSign(privateKey, algorithm, detached ? first.data : null, previous, true, false)
                    : library().CtxSignData(privateKey, algorithm, first.data, detached, true, false);
                break;
            case "XAdES":
                // "Enveloped" places the signature inside the signed XML document (the library makes it for one XML
                // file only; the page offers it for nothing else); any other file is signed detached. The enveloping
                // type (the data inside the signature) fails for a file that is no XML and is never used.
                signature = library().CtxXAdESSignData(
                    privateKey,
                    algorithm,
                    detached ? scope.EU_XADES_TYPE_DETACHED : scope.EU_XADES_TYPE_ENVELOPED,
                    required(xades),
                    references(),
                    false,
                );
                break;
            case "PAdES":
                // Signing the signed PDF adds an incremental signature; the earlier ones stay intact.
                signature = library().CtxPDFSignData(privateKey, algorithm, previous || first.data, required(pades), false);
                break;
            case "AsicS":
            case "AsicE": {
                // The signature inside the container follows the level: a CAdES level puts CAdES inside, a baseline
                // level XAdES. Appending a signature uses the same level; it happens for ASiC-E only (`previous` is
                // null for ASiC-S: the library cannot append to it, so every signer makes a container of their own).
                const insideCades = cades !== undefined;
                const level = insideCades ? cades : required(xades);
                if (insideCades) {
                    library().SetRuntimeParameter(scope.EU_SIGN_TYPE_PARAMETER, level);
                }

                const single = params.format === "AsicS";
                signature = previous
                    ? library().CtxASiCAppendSign(privateKey, algorithm, level, null, previous, false)
                    : library().CtxASiCSignData(
                          privateKey,
                          algorithm,
                          single ? scope.EU_ASIC_TYPE_S : scope.EU_ASIC_TYPE_E,
                          insideCades ? scope.EU_ASIC_SIGN_TYPE_CADES : scope.EU_ASIC_SIGN_TYPE_XADES,
                          level,
                          single ? references().slice(0, 1) : references(),
                          false,
                      );
                break;
            }
            default:
                throw new Error(t("Невідомий формат підпису."));
        }

        return { signature, signedAt: new Date().toISOString() };
    },

    /**
     * Verifies a signature container (CAdES, XAdES, PAdES or ASiC) with optional detached data.
     * @param {{files: WorkerFile[]}} params The files.
     * @returns {Promise<object>} The verification result.
     */
    async verify(params) {
        const files = params.files.map((f) => ({ name: f.name, data: new Uint8Array(f.data) }));
        const container = files.find((f) => /\.(p7s|pdf|xml|asics|asice|scs|sce|zip)$/i.test(f.name)) ?? firstOf(files);
        const data = files.filter((f) => f !== container);
        const signatures = [];
        let format = "CAdES";
        let content = null;
        let changedAfterSigning = false;
        let structureUnchecked = false;
        /** @type {"Detached"|"Enveloped"|null} */
        let packaging = null;
        /** @type {"CAdES"|"XAdES"|null} */
        let kind = null;
        /** @type {"S"|"E"|null} */
        let asic = null;

        if (/\.pdf$/i.test(container.name)) {
            format = "PAdES";
            // Read through the cross-reference, as a viewer reads it (review R6-Q01); never by searching the text.
            const reading = await readPdfSignatures(container.data);
            if (reading.readable && reading.signingTimes.length === 0) {
                // The library reports a PDF without signatures as damaged data; say what actually happened.
                throw new Error(
                    t(
                        "У цьому PDF немає підписів. Якщо файл завантажено з картки документа, візьміть підписаний PDF у розділі «Підписи», а не оригінал документа.",
                    ),
                );
            }

            const count = library().PDFGetSignsCount(container.data);
            for (let i = 0; i < count; i++) {
                signatures.push(
                    describeSignature(
                        library().PDFVerifyData(i, container.data),
                        pdfClaimedTime(reading.signingTimes[i]),
                        optional(() => library().PDFGetSignerInfo(i, container.data)),
                        baselineLevelOf(optional(() => library().PDFGetSignType(i, container.data))),
                    ),
                );
            }

            // Tied to the signatures the library reports: a dictionary written to look like a signature is none (R6-N01).
            // A structure the reader cannot read (encrypted, broken, beyond its limits) decides nothing: the page warns
            // that it was not checked instead of calling the signatures valid.
            structureUnchecked = !reading.readable;
            changedAfterSigning = reading.readable && !(reading.signedToTheEnd && agreesWithLibrary(reading, count));
        } else if (/\.(asics|asice|scs|sce|zip)$/i.test(container.name)) {
            format = "ASiC";
            // ASiC-S (one file) or ASiC-E (extended): the library reads the container, the name is only a fallback.
            const type = optional(() => library().ASiCGetASiCType(container.data));
            asic =
                type === scope.EU_ASIC_TYPE_S
                    ? "S"
                    : type === scope.EU_ASIC_TYPE_E
                      ? "E"
                      : /\.(asics|scs)$/i.test(container.name)
                        ? "S"
                        : /\.(asice|sce)$/i.test(container.name)
                          ? "E"
                          : null;
            const count = library().ASiCGetSignsCount(container.data);
            // The signature inside (EU_ASIC_SIGN_TYPE_CADES or _XADES) decides how its level reads.
            const inside = optional(() => library().ASiCGetSignType(container.data));
            kind = inside === scope.EU_ASIC_SIGN_TYPE_CADES ? "CAdES" : inside === scope.EU_ASIC_SIGN_TYPE_XADES ? "XAdES" : null;
            for (let i = 0; i < count; i++) {
                const level = optional(() => library().ASiCGetSignLevel(i, container.data));
                signatures.push(
                    describeSignature(
                        library().ASiCVerifyData(i, container.data),
                        null,
                        optional(() => library().ASiCGetSignerInfo(i, container.data)),
                        kind === "CAdES" ? cadesLevelOf(level) : baselineLevelOf(level),
                    ),
                );
            }
        } else if (/\.xml$/i.test(container.name)) {
            format = "XAdES";
            const references = data.length > 0 ? data.map((f) => new scope.EndUserReference(f.name, f.data)) : null;
            const count = library().XAdESGetSignsCount(container.data);
            // Files beside the signature make it detached; otherwise the data is inside the XML document.
            packaging = references ? "Detached" : "Enveloped";
            for (let i = 0; i < count; i++) {
                signatures.push(
                    describeSignature(
                        library().XAdESVerifyData(references, i, container.data),
                        null,
                        optional(() => library().XAdESGetSignerInfo(i, container.data)),
                        baselineLevelOf(optional(() => library().XAdESGetSignLevel(i, container.data))),
                    ),
                );
            }
        } else {
            const internal = library().IsDataInSignedDataAvailable(container.data);
            if (!internal && data.length === 0) {
                throw new Error(t("Це зовнішній підпис: додайте також файл, який було підписано."));
            }

            const count = library().CtxGetSignsCount(verifyContext, container.data);
            packaging = internal ? "Enveloped" : "Detached";
            for (let i = 0; i < count; i++) {
                const info = internal
                    ? library().VerifyDataInternalOnTimeEx(i, container.data, null, false, false)
                    : library().VerifyDataOnTimeEx(firstOf(data).data, i, container.data, null, false, false);
                signatures.push(
                    describeSignature(
                        info,
                        null,
                        optional(() => library().CtxGetSignerInfo(verifyContext, i, container.data)),
                        cadesLevelOf(optional(() => library().GetSignType(i, container.data))),
                    ),
                );
            }

            if (internal) {
                content = {
                    name: container.name.replace(/\.p7s$/i, "") || "data.bin",
                    data: library().GetDataFromSignedData(container.data),
                };
            }
        }

        if (signatures.length === 0) {
            throw new Error(t("У файлі не знайдено підписів."));
        }

        return { format, container: container.name, packaging, kind, asic, signatures, content, changedAfterSigning, structureUnchecked };
    },

    /**
     * Releases the private key.
     * @returns {boolean} Always true.
     */
    reset() {
        releaseKey();
        return true;
    },
};

/** @type {Record<string, (params: any) => unknown>} The commands by name. */
const commands = handlers;

/**
 * Runs a command of the page and answers it.
 * @param {MessageEvent} event The message: `{ id, cmd, params }`.
 * @returns {Promise<void>} Resolves when answered.
 */
scope.onmessage = async (event) => {
    const { id, cmd, params } = event.data || {};
    relayBusy = false;
    try {
        // A command name comes from outside: never a member of Object.prototype.
        const handler = typeof cmd === "string" && Object.hasOwn(commands, cmd) ? commands[cmd] : undefined;
        if (!handler) {
            throw new Error(`Unknown command ${String(cmd)}`);
        }

        const result = /** @type {any} */ (await handler(params || {}));
        /** @type {Transferable[]} */
        const transfer = [];
        if (result && result.signature instanceof Uint8Array) {
            transfer.push(result.signature.buffer);
        }

        if (result && result.content && result.content.data instanceof Uint8Array) {
            transfer.push(result.content.data.buffer);
        }

        scope.postMessage({ id, result }, transfer);
    } catch (error) {
        scope.postMessage({ id, error: normalizeError(error) });
    }
};
