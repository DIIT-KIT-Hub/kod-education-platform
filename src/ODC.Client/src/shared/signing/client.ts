import { i18n, type MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { antiforgeryTokenNow } from "@/shared/api/client";
import type { SignatureFormat, SignaturePackaging } from "@/shared/api/schema";
import { trustListUrls } from "./trustList";

/**
 * The type of a certificate's public key: the national DSTU 4145, RSA or ECDSA.
 */
export type KeyType = "DSTU4145" | "RSA" | "ECDSA";

/**
 * What the key of a certificate is for (the library's EU_KEY_USAGE_ bits): a signature, non-repudiation, key agreement.
 */
export const keyUsage = { digitalSignature: 0x01, nonRepudiation: 0x02, keyAgreement: 0x10 } as const;

/**
 * A certificate of a key read in the browser, as the signing window lists it (and offers it for download).
 */
export interface KeyCertificate {
    /** What the key is for: the {@link keyUsage} bits. */
    readonly usage: number;
    /** The type of the public key, or null when the library does not name it. */
    readonly keyType: KeyType | null;
    readonly serial: string;
    /** The qualified trust service provider that issued it. */
    readonly issuer: string;
    readonly validFrom: string | null;
    readonly validTo: string | null;
    /** The certificate itself (DER). */
    readonly data: Uint8Array<ArrayBuffer>;
}

/**
 * The owner of a key or of a verified signature, from the certificate.
 */
export interface KeyOwner {
    /** The country of the subject (ISO code, e.g. UA), when the certificate names it. */
    readonly country?: string | null;
    readonly fullName: string;
    readonly commonName: string;
    readonly organization: string | null;
    readonly title: string | null;
    /** The taxpayer number. */
    readonly drfo: string | null;
    readonly edrpou: string | null;
    /** The qualified trust service provider. */
    readonly issuer: string;
    readonly serial: string;
    readonly validFrom: string | null;
    readonly validTo: string | null;
    /** Every certificate of a key read in the browser (absent for the signer of a verified signature). */
    readonly certificates?: readonly KeyCertificate[];
}

/**
 * Signature formats of the library, named as the server names them.
 */
export type SignFormat = SignatureFormat;

/**
 * Packagings of CAdES and XAdES, named as the server names them.
 */
export type SignPackaging = SignaturePackaging;

/**
 * Signature levels: those of CAdES (also inside ASiC: X Long with the full CA data, X Long, C, T, BES) and the ETSI
 * baseline levels of XAdES (also inside ASiC) and PAdES.
 */
export type SignLevel = "XL-CSK" | "XL" | "C" | "T" | "BES" | "B-LTA" | "B-LT" | "B-T" | "B-B";

/**
 * Signing algorithms of a DSTU 4145 key: with the DSTU 7564 (Kupyna) or the GOST 34.311 hash. ECDSA and RSA keys
 * ignore the choice.
 */
export type SignAlgorithm = "DSTU7564" | "GOST34311";

/**
 * A file to sign or verify.
 */
export interface SignFile {
    readonly name: string;
    readonly data: ArrayBuffer;
}

/**
 * A signature made by the worker.
 */
export interface SignResult {
    readonly signature: Uint8Array<ArrayBuffer>;
    readonly signedAt: string;
}

/**
 * A verified signature.
 */
export interface VerifiedSignature {
    readonly signer: KeyOwner;
    /** The signature time-stamp, else the signing time, else the time claimed by the document. */
    readonly time: string | null;
    readonly isTimeStamp: boolean;
    /** Whether the time is that of the signature's qualified time-stamp (else the signing-time attribute or a claim). */
    readonly isSignatureTimeStamp?: boolean;
    readonly isClaimed: boolean;
    /** The level the library read («XL-CSK», «T», «B-LT»…), when it told it. */
    readonly level?: string | null;
    /** The signer's key type (the signature algorithm). */
    readonly keyType?: KeyType | null;
    /** Whether the signer's certificate is qualified. */
    readonly qualified?: boolean | null;
    /** Whether the signer's key is on a qualified signature creation device. */
    readonly qscd?: boolean | null;
    /** Whether it is an electronic seal rather than a person's signature. */
    readonly stamp?: boolean;
}

/**
 * The result of a verification.
 */
export interface VerifyResult {
    readonly format: string;
    readonly container: string;
    /** CAdES and XAdES: whether the data is in the signature file (enveloped) or beside it (detached). */
    readonly packaging?: SignPackaging | null;
    /** ASiC: the kind of signature inside. */
    readonly kind?: "CAdES" | "XAdES" | null;
    /** ASiC: simple (one file, ASiC-S) or extended (ASiC-E). */
    readonly asic?: "S" | "E" | null;
    readonly signatures: readonly VerifiedSignature[];
    /** The signed data of an enveloped signature. */
    readonly content: { readonly name: string; readonly data: Uint8Array<ArrayBuffer> } | null;
    /** A PDF with bytes after its newest signature: what was added later is not signed. */
    readonly changedAfterSigning?: boolean;
    /**
     * A PDF whose structure the browser could not read through its cross-reference (encrypted, broken, or beyond the
     * reader's limits): the library checked the signatures, but nothing tells whether the file was changed after the
     * newest one, so the page warns instead of calling the signatures valid.
     */
    readonly structureUnchecked?: boolean;
}

/**
 * The library and the trust list: the IIT library is served by the server (compressed static assets), the providers
 * and CA certificates come from the server's trust list, and the library talks to the providers only through the
 * same-origin relay.
 */
const libraryScripts = ["/lib/eusign/euscpt.js", "/lib/eusign/euscpm.js", "/lib/eusign/euscp.ex.js"];

/**
 * Where the library gets what the server gives it. A person without an account signs through addresses of their own visit.
 */
export interface SigningSources {
    /** The relay to the providers. */
    readonly proxy: string;
    /** The list of the providers. */
    readonly providers: string;
    /** The certificates of the trust list. */
    readonly certificates: string;
    /** The antiforgery token the relay asks for, as it is when the library starts. */
    readonly antiforgery: () => string;
}

/** The addresses of everybody who is signed in. */
const memberSources: SigningSources = {
    proxy: "/api/v1/eusign/proxy",
    providers: trustListUrls.providers,
    certificates: trustListUrls.certificates,
    antiforgery: antiforgeryTokenNow,
};

/** The addresses of the page where anybody signs a file of their own without an account. */
export const visitorSources: SigningSources = {
    proxy: "/api/v1/public-signing/eusign/proxy",
    providers: "/api/v1/public-signing/eusign/providers",
    certificates: "/api/v1/public-signing/eusign/certificates",
    antiforgery: antiforgeryTokenNow,
};

/**
 * The worker's own messages (it has no translations, so it reports Ukrainian texts and the page translates them).
 * Messages of the library itself already follow the language passed to `init`.
 */
const workerMessages: Record<string, MessageDescriptor> = {
    "Бібліотека підпису не працює. Перезавантажте сторінку.": msg`Бібліотека підпису не працює. Перезавантажте сторінку.`,
    "Не вдалося завантажити {0} ({1}).": msg`Не вдалося завантажити {0} ({1}).`,
    "Не вдалося знайти сертифікат ключа. Оберіть надавача вручну або додайте файли сертифікатів.": msg`Не вдалося знайти сертифікат ключа. Оберіть надавача вручну або додайте файли сертифікатів.`,
    "Не вдалося отримати позначку часу. Спробуйте пізніше. Для власних файлів можна також обрати формат без неї: CAdES-BES, XAdES-B-B чи PAdES-B-B.": msg`Не вдалося отримати позначку часу. Спробуйте пізніше. Для власних файлів можна також обрати формат без неї: CAdES-BES, XAdES-B-B чи PAdES-B-B.`,
    "Не вдалося перевірити статус сертифіката (OCSP). Спробуйте пізніше.": msg`Не вдалося перевірити статус сертифіката (OCSP). Спробуйте пізніше.`,
    "Не вдалося прочитати будову останньої підписаної версії PDF, тож не можна перевірити, що в ній нічого не змінено після підписів. Підписання зупинено.": msg`Не вдалося прочитати будову останньої підписаної версії PDF, тож не можна перевірити, що в ній нічого не змінено після підписів. Підписання зупинено.`,
    "Не обрано жодного файлу.": msg`Не обрано жодного файлу.`,
    "Бібліотека підпису повідомила про невідому помилку. Спробуйте ще раз; якщо вона повториться, створіть звернення до підтримки.": msg`Бібліотека підпису повідомила про невідому помилку. Спробуйте ще раз; якщо вона повториться, створіть звернення до підтримки.`,
    "Невідомий формат підпису.": msg`Невідомий формат підпису.`,
    "Невідомий рівень підпису {0} для формату {1}.": msg`Невідомий рівень підпису {0} для формату {1}.`,
    "Немає зв'язку з сервером надавача. Перевірте з'єднання та спробуйте ще раз.": msg`Немає зв'язку з сервером надавача. Перевірте з'єднання та спробуйте ще раз.`,
    "Неправильний пароль або пошкоджений файл ключа.": msg`Неправильний пароль або пошкоджений файл ключа.`,
    "Остання підписана версія документа не збігається з даними кабінету. Оновіть сторінку й спробуйте ще раз.": msg`Остання підписана версія документа не збігається з даними кабінету. Оновіть сторінку й спробуйте ще раз.`,
    "Остання підписана версія містить інший документ. Підписання зупинено.": msg`Остання підписана версія містить інший документ. Підписання зупинено.`,
    "Надавач відповів, що сертифікат ключа недійсний (OCSP).": msg`Надавач відповів, що сертифікат ключа недійсний (OCSP).`,
    "Сертифікат ключа скасовано (у списку відкликаних).": msg`Сертифікат ключа скасовано (у списку відкликаних).`,
    "Сервер зараз обробляє багато запитів підпису. Спробуйте ще раз за хвилину.": msg`Сервер зараз обробляє багато запитів підпису. Спробуйте ще раз за хвилину.`,
    "Спершу зчитайте ключ.": msg`Спершу зчитайте ключ.`,
    "Цим ключем документ уже підписано: другий підпис тим самим ключем до цього файлу додати не можна.": msg`Цим ключем документ уже підписано: другий підпис тим самим ключем до цього файлу додати не можна.`,
    "Строк дії сертифіката ключа закінчився або ще не настав.": msg`Строк дії сертифіката ключа закінчився або ще не настав.`,
    "У файлі не знайдено підписів.": msg`У файлі не знайдено підписів.`,
    "У цьому PDF немає підписів. Якщо файл завантажено з картки документа, візьміть підписаний PDF у розділі «Підписи», а не оригінал документа.": msg`У цьому PDF немає підписів. Якщо файл завантажено з картки документа, візьміть підписаний PDF у розділі «Підписи», а не оригінал документа.`,
    "Файл бібліотеки підпису {0} не збігається з перевіреною версією. Підписання неможливе: повідомте адміністратора.": msg`Файл бібліотеки підпису {0} не збігається з перевіреною версією. Підписання неможливе: повідомте адміністратора.`,
    "Файл Довірчого списку {0} не збігається з тим, що схвалив сервер. Підписання неможливе: оновіть сторінку або повідомте адміністратора.": msg`Файл Довірчого списку {0} не збігається з тим, що схвалив сервер. Підписання неможливе: оновіть сторінку або повідомте адміністратора.`,
    "Це зовнішній підпис: додайте також файл, який було підписано.": msg`Це зовнішній підпис: додайте також файл, який було підписано.`,
};

/**
 * Translates a worker message; library messages and unknown texts are shown as they are.
 * @param message The message.
 * @param args The values of its `{0}`… placeholders.
 * @returns The text in the interface language.
 */
function translate(message: string, args: readonly (string | number)[]): string {
    // A library message such as "constructor" must not pick a member of Object.prototype.
    const descriptor = Object.hasOwn(workerMessages, message) ? workerMessages[message] : undefined;
    const values = Object.fromEntries(args.map((value, index) => [String(index), value]));
    return descriptor ? i18n._({ ...descriptor, values }) : message;
}

/**
 * An error reported by the signing library or the worker.
 */
export class SigningError extends Error {
    /**
     * Creates an error.
     * @param code The library error code (-1 for errors of the page).
     * @param message The message for the user.
     */
    constructor(
        readonly code: number,
        message: string,
    ) {
        super(message);
        this.name = "SigningError";
    }
}

/**
 * A call that ended because its panel was left ({@link SigningClient.dispose}): nothing failed, so nobody is told.
 */
export class SigningCancelledError extends SigningError {
    /**
     * Creates the error.
     */
    constructor() {
        super(-1, i18n._(msg`Скасовано.`));
        this.name = "SigningCancelledError";
    }
}

/**
 * A reply of the worker.
 */
interface WorkerReply {
    readonly id: number;
    readonly result?: unknown;
    readonly error?: { readonly code: number; readonly message: string; readonly args?: readonly (string | number)[] };
}

/**
 * A promise-based client of the signing Web Worker. The worker hosts the official IIT EUSignCP-JS library; the key file
 * and its password are transferred to it and never leave the browser. One client per signing panel: {@link dispose}
 * terminates the worker and wipes every key it held.
 */
export class SigningClient {
    private worker: Worker | null = null;
    private nextId = 1;
    private readonly pending = new Map<number, { resolve: (value: unknown) => void; reject: (error: Error) => void }>();
    private ready: Promise<{ providers: string[] }> | null = null;

    /**
     * Creates a client; the worker starts with {@link init}.
     * @param sources Where the library gets what the server gives it.
     */
    constructor(private readonly sources: SigningSources = memberSources) {}

    /**
     * Starts the worker and loads the library (about 3 MB compressed, once per worker).
     * @returns The names of the qualified trust service providers.
     */
    init(): Promise<{ providers: string[] }> {
        if (!this.ready) {
            this.worker = new Worker(new URL("./eusign.worker.js", import.meta.url), { name: "eusign" });
            this.worker.onmessage = (event: MessageEvent<WorkerReply>) => this.receive(event.data);
            this.worker.onerror = (event) => {
                event.preventDefault();
                // A script that could not be fetched raises a plain event without a message: mostly a page opened before
                // the cabinet was updated (a new build renames the worker's file), so a reload is what helps.
                const notFetched = !("message" in event) || !event.message;
                this.failAll(
                    new SigningError(
                        -1,
                        notFetched
                            ? i18n._(msg`Не вдалося завантажити модуль підпису: кабінет міг оновитися. Перезавантажте сторінку.`)
                            : i18n._(msg`Не вдалося завантажити бібліотеку підпису.`),
                    ),
                );
            };
            const absolute = (path: string) => new URL(path, window.location.origin).href;
            this.ready = this.call<{ providers: string[] }>("init", {
                scripts: libraryScripts.map(absolute),
                proxy: absolute(this.sources.proxy),
                casUrl: absolute(this.sources.providers),
                certificatesUrl: absolute(this.sources.certificates),
                language: i18n.locale === "en" ? "en" : "uk",
                antiforgery: this.sources.antiforgery(),
            });
            // A failed start leaves no half-ready worker behind: the next attempt begins with a fresh one.
            const worker = this.worker;
            this.ready.catch(() => {
                if (this.worker === worker) {
                    worker.terminate();
                    this.worker = null;
                    this.ready = null;
                }
            });
        }

        return this.ready;
    }

    /**
     * Reads a file key inside the worker. The buffers are transferred: the page loses access to them.
     * @param fileName The key file name.
     * @param key The key container.
     * @param password The password.
     * @param provider The index of the provider, or -1 to detect it.
     * @param certificates Optional certificate files.
     * @returns The key owner.
     */
    readKey(fileName: string, key: ArrayBuffer, password: string, provider: number, certificates: ArrayBuffer[]): Promise<KeyOwner> {
        return this.call("readKey", { fileName, key, password, provider, certificates }, [key, ...certificates]);
    }

    /**
     * Signs files with the key read before.
     * @param format The format.
     * @param packaging The packaging.
     * @param level The level (for ASiC it decides the signature inside: CAdES or XAdES).
     * @param algorithm The signing algorithm of a DSTU 4145 key (ECDSA and RSA keys sign with their own).
     * @param files The files.
     * @param previous The signed version to add the signature to (a document already signed in a cumulative format)
     * and the number of signatures it must hold.
     * @param international Whether only an ECDSA or RSA certificate of the key may sign (recipients in the EU).
     * @returns The signature.
     */
    sign(
        format: SignFormat,
        packaging: SignPackaging,
        level: SignLevel,
        algorithm: SignAlgorithm,
        files: readonly SignFile[],
        previous: { readonly data: ArrayBuffer; readonly signatures: number } | null,
        international = false,
    ): Promise<SignResult> {
        return this.call("sign", { format, packaging, level, algorithm, files, previous, international });
    }

    /**
     * Verifies a signature container.
     * @param files The container and, for a detached signature, the signed file.
     * @returns The verification result.
     */
    verify(files: SignFile[]): Promise<VerifyResult> {
        return this.call(
            "verify",
            { files },
            files.map((file) => file.data),
        );
    }

    /**
     * Releases the private key in the worker.
     * @returns Resolves when released.
     */
    async resetKey(): Promise<void> {
        if (this.worker) {
            await this.call("reset", {});
        }
    }

    /**
     * Terminates the worker and wipes every key it held. The calls still waiting end with {@link SigningCancelledError}.
     */
    dispose(): void {
        this.worker?.terminate();
        this.worker = null;
        this.ready = null;
        this.failAll(new SigningCancelledError());
    }

    /**
     * Sends a command to the worker.
     * @param command The command.
     * @param params The parameters.
     * @param transfer The buffers to transfer.
     * @returns The result.
     */
    private call<T>(command: string, params: object, transfer: Transferable[] = []): Promise<T> {
        const worker = this.worker;
        if (!worker) {
            return Promise.reject(new SigningError(-1, i18n._(msg`Бібліотека підпису не працює. Перезавантажте сторінку.`)));
        }

        const id = this.nextId++;
        return new Promise<T>((resolve, reject) => {
            this.pending.set(id, { resolve: resolve as (value: unknown) => void, reject });
            worker.postMessage({ id, cmd: command, params }, transfer);
        });
    }

    /**
     * Settles the call a reply belongs to.
     * @param reply The reply.
     */
    private receive(reply: WorkerReply): void {
        const pending = this.pending.get(reply.id);
        if (!pending) {
            return;
        }

        this.pending.delete(reply.id);
        if (reply.error) {
            pending.reject(new SigningError(reply.error.code, translate(reply.error.message, reply.error.args ?? [])));
        } else {
            pending.resolve(reply.result);
        }
    }

    /**
     * Rejects every pending call.
     * @param error The error.
     */
    private failAll(error: Error): void {
        this.pending.forEach((pending) => pending.reject(error));
        this.pending.clear();
    }
}
