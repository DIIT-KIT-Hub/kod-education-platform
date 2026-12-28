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
const before = { postMessage: scope.postMessage, open: XMLHttpRequest.prototype.open, send: XMLHttpRequest.prototype.send };

/** The worker's answers. */
let answers: WorkerAnswer[] = [];

/** The private key a JKS container of the test holds, as the library hands it out. */
let extracted = new Uint8Array();

/** The bytes the library was given: the container, and the key it was asked to read. */
let seen: { container: number[]; key: number[] } = { container: [], key: [] };

/** Whether the library refuses the password. */
let wrongPassword = false;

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
        if (wrongPassword) {
            throw Object.assign(new Error("wrong password"), { errorCode: 0x0018 });
        }

        return { GetOwnerInfo: () => ({ subjCN: "Тест Тестович", issuerCN: "Тестовий надавач", serial: "01" }) };
    },
    CtxGetOwnCertificate: () => ({ GetInfoEx: () => ({ certHashType: 7 }) }),
    CtxEnumOwnCertificates: () => null,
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
    await import("./eusign.worker.js");
    const started = await command(0, "init", {
        scripts: [],
        proxy: "https://localhost/api/v1/eusign/proxy",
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
});

afterAll(() => {
    scope.onmessage = null;
    scope.postMessage = before.postMessage;
    delete scope.EUSignCP;
    // The worker makes every request of the library to the relay carry the antiforgery token.
    XMLHttpRequest.prototype.open = before.open;
    XMLHttpRequest.prototype.send = before.send;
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
