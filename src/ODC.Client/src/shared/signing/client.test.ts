import { readFileSync } from "node:fs";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { setAntiforgeryToken } from "@/shared/api/client";
import { SigningCancelledError, SigningClient, SigningError } from "./client";
import { libraryChanged } from "./libraryIntegrity";

/**
 * A message the page posted to the worker.
 */
interface Posted {
    /** The call number. */
    readonly id: number;
    /** The command. */
    readonly cmd: string;
    /** Its parameters. */
    readonly params: Record<string, unknown>;
    /** The buffers handed over. */
    readonly transfer: readonly Transferable[];
}

/**
 * Stands in for the Web Worker: records what it is sent and answers when the test says so.
 */
class FakeWorker {
    /** Every worker started, oldest first. */
    static started: FakeWorker[] = [];

    /** The messages posted to this worker. */
    readonly posted: Posted[] = [];

    /** Whether the page ended it. */
    terminated = false;

    /** The page's reply handler. */
    onmessage: ((event: MessageEvent) => void) | null = null;

    /** The page's error handler. */
    onerror: ((event: { preventDefault: () => void; message?: string }) => void) | null = null;

    /**
     * Starts the worker.
     * @param url The script.
     * @param options The worker's options.
     */
    constructor(
        readonly url: URL,
        readonly options: WorkerOptions,
    ) {
        FakeWorker.started.push(this);
    }

    /**
     * Receives a message of the page.
     * @param message The message.
     * @param transfer The buffers handed over.
     */
    postMessage(message: Omit<Posted, "transfer">, transfer: Transferable[] = []): void {
        this.posted.push({ ...message, transfer });
    }

    /**
     * Ends the worker.
     */
    terminate(): void {
        this.terminated = true;
    }

    /**
     * Answers a call as the worker does.
     * @param reply The reply.
     */
    reply(reply: { id: number; result?: unknown; error?: { code: number; message: string; args?: (string | number)[] } }): void {
        this.onmessage?.({ data: reply } as MessageEvent);
    }

    /**
     * The newest call.
     * @returns The posted message.
     */
    last(): Posted {
        const message = this.posted.at(-1);
        if (!message) {
            throw new Error("Nothing posted.");
        }

        return message;
    }
}

/**
 * The worker the client started last.
 * @returns The worker.
 */
function worker(): FakeWorker {
    const started = FakeWorker.started.at(-1);
    if (!started) {
        throw new Error("No worker.");
    }

    return started;
}

/**
 * Starts a client and lets its worker load the library.
 * @returns The client.
 */
async function started(): Promise<SigningClient> {
    const client = new SigningClient();
    const ready = client.init();
    worker().reply({ id: worker().last().id, result: { providers: ["АЦСК"] } });
    await ready;
    return client;
}

beforeEach(() => {
    FakeWorker.started = [];
    vi.stubGlobal("Worker", FakeWorker);
});

afterEach(() => {
    vi.unstubAllGlobals();
    setAntiforgeryToken("");
});

describe("SigningClient", () => {
    it("goes to the addresses of a visit without an account, with the token of that visit", () => {
        setAntiforgeryToken("token-of-the-account");
        const client = new SigningClient({
            proxy: "/visit/proxy",
            providers: "/visit/providers",
            certificates: "/visit/certificates",
            antiforgery: () => "token-of-the-visit",
        });

        void client.init();
        expect(worker().last().params).toMatchObject({
            proxy: `${window.location.origin}/visit/proxy`,
            casUrl: `${window.location.origin}/visit/providers`,
            certificatesUrl: `${window.location.origin}/visit/certificates`,
            antiforgery: "token-of-the-visit",
        });
    });

    it("starts one worker with the library, the relay and the trust list of this site", async () => {
        setAntiforgeryToken("token-1");
        const client = new SigningClient();

        const ready = client.init();
        expect(client.init()).toBe(ready);
        expect(FakeWorker.started).toHaveLength(1);
        expect(worker().options).toEqual({ name: "eusign" });
        const { cmd, params } = worker().last();
        expect(cmd).toBe("init");
        expect(params).toEqual({
            scripts: [
                `${window.location.origin}/lib/eusign/euscpt.js`,
                `${window.location.origin}/lib/eusign/euscpm.js`,
                `${window.location.origin}/lib/eusign/euscp.ex.js`,
            ],
            proxy: `${window.location.origin}/api/v1/eusign/proxy`,
            casUrl: `${window.location.origin}/api/v1/eusign/providers`,
            certificatesUrl: `${window.location.origin}/api/v1/eusign/certificates`,
            language: "uk",
            antiforgery: "token-1",
        });

        worker().reply({ id: worker().last().id, result: { providers: ["АЦСК"] } });
        await expect(ready).resolves.toEqual({ providers: ["АЦСК"] });
    });

    it("hands the key, the files and the signed version to the worker and returns its answers", async () => {
        const client = await started();
        const key = new ArrayBuffer(4);
        const certificate = new ArrayBuffer(2);

        const owner = client.readKey("Key-6.dat", key, "секрет", -1, [certificate]);
        expect(worker().last()).toMatchObject({ cmd: "readKey", params: { fileName: "Key-6.dat", password: "секрет", provider: -1 } });
        expect(worker().last().transfer).toEqual([key, certificate]);
        worker().reply({ id: worker().last().id, result: { fullName: "Тарас" } });
        await expect(owner).resolves.toEqual({ fullName: "Тарас" });

        const file = { name: "a.pdf", data: new ArrayBuffer(3) };
        const signed = client.sign("PAdES", "Enveloped", "B-T", "GOST34311", [file], { data: new ArrayBuffer(1), signatures: 1 }, true);
        expect(worker().last()).toMatchObject({
            cmd: "sign",
            params: { format: "PAdES", packaging: "Enveloped", level: "B-T", algorithm: "GOST34311", files: [file], international: true },
        });
        worker().reply({ id: worker().last().id, result: { signature: new Uint8Array([1]), signedAt: "2026-12-01T10:00:00Z" } });
        await expect(signed).resolves.toMatchObject({ signedAt: "2026-12-01T10:00:00Z" });

        const verified = client.verify([file]);
        expect(worker().last()).toMatchObject({ cmd: "verify", params: { files: [file] } });
        expect(worker().last().transfer).toEqual([file.data]);
        worker().reply({ id: worker().last().id, result: { format: "PAdES" } });
        await expect(verified).resolves.toEqual({ format: "PAdES" });

        const reset = client.resetKey();
        expect(worker().last().cmd).toBe("reset");
        worker().reply({ id: worker().last().id, result: null });
        await expect(reset).resolves.toBeUndefined();

        // A reply to a call that is no longer waiting changes nothing.
        worker().reply({ id: 999, result: "late" });
    });

    it("translates the worker's own messages and shows the library's as they are", async () => {
        const client = await started();

        const wrongPassword = client.readKey("k.dat", new ArrayBuffer(1), "x", 0, []);
        worker().reply({ id: worker().last().id, error: { code: 24, message: "Неправильний пароль або пошкоджений файл ключа." } });
        await expect(wrongPassword).rejects.toEqual(new SigningError(24, "Неправильний пароль або пошкоджений файл ключа."));

        const download = client.verify([]);
        worker().reply({
            id: worker().last().id,
            error: { code: -1, message: "Не вдалося завантажити {0} ({1}).", args: ["euscp.js", 404] },
        });
        await expect(download).rejects.toThrow("Не вдалося завантажити euscp.js (404).");

        // A level the format has no value of is refused by the worker with a message of its own.
        const unknownLevel = client.sign("CAdES", "Detached", "B-LT", "DSTU7564", [], null);
        worker().reply({
            id: worker().last().id,
            error: { code: -1, message: "Невідомий рівень підпису {0} для формату {1}.", args: ["B-LT", "CAdES"] },
        });
        await expect(unknownLevel).rejects.toThrow("Невідомий рівень підпису B-LT для формату CAdES.");

        const library = client.verify([]);
        worker().reply({ id: worker().last().id, error: { code: 51, message: "Помилка ASN.1" } });
        const error = (await library.catch((failure: unknown) => failure)) as SigningError;
        expect(error).toBeInstanceOf(SigningError);
        expect(error.code).toBe(51);
        expect(error.message).toBe("Помилка ASN.1");
        expect(error.name).toBe("SigningError");
    });

    it("never takes a member of Object.prototype for a translation (I10)", async () => {
        const client = await started();

        for (const message of ["constructor", "toString", "hasOwnProperty", "__proto__", "valueOf"]) {
            const call = client.verify([]);
            worker().reply({ id: worker().last().id, error: { code: 7, message } });
            const error = (await call.catch((failure: unknown) => failure)) as SigningError;
            expect(error).toEqual(new SigningError(7, message));
        }
    });

    it("names the script of the library that is not the checked one", async () => {
        const client = await started();

        const call = client.verify([]);
        worker().reply({
            id: worker().last().id,
            error: { code: -1, message: libraryChanged, args: ["euscp.ex.js"] },
        });

        await expect(call).rejects.toThrow(
            "Файл бібліотеки підпису euscp.ex.js не збігається з перевіреною версією. Підписання неможливе: повідомте адміністратора.",
        );
    });

    it("translates every message the worker writes itself: both files hold the same texts", () => {
        const source = (name: string) => readFileSync(join(process.cwd(), "src/shared/signing", name), "utf8");
        const known = [...source("client.ts").matchAll(/"([^"\n]+)": msg`([^`]+)`/g)].map(([, key, text]) => ({ key, text }));
        const written = [...source("eusign.worker.js").matchAll(/\bt\(\s*"([^"\n]+)",?\s*\)/g)].map(([, text]) => text);

        // The key the worker's text is looked up by is the text that is translated.
        expect(known.filter(({ key, text }) => key !== text)).toEqual([]);
        expect(written.length).toBeGreaterThan(10);
        expect(written.filter((text) => !known.some(({ key }) => key === text))).toEqual([]);
    });

    it("starts afresh after a failed start and refuses calls without a worker", async () => {
        const client = new SigningClient();
        await expect(client.readKey("k.dat", new ArrayBuffer(1), "x", 0, [])).rejects.toThrow(
            "Бібліотека підпису не працює. Перезавантажте сторінку.",
        );
        await expect(client.resetKey()).resolves.toBeUndefined();

        const first = client.init();
        const failed = worker();
        failed.reply({
            id: failed.last().id,
            error: {
                code: -1,
                message:
                    "Бібліотека підпису повідомила про невідому помилку. Спробуйте ще раз; якщо вона повториться, створіть звернення до підтримки.",
            },
        });
        await expect(first).rejects.toThrow(
            "Бібліотека підпису повідомила про невідому помилку. Спробуйте ще раз; якщо вона повториться, створіть звернення до підтримки.",
        );
        await Promise.resolve();
        expect(failed.terminated).toBe(true);

        const second = client.init();
        expect(FakeWorker.started).toHaveLength(2);
        expect(second).not.toBe(first);
    });

    it("asks for a reload when the worker's script cannot be fetched (a page older than the cabinet)", async () => {
        const client = new SigningClient();
        const ready = client.init();
        const preventDefault = vi.fn();
        worker().onerror?.({ preventDefault });
        await expect(ready).rejects.toThrow("Не вдалося завантажити модуль підпису: кабінет міг оновитися. Перезавантажте сторінку.");
        expect(preventDefault).toHaveBeenCalledOnce();
    });

    it("fails every waiting call when the worker cannot load or the page lets it go", async () => {
        const client = new SigningClient();
        const ready = client.init();
        const preventDefault = vi.fn();
        worker().onerror?.({ preventDefault, message: "Uncaught RangeError: Out of memory" });
        await expect(ready).rejects.toThrow("Не вдалося завантажити бібліотеку підпису.");
        expect(preventDefault).toHaveBeenCalledOnce();

        const other = await started();
        const signing = other.sign("CAdES", "Detached", "BES", "DSTU7564", [], null);
        const current = worker();
        other.dispose();
        await expect(signing).rejects.toBeInstanceOf(SigningCancelledError);
        expect(current.terminated).toBe(true);
        await expect(other.resetKey()).resolves.toBeUndefined();
    });

    it("tells a load given up with its page from a library that does not load", async () => {
        const client = new SigningClient();
        const ready = client.init();
        client.dispose();

        await expect(ready).rejects.toBeInstanceOf(SigningCancelledError);
        await expect(ready).rejects.toThrow("Скасовано.");
    });
});
