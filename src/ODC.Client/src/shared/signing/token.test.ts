import { createHash } from "node:crypto";
import { http, HttpResponse } from "msw";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { server } from "@/test/server";
import { SigningError } from "./client";
import {
    TokenSigningClient,
    TokenUnavailableError,
    type EndUserApi,
    type EndUserModule,
    type PreviousCheck,
    type TokenEnvironment,
} from "./token";

/** What the fake library answers and records. */
interface FakeState {
    info: { supported: boolean; loaded: boolean; isNativeLibraryNeedUpdate: boolean };
    initialized: boolean;
    initializeFailure: unknown;
    media: { typeIndex: number; devIndex: number; type: string; device: string; visibleName: string; password: string | null }[];
    readFailure: unknown;
    certificates: {
        infoEx: { publicKeyType: number; keyUsageType: number; certHashType?: number; certBeginTime?: string; certEndTime?: string };
    }[];
    signature: Uint8Array | string;
    hang: boolean;
    calls: [string, ...unknown[]][];
}

let state: FakeState;

/**
 * A fresh state: the web library is installed and answers, the key has a DSTU 4145 certificate with the Kupyna hash.
 * @returns The state.
 */
function freshState(): FakeState {
    return {
        info: { supported: true, loaded: true, isNativeLibraryNeedUpdate: false },
        initialized: false,
        initializeFailure: null,
        media: [
            {
                typeIndex: 2,
                devIndex: 0,
                type: "е.ключ ІІТ Алмаз-1К",
                device: "0001",
                visibleName: "0001(е.ключ ІІТ Алмаз-1К)",
                password: null,
            },
        ],
        readFailure: null,
        certificates: [
            { infoEx: { publicKeyType: 1, keyUsageType: 16 } },
            {
                infoEx: {
                    publicKeyType: 1,
                    keyUsageType: 3,
                    certHashType: 8,
                    certBeginTime: "2026-01-01T00:00:00Z",
                    certEndTime: "2028-01-01T00:00:00Z",
                },
            },
        ],
        signature: new Uint8Array([1, 2, 3]),
        hang: false,
        calls: [],
    };
}

/**
 * An answer of the fake library.
 * @param name The method.
 * @param args The arguments.
 * @param value The answer.
 * @returns The answer, or a promise that never settles when the state says so.
 */
function answer<T>(name: string, args: unknown[], value: () => T): Promise<T> {
    state.calls.push([name, ...args]);
    return state.hang ? new Promise<T>(() => undefined) : Promise.resolve().then(value);
}

/** A stand-in of the EndUser library in SW mode. */
class FakeEndUser implements EndUserApi {
    /**
     * Records the construction.
     * @param path The path (unused in SW mode).
     * @param type The library type.
     */
    constructor(path: string, type: number) {
        state.calls.push(["new", path, type]);
    }

    GetLibraryInfo = () => answer("GetLibraryInfo", [], () => state.info);
    IsInitialized = () => answer("IsInitialized", [], () => state.initialized);
    Initialize = (settings: object) =>
        answer("Initialize", [settings], () => {
            if (state.initializeFailure) {
                throw state.initializeFailure;
            }

            state.initialized = true;
        });
    GetKeyMedias = () => answer("GetKeyMedias", [], () => state.media);
    ReadPrivateKey = (media: object) =>
        answer("ReadPrivateKey", [media], () => {
            if (state.readFailure) {
                throw state.readFailure;
            }

            return { subjFullName: "Петренко Петро", subjCN: "Петренко П.", issuerCN: "ЦСК", serial: "AB", subjDRFOCode: "1234567899" };
        });
    GetOwnCertificates = () => answer("GetOwnCertificates", [], () => state.certificates);
    ResetPrivateKey = () => answer("ResetPrivateKey", [], () => undefined);
    SetRuntimeParameter = (name: string, value: number) => answer("SetRuntimeParameter", [name, value], () => undefined);
    SignDataEx = (...args: unknown[]) => answer("SignDataEx", args, () => state.signature);
    AppendSign = (...args: unknown[]) => answer("AppendSign", args, () => state.signature);
    PDFSignData = (...args: unknown[]) => answer("PDFSignData", args, () => state.signature);
    XAdESSignData = (...args: unknown[]) => answer("XAdESSignData", args, () => ({ name: "a.xml", val: state.signature }));
    ASiCSignData = (...args: unknown[]) => answer("ASiCSignData", args, () => ({ name: "a.asice", val: state.signature }));
    ASiCAppendSign = (...args: unknown[]) => answer("ASiCAppendSign", args, () => ({ name: "a.asice", val: state.signature }));
}

const fakeModule: EndUserModule = { EndUser: FakeEndUser };

let extension: boolean;
let checks: Parameters<PreviousCheck>[];

/** The fake page. */
const environment: TokenEnvironment = {
    extensionInstalled: () => extension,
    loadLibrary: () => Promise.resolve(fakeModule),
    trustList: () => Promise.resolve({ providers: [{ issuerCNs: ["ЦСК"] }], certificates: new Uint8Array([9]) }),
};

/**
 * A client on the fake page.
 * @returns The client.
 */
function client(): TokenSigningClient {
    return new TokenSigningClient(async (...args) => {
        checks.push(args);
        await Promise.resolve();
    }, environment);
}

/**
 * A client with the key of the first carrier read.
 * @returns The client.
 */
async function withKey(): Promise<TokenSigningClient> {
    const token = client();
    await token.devices();
    await token.readKey("2:0", "1234");
    state.calls = [];
    return token;
}

/**
 * A file.
 * @param name The name.
 * @param bytes Its bytes.
 * @returns The file.
 */
function file(name: string, ...bytes: number[]) {
    return { name, data: new Uint8Array(bytes).buffer };
}

/**
 * The calls of one method.
 * @param name The method.
 * @returns Their arguments.
 */
function callsOf(name: string): unknown[][] {
    return state.calls.filter(([method]) => method === name).map(([, ...args]) => args);
}

beforeEach(() => {
    state = freshState();
    extension = true;
    checks = [];
});

describe("TokenSigningClient: starting", () => {
    it("refuses without the extension and never runs the library (it would turn to the sign agent on localhost)", async () => {
        extension = false;
        const failure = await client()
            .start()
            .catch((error: unknown) => error);

        expect(failure).toBeInstanceOf(TokenUnavailableError);
        expect((failure as TokenUnavailableError).missing).toBe("extension");
        expect(state.calls).toEqual([]);
    });

    it.each([
        [{ supported: false, loaded: false, isNativeLibraryNeedUpdate: false }, "browser"],
        [{ supported: true, loaded: false, isNativeLibraryNeedUpdate: false }, "library"],
        [{ supported: true, loaded: false, isNativeLibraryNeedUpdate: true }, "update"],
    ] as const)("names what is missing on the computer (%o → %s)", async (info, missing) => {
        state.info = { ...info };

        const failure = await client()
            .start()
            .catch((error: unknown) => error);

        expect((failure as TokenUnavailableError).missing).toBe(missing);
        expect(callsOf("Initialize")).toEqual([]);
    });

    it("starts the library in SW mode with the server's trust list and the interface language, once", async () => {
        const token = client();
        await token.start();
        await token.start();

        expect(state.calls[0]).toEqual(["new", "", 2]);
        expect(callsOf("Initialize")).toEqual([
            [{ language: "uk", encoding: "utf-8", CAs: [{ issuerCNs: ["ЦСК"] }], CACertificates: new Uint8Array([9]) }],
        ]);
    });

    it("does not initialize a library already initialized on the page", async () => {
        state.initialized = true;
        await client().start();

        expect(callsOf("Initialize")).toEqual([]);
    });

    it.each([
        [4097, "library"],
        [4098, "update"],
    ] as const)("turns a failed connection to the computer (%i) into what is missing", async (code, missing) => {
        state.initializeFailure = { code, message: "native" };

        const failure = await client()
            .start()
            .catch((error: unknown) => error);

        expect((failure as TokenUnavailableError).missing).toBe(missing);
    });

    it("starts again after a failure", async () => {
        extension = false;
        const token = client();
        await expect(token.start()).rejects.toThrow(TokenUnavailableError);

        extension = true;
        await token.start();
        expect(callsOf("GetLibraryInfo")).toHaveLength(1);
    });

    it("reports another failure of the library with its own message", async () => {
        state.initializeFailure = { code: 3, message: "Помилка завантаження бібліотеки" };

        await expect(client().start()).rejects.toThrow("Помилка завантаження бібліотеки");
    });

    it("gives up when the computer does not answer", async () => {
        vi.useFakeTimers();
        try {
            state.hang = true;
            const failure = client()
                .start()
                .catch((error: unknown) => error);
            await vi.advanceTimersByTimeAsync(180_000);

            expect(await failure).toBeInstanceOf(SigningError);
            expect(String(await failure)).toContain("не відповідає");
        } finally {
            vi.useRealTimers();
        }
    });
});

describe("TokenSigningClient: the key", () => {
    it("lists the carriers and reads the key with the PIN of the chosen one", async () => {
        const token = client();
        const devices = await token.devices();
        expect(devices).toEqual([{ id: "2:0", type: "е.ключ ІІТ Алмаз-1К", device: "0001" }]);

        const owner = await token.readKey("2:0", "1234");

        expect(callsOf("ReadPrivateKey")).toEqual([[expect.objectContaining({ typeIndex: 2, devIndex: 0, password: "1234" })]]);
        expect(state.media[0]?.password).toBeNull();
        expect(owner).toEqual({
            fullName: "Петренко Петро",
            commonName: "Петренко П.",
            organization: null,
            title: null,
            drfo: "1234567899",
            edrpou: null,
            issuer: "ЦСК",
            serial: "AB",
            validFrom: "2026-01-01T00:00:00.000Z",
            validTo: "2028-01-01T00:00:00.000Z",
            country: null,
            // Every certificate of the key, as Дія lists them: key agreement and the signing one (DS + NR).
            certificates: [
                {
                    usage: 16,
                    keyType: "DSTU4145",
                    serial: "",
                    issuer: "",
                    validFrom: null,
                    validTo: null,
                    data: expect.any(Uint8Array) as unknown,
                },
                {
                    usage: 3,
                    keyType: "DSTU4145",
                    serial: "",
                    issuer: "",
                    validFrom: "2026-01-01T00:00:00.000Z",
                    validTo: "2028-01-01T00:00:00.000Z",
                    data: expect.any(Uint8Array) as unknown,
                },
            ],
        });
    });

    it("refuses a carrier it did not list", async () => {
        const token = client();
        await token.devices();

        await expect(token.readKey("9:9", "1234")).rejects.toThrow("Носій ключа не знайдено");
    });

    it.each([
        [24, "Неправильний PIN-код"],
        [18, "перевірте PIN-код"],
        [5, "Немає зв'язку з сервером надавача"],
    ])("explains the library's error %i", async (code, text) => {
        state.readFailure = { code, message: "library" };
        const token = client();
        await token.devices();

        const failure = await token.readKey("2:0", "0000").catch((error: unknown) => error);

        expect(failure).toBeInstanceOf(SigningError);
        expect((failure as SigningError).code).toBe(code);
        expect((failure as SigningError).message).toContain(text);
    });

    it("releases a key without a signing certificate", async () => {
        state.certificates = [{ infoEx: { publicKeyType: 1, keyUsageType: 16 } }];
        const token = client();
        await token.devices();

        await expect(token.readKey("2:0", "1234")).rejects.toThrow("Не вдалося знайти сертифікат ключа");
        expect(callsOf("ResetPrivateKey")).toHaveLength(1);
    });

    it("releases the key and signs nothing after that", async () => {
        const token = await withKey();
        await token.resetKey();

        expect(callsOf("ResetPrivateKey")).toHaveLength(1);
        await expect(token.sign("CAdES", "Detached", "BES", "DSTU7564", [file("a.txt", 1)], null)).rejects.toThrow(
            "Спочатку зчитайте ключ.",
        );
    });

    it("releases the key when it is disposed", async () => {
        const token = await withKey();
        token.dispose();

        await vi.waitFor(() => expect(callsOf("ResetPrivateKey")).toHaveLength(1));
    });
});

describe("TokenSigningClient: signing", () => {
    it("signs a detached CAdES with the level and the chosen algorithm of a DSTU key", async () => {
        const token = await withKey();
        const result = await token.sign("CAdES", "Detached", "XL-CSK", "DSTU7564", [file("a.txt", 7)], null);

        expect(callsOf("SetRuntimeParameter")).toEqual([["SignType", 144]]);
        expect(callsOf("SignDataEx")).toEqual([[4, new Uint8Array([7]), true, true, false]]);
        expect(result.signature).toEqual(new Uint8Array([1, 2, 3]));
        expect(Number.isNaN(Date.parse(result.signedAt))).toBe(false);
        expect(checks).toEqual([]);
    });

    it("signs with GOST 34.311 when the signer chose it, and an enveloped CAdES holds the data", async () => {
        const token = await withKey();
        await token.sign("CAdES", "Enveloped", "BES", "GOST34311", [file("a.txt", 7)], null);

        expect(callsOf("SignDataEx")).toEqual([[1, new Uint8Array([7]), false, true, false]]);
    });

    it("keeps the algorithm of an RSA or ECDSA key whatever was chosen", async () => {
        state.certificates = [{ infoEx: { publicKeyType: 4, keyUsageType: 1 } }];
        const token = await withKey();
        await token.sign("CAdES", "Detached", "BES", "GOST34311", [file("a.txt", 7)], null);
        expect(callsOf("SignDataEx")[0]?.[0]).toBe(3);

        state.certificates = [{ infoEx: { publicKeyType: 2, keyUsageType: 1 } }];
        const rsa = await withKey();
        await rsa.sign("CAdES", "Detached", "BES", "GOST34311", [file("a.txt", 7)], null);
        expect(callsOf("SignDataEx")[0]?.[0]).toBe(2);
    });

    it("checks the signed version first and appends to it", async () => {
        const token = await withKey();
        const previous = new Uint8Array([5, 5]).buffer;
        await token.sign("CAdES", "Detached", "T", "DSTU7564", [file("a.txt", 7)], { data: previous, signatures: 1 });

        expect(checks).toEqual([["CAdES", new Uint8Array([5, 5]).buffer, new Uint8Array([7]).buffer, 1]]);
        expect(callsOf("AppendSign")).toEqual([[4, new Uint8Array([7]), new Uint8Array([5, 5]), true, false]]);
        expect(previous.byteLength).toBe(2);
    });

    it("appends to an enveloped CAdES without the data", async () => {
        const token = await withKey();
        await token.sign("CAdES", "Enveloped", "BES", "DSTU7564", [file("a.txt", 7)], { data: new Uint8Array([5]).buffer, signatures: 1 });

        expect(callsOf("AppendSign")).toEqual([[4, null, new Uint8Array([5]), true, false]]);
    });

    it("stops when the signed version fails its check", async () => {
        const token = new TokenSigningClient(
            () => Promise.reject(new SigningError(-1, "Остання підписана версія містить інший документ.")),
            environment,
        );
        await token.devices();
        await token.readKey("2:0", "1234");

        await expect(
            token.sign("PAdES", "Detached", "B-T", "DSTU7564", [file("a.pdf", 7)], { data: new Uint8Array([5]).buffer, signatures: 1 }),
        ).rejects.toThrow("інший документ");
        expect(callsOf("PDFSignData")).toEqual([]);
    });

    it("signs the signed PDF again for PAdES and the document itself the first time", async () => {
        const token = await withKey();
        await token.sign("PAdES", "Detached", "B-LT", "DSTU7564", [file("a.pdf", 7)], null);
        await token.sign("PAdES", "Detached", "B-LTA", "DSTU7564", [file("a.pdf", 7)], { data: new Uint8Array([8]).buffer, signatures: 1 });

        expect(callsOf("PDFSignData")).toEqual([
            [4, new Uint8Array([7]), 16, false],
            [4, new Uint8Array([8]), 32, false],
        ]);
    });

    it("signs XAdES detached or enveloped and never appends to it", async () => {
        const token = await withKey();
        await token.sign("XAdES", "Detached", "B-B", "DSTU7564", [file("a.txt", 7)], { data: new Uint8Array([8]).buffer, signatures: 1 });
        await token.sign("XAdES", "Enveloped", "B-T", "DSTU7564", [file("a.xml", 7)], null);

        expect(checks).toEqual([]);
        expect(callsOf("XAdESSignData")).toEqual([
            [4, 1, 1, [{ name: "a.txt", val: new Uint8Array([7]) }], false],
            [4, 3, 4, [{ name: "a.xml", val: new Uint8Array([7]) }], false],
        ]);
    });

    it("makes ASiC-E of every file with XAdES inside for a baseline level and CAdES for a CAdES level", async () => {
        const token = await withKey();
        await token.sign("AsicE", "Detached", "B-LT", "DSTU7564", [file("a.txt", 1), file("b.txt", 2)], null);
        await token.sign("AsicE", "Detached", "XL", "DSTU7564", [file("a.txt", 1)], null);

        expect(callsOf("ASiCSignData")).toEqual([
            [
                4,
                2,
                2,
                16,
                [
                    { name: "a.txt", val: new Uint8Array([1]) },
                    { name: "b.txt", val: new Uint8Array([2]) },
                ],
                false,
            ],
            [4, 2, 1, 16, [{ name: "a.txt", val: new Uint8Array([1]) }], false],
        ]);
        expect(callsOf("SetRuntimeParameter")).toEqual([["SignType", 16]]);
    });

    it("makes ASiC-S of the first file and appends to an ASiC-E", async () => {
        const token = await withKey();
        await token.sign("AsicS", "Detached", "B-B", "DSTU7564", [file("a.txt", 1), file("b.txt", 2)], null);
        await token.sign("AsicE", "Detached", "B-T", "DSTU7564", [file("a.txt", 1)], { data: new Uint8Array([6]).buffer, signatures: 2 });

        expect(callsOf("ASiCSignData")).toEqual([[4, 1, 2, 1, [{ name: "a.txt", val: new Uint8Array([1]) }], false]]);
        expect(callsOf("ASiCAppendSign")).toEqual([[4, 4, null, new Uint8Array([6]), false]]);
        expect(checks.map(([format, , , signatures]) => [format, signatures])).toEqual([["AsicE", 2]]);
    });

    it("decodes a signature the library returned as base64", async () => {
        state.signature = btoa(String.fromCharCode(4, 5, 6));
        const token = await withKey();

        const result = await token.sign("CAdES", "Detached", "BES", "DSTU7564", [file("a.txt", 7)], null);

        expect(result.signature).toEqual(new Uint8Array([4, 5, 6]));
    });

    it("refuses a level of another format, an unknown format and no file", async () => {
        const token = await withKey();

        await expect(token.sign("PAdES", "Detached", "XL", "DSTU7564", [file("a.pdf", 7)], null)).rejects.toThrow(
            "Невідомий рівень підпису XL для формату PAdES.",
        );
        await expect(token.sign("Other" as never, "Detached", "BES", "DSTU7564", [file("a.txt", 7)], null)).rejects.toThrow(
            "Невідомий формат підпису.",
        );
        await expect(token.sign("CAdES", "Detached", "BES", "DSTU7564", [], null)).rejects.toThrow("Не передано жодного файлу.");
    });

    it("refuses to sign when the key was released during the check of the signed version", async () => {
        const holder: { token?: TokenSigningClient } = {};
        const token = new TokenSigningClient(async () => {
            await holder.token?.resetKey();
        }, environment);
        holder.token = token;
        await token.devices();
        await token.readKey("2:0", "1234");

        await expect(
            token.sign("CAdES", "Detached", "BES", "DSTU7564", [file("a.txt", 7)], { data: new Uint8Array([5]).buffer, signatures: 1 }),
        ).rejects.toThrow("Спочатку зчитайте ключ.");
    });
});

describe("TokenSigningClient on the page", () => {
    /** The extension's marker. */
    let marker: HTMLElement;

    beforeEach(() => {
        marker = document.createElement("object");
        marker.className = "chrome-extension://jffafkigfgmjafhpkoibhfefeaebmccg/";
        document.body.append(marker);
    });

    afterEach(() => {
        marker.remove();
        delete (globalThis as { EUSignEndUser?: unknown }).EUSignEndUser;
        vi.restoreAllMocks();
    });

    /**
     * Stands in for the browser running the script the client adds (happy-dom loads no scripts).
     * @param outcome "load" with the library defined, "empty" loaded without it, or "error" (the integrity did not match).
     * @returns The scripts added.
     */
    function runScripts(outcome: "load" | "empty" | "error"): HTMLScriptElement[] {
        const added: HTMLScriptElement[] = [];
        vi.spyOn(document.head, "append").mockImplementation((...nodes) => {
            const script = nodes[0] as HTMLScriptElement;
            added.push(script);
            if (outcome === "load") {
                (globalThis as { EUSignEndUser?: unknown }).EUSignEndUser = fakeModule;
            }

            queueMicrotask(() => script.dispatchEvent(new Event(outcome === "error" ? "error" : "load")));
        });
        return added;
    }

    it("refuses a library whose bytes are not the pinned ones, and one that defines nothing", async () => {
        runScripts("error");
        await expect(new TokenSigningClient(() => Promise.resolve()).start()).rejects.toThrow(
            "Файл бібліотеки підпису euscp.enduser.js не збігається з перевіреною версією.",
        );

        vi.restoreAllMocks();
        runScripts("empty");
        await expect(new TokenSigningClient(() => Promise.resolve()).start()).rejects.toThrow("Не вдалося завантажити бібліотеку підпису.");
    });

    /**
     * Answers the trust list as the server does: each file tagged with the SHA-256 of its content.
     * @param certificatesTag The tag of the CA certificates (their own digest unless a test gives another).
     */
    function serveTrustList(certificatesTag?: string): void {
        const providers = new TextEncoder().encode(JSON.stringify([{ issuerCNs: ["ЦСК"] }]));
        const certificates = new Uint8Array([7]);
        /**
         * The entity tag the server gives bytes.
         * @param bytes The bytes.
         * @returns The tag.
         */
        // As the server answers (TrustListEndpoints): without it happy-dom would serve the previous test's copy.
        const revalidate = "private, no-cache";
        const tag = (bytes: Uint8Array) => `"${createHash("sha256").update(bytes).digest("hex")}"`;
        server.use(
            http.get(
                "*/api/v1/eusign/providers",
                () =>
                    new HttpResponse(providers, {
                        headers: { ETag: tag(providers), "Content-Type": "application/json", "Cache-Control": revalidate },
                    }),
            ),
            http.get(
                "*/api/v1/eusign/certificates",
                () =>
                    new HttpResponse(certificates, {
                        headers: { ETag: certificatesTag ?? tag(certificates), "Cache-Control": revalidate },
                    }),
            ),
        );
    }

    it("reads the extension's marker, runs the pinned library and starts it with the server's trust list", async () => {
        vi.restoreAllMocks();
        const scripts = runScripts("load");
        serveTrustList();

        await new TokenSigningClient(() => Promise.resolve()).start();

        expect(scripts.map((script) => script.getAttribute("src"))).toEqual(["/lib/eusign/web/euscp.enduser.js"]);
        expect(scripts[0]?.integrity).toMatch(/^sha256-[A-Za-z0-9+/]+=*$/);
        expect(callsOf("Initialize")).toEqual([
            [expect.objectContaining({ CAs: [{ issuerCNs: ["ЦСК"] }], CACertificates: new Uint8Array([7]) })],
        ]);
    });

    it("never starts the library with a trust list other than the one the server approved (review R6-V02)", async () => {
        vi.restoreAllMocks();
        runScripts("load");
        serveTrustList(`"${"0".repeat(64)}"`);

        await expect(new TokenSigningClient(() => Promise.resolve()).start()).rejects.toThrow(
            "Файл списку довіри CACertificates.p7b не збігається з тим, що схвалив сервер.",
        );
        expect(callsOf("Initialize")).toEqual([]);
    });

    it("drops a reply of the extension that another window posted", () => {
        const heard = vi.fn();
        window.addEventListener("message", heard);
        try {
            window.dispatchEvent(new MessageEvent("message", { data: { callback_id: 1, sender: "x" }, source: null }));
            window.dispatchEvent(new MessageEvent("message", { data: { callback_id: 2, sender: "x" }, source: window }));
            window.dispatchEvent(new MessageEvent("message", { data: "other", source: null }));
        } finally {
            window.removeEventListener("message", heard);
        }

        expect(heard.mock.calls.map(([event]) => (event as MessageEvent).data as unknown)).toEqual([
            { callback_id: 2, sender: "x" },
            "other",
        ]);
    });
});
