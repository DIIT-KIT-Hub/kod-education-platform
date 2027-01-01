import { afterAll, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";

// The worker itself runs here, in the test's own scope, with a stand-in for the IIT library: its scripts are not loaded
// (their check has tests of its own, libraryIntegrity.test.ts) and no trust list is fetched (trustList.test.ts).
vi.mock("./libraryIntegrity", async (importOriginal) => ({
    ...(await importOriginal<typeof import("./libraryIntegrity")>()),
    importVerified: vi.fn(() => {
        // What the library's core does once it runs (euscpm.js, postRun).
        (self as unknown as { EUSignCPModuleLoaded?: () => void }).EUSignCPModuleLoaded?.();
        return Promise.resolve();
    }),
}));

vi.mock("./trustList", async (importOriginal) => ({
    ...(await importOriginal<typeof import("./trustList")>()),
    readTrustList: vi.fn(() => Promise.resolve({ providers: [], certificates: new Uint8Array() })),
}));

/** What the worker answers a command with. */
interface WorkerAnswer {
    /** The number of the command. */
    readonly id: number;
    /** The result of a command that succeeded. */
    readonly result?: unknown;
    /** The error of one that failed. */
    readonly error?: { readonly code: number; readonly message: string };
}

/** The worker's scope as the test uses it: the page's messages come in, the answers go out. */
interface TestScope {
    /** The worker's handler of a command. */
    onmessage: ((event: MessageEvent) => Promise<void>) | null;
    /** Takes an answer. */
    postMessage: (message: WorkerAnswer) => void;
    /** The factory of the library, which its scripts define. */
    EUSignCP?: () => unknown;
}

/** The scope the worker reads as `self`. */
const scope = self as unknown as TestScope;

/** What the scope held before the test. */
const before = { postMessage: scope.postMessage };

/** The relay the library is told to ask. */
const relay = "https://localhost/api/v1/eusign/proxy";

/** The headers the requests of the library carried. */
let sentHeaders: string[] = [];

/** A request of the library as the browser gives it: answered at once with the status its address ends with. */
class FakeRequest extends EventTarget {
    /** The status of the answer. */
    status = 0;

    /** The address. */
    private url = "";

    /**
     * Opens the request.
     * @param _method The method.
     * @param url The address.
     */
    open(_method: string, url: string): void {
        this.url = url;
    }

    /**
     * Sets a header.
     * @param name Its name.
     * @param value Its value.
     */
    setRequestHeader(name: string, value: string): void {
        sentHeaders.push(`${name}: ${value}`);
    }

    /** Sends the request and gets the answer. */
    send(): void {
        this.status = Number(this.url.split("status=")[1]);
        this.dispatchEvent(new Event("load"));
    }
}

/** What the library's requests to the relay are answered with while it reads a key, and the error it then reports. */
let relayAnswer: { readonly status: number; readonly errorCode: number } | null = null;

/** The worker's answers. */
let answers: WorkerAnswer[] = [];

/** The private key a JKS container of the test holds, as the library hands it out. */
let extracted = new Uint8Array();

/** The bytes the library was given: the container, and the key it was asked to read. */
let seen: { container: number[]; key: number[] } = { container: [], key: [] };

/** Whether the library refuses the password. */
let wrongPassword = false;

/** Whether the library finds the key's signature in the file a signature is added to. */
let alreadySigned = false;

/** How many signatures the library was asked to add. */
let appended = 0;

/** Settings of the library: every setter is taken. */
const settings: unknown = new Proxy({}, { get: () => () => undefined });

/** The methods of the library whose answers the reading of a key depends on. */
const methods: Record<string, (...args: never[]) => unknown> = {
    CtxCreate: () => ({}),
    EnumJKSPrivateKeys: (container: Uint8Array) => {
        seen.container = Array.from(container);
        return "key";
    },
    GetJKSPrivateKey: () => ({
        GetCertificatesCount: () => 1,
        GetCertificate: () => new Uint8Array([48, 0]),
        GetPrivateKey: () => extracted,
    }),
    CtxReadPrivateKeyBinary: (_context: unknown, key: Uint8Array) => {
        seen.key = Array.from(key);
        if (relayAnswer) {
            const request = new XMLHttpRequest();
            request.open("POST", `${relay}?status=${relayAnswer.status}`, false);
            request.send();
            throw Object.assign(new Error("no answer"), { errorCode: relayAnswer.errorCode });
        }

        if (wrongPassword) {
            throw Object.assign(new Error("wrong password"), { errorCode: 0x0018 });
        }

        return { GetOwnerInfo: () => ({ subjCN: "Тест Тестович", issuerCN: "Тестовий надавач", serial: "01" }) };
    },
    CtxGetOwnCertificate: () => ({ GetInfoEx: () => ({ certHashType: 7 }) }),
    CtxEnumOwnCertificates: () => null,
    CtxGetSignsCount: () => 1,
    CtxIsAlreadySigned: () => alreadySigned,
    CtxAppendSign: () => {
        appended++;
        return new Uint8Array([48, 1]);
    },
};

/** The stand-in for the IIT library: the methods above, settings for every `Create…Settings`, nothing for the rest. */
const library: unknown = new Proxy(methods, {
    get: (target, name) => {
        if (typeof name === "string" && Object.hasOwn(target, name)) {
            return target[name];
        }

        return typeof name === "string" && name.startsWith("Create") ? () => settings : () => undefined;
    },
});

/**
 * Sends the worker a command, as the page does, and waits for its answer.
 * @param id The number of the command.
 * @param cmd The command.
 * @param params Its parameters.
 * @returns The answer.
 */
async function command(id: number, cmd: string, params: object): Promise<WorkerAnswer | undefined> {
    await scope.onmessage?.({ data: { id, cmd, params } } as MessageEvent);
    return answers.find((answer) => answer.id === id);
}

/**
 * Asks the worker to read a key file.
 * @param id The number of the command.
 * @param fileName The name of the file.
 * @param file Its bytes; the worker gets their very buffer, as a transfer from the page gives it.
 * @returns The answer.
 */
function readKey(id: number, fileName: string, file: Uint8Array<ArrayBuffer>): Promise<WorkerAnswer | undefined> {
    return command(id, "readKey", { fileName, key: file.buffer, password: "secret", provider: -1, certificates: [] });
}

beforeAll(async () => {
    scope.postMessage = (message) => void answers.push(message);
    scope.EUSignCP = () => library;
    // The worker wraps the request methods: those of the stand-in, so nothing is left to give back afterwards.
    vi.stubGlobal("XMLHttpRequest", FakeRequest);
    await import("./eusign.worker.js");
    const started = await command(0, "init", {
        scripts: [],
        proxy: relay,
        casUrl: "/api/v1/eusign/providers",
        certificatesUrl: "/api/v1/eusign/certificates",
        antiforgery: "csrf-test-token",
    });
    expect(started).toEqual({ id: 0, result: { providers: [] } });
});

beforeEach(() => {
    answers = [];
    extracted = new Uint8Array([7, 7, 7, 7]);
    seen = { container: [], key: [] };
    wrongPassword = false;
    relayAnswer = null;
    sentHeaders = [];
    alreadySigned = false;
    appended = 0;
});

afterAll(() => {
    scope.onmessage = null;
    scope.postMessage = before.postMessage;
    delete scope.EUSignCP;
    vi.unstubAllGlobals();
});

describe("the signing worker: a request nobody answered", () => {
    it.each([
        [503, 0x0005],
        [429, 0x0041],
        [503, 0x0051],
    ])(
        "says that the server is busy when the relay answered %i, not that the provider is silent (review R6-E03)",
        async (status, errorCode) => {
            relayAnswer = { status, errorCode };

            const answer = await readKey(11, "Key-6.dat", new Uint8Array([1]));

            expect(answer?.error).toMatchObject({
                code: errorCode,
                message: "Сервер зараз обробляє багато запитів підпису. Спробуйте ще раз за хвилину.",
            });
            expect(sentHeaders).toEqual(["X-CSRF-TOKEN: csrf-test-token"]);
        },
    );

    it("still names the provider that is silent, and a wrong password whatever the relay answered", async () => {
        relayAnswer = { status: 504, errorCode: 0x0005 };
        expect((await readKey(12, "Key-6.dat", new Uint8Array([1])))?.error?.message).toMatch(/^Немає зв'язку з сервером надавача/);

        relayAnswer = { status: 503, errorCode: 0x0018 };
        expect((await readKey(13, "Key-6.dat", new Uint8Array([1])))?.error?.message).toBe(
            "Неправильний пароль або пошкоджений файл ключа.",
        );

        // What one command met says nothing of the next one.
        relayAnswer = { status: 502, errorCode: 0x0005 };
        expect((await readKey(14, "Key-6.dat", new Uint8Array([1])))?.error?.message).toMatch(/^Немає зв'язку з сервером надавача/);
    });
});

describe("the signing worker: a key file after it was read", () => {
    it("leaves nothing of a JKS container nor of the key taken out of it (review R6-C06)", async () => {
        const file = new Uint8Array([1, 2, 3, 4, 5, 6, 7, 8]);
        const key = extracted;

        const answer = await readKey(1, "Key.JKS", file);

        expect(answer?.error).toBeUndefined();
        expect(answer?.result).toMatchObject({ commonName: "Тест Тестович", issuer: "Тестовий надавач", certificates: [] });
        // The library got the container and read the key it took out of it …
        expect(seen).toEqual({ container: [1, 2, 3, 4, 5, 6, 7, 8], key: [7, 7, 7, 7] });
        // … and afterwards the worker holds neither: the key is in the library's context alone.
        expect(Array.from(file)).toEqual([0, 0, 0, 0, 0, 0, 0, 0]);
        expect(Array.from(key)).toEqual([0, 0, 0, 0]);
    });

    it("leaves nothing of a JKS container whose password was wrong either", async () => {
        wrongPassword = true;
        const file = new Uint8Array([1, 2, 3, 4, 5, 6, 7, 8]);
        const key = extracted;

        const answer = await readKey(2, "key.jks", file);

        expect(answer?.result).toBeUndefined();
        expect(answer?.error?.code).toBe(0x0018);
        expect(seen.key).toEqual([7, 7, 7, 7]);
        expect(Array.from(file)).toEqual([0, 0, 0, 0, 0, 0, 0, 0]);
        expect(Array.from(key)).toEqual([0, 0, 0, 0]);
    });

    it("leaves nothing of a key file that is no container", async () => {
        const file = new Uint8Array([9, 8, 7, 6]);

        const answer = await readKey(3, "Key-6.dat", file);

        expect(answer?.error).toBeUndefined();
        expect(seen).toEqual({ container: [], key: [9, 8, 7, 6] });
        expect(Array.from(file)).toEqual([0, 0, 0, 0]);
    });
});

describe("the signing worker: a second signature in a CMS file", () => {
    /**
     * Asks the worker to add a signature to a signed version that holds one.
     * @param id The number of the command.
     * @returns The answer.
     */
    function append(id: number): Promise<WorkerAnswer | undefined> {
        return command(id, "sign", {
            format: "CAdES",
            packaging: "Detached",
            level: "BES",
            files: [{ name: "document.txt", data: new Uint8Array([1, 2, 3]).buffer }],
            previous: { data: new Uint8Array([48, 0]).buffer, signatures: 1 },
        });
    }

    beforeAll(() => {
        // The library's value of the level, which its scripts define.
        (self as unknown as Record<string, number>).EU_SIGN_TYPE_CADES_BES = 1;
    });

    it("says that the key already signed the file instead of the library's damaged data", async () => {
        await readKey(21, "Key-6.dat", new Uint8Array([1]));
        alreadySigned = true;

        const answer = await append(22);

        expect(answer?.error?.message).toBe(
            "Цим ключем документ уже підписано: другий підпис тим самим ключем до цього файлу додати не можна.",
        );
        expect(appended).toBe(0);
    });

    it("adds the signature of another key", async () => {
        await readKey(23, "Key-6.dat", new Uint8Array([1]));

        const answer = await append(24);

        expect(answer?.error).toBeUndefined();
        expect(appended).toBe(1);
    });
});
