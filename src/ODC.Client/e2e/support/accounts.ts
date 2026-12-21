import { createHmac } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { crc32, deflateSync } from "node:zlib";
import { expect, type APIRequestContext, type BrowserContext } from "@playwright/test";
import { demoPassword, stateFolder } from "./environment";

/**
 * The demo accounts of the seeded data (`Seed:DemoData`). Every spec signs in as accounts of its own, so the single-use
 * authenticator codes of two specs never collide; the platform administrator is activated by the global setup.
 */
export const accounts = {
    /** The platform administrator (every permission everywhere): activated by e-mail in the global setup. */
    admin: "admin@odc.local",
    /** The head of the first organization. */
    director: "director@odc.local",
    /** The deputy head. */
    deputy: "deputy@odc.local",
    /** The head of the IT department. */
    headIt: "head.it@odc.local",
    /** The head of finance. */
    headFin: "head.fin@odc.local",
    /** The head of development (two positions). */
    headDev: "head.dev@odc.local",
    /** An engineer (an employee). */
    engineer: "engineer@odc.local",
    /** The records clerk. */
    clerk: "clerk@odc.local",
    /** The HR specialist. */
    hr: "hr@odc.local",
    /** The communications manager (an employee without special permissions). */
    press: "press@odc.local",
    /** The head of the Lviv branch. */
    lviv: "lviv@odc.local",
    /** A representative of a counterparty (an external person). */
    external: "external@odc.local",
    /** The head of the second organization (the charity fund, FUND). */
    fund: "fund@odc.local",
    /** The HR manager of the fund. */
    hrFund: "hr.fund@odc.local",
    /** The project coordinator of the fund. */
    projectsFund: "projects.fund@odc.local",
} as const;

/**
 * What the tests remember about an account between runs against the same database.
 */
interface AccountState {
    /** Its password, when it is not the demo password (the administrator chose one at activation). */
    password?: string;
    /** The base32 key of its authenticator. */
    authenticatorKey?: string;
    /** The last TOTP time step used (codes are single-use). */
    lastStep?: number;
}

/**
 * The file of an account's state.
 * @param email The account.
 * @returns The path.
 */
function stateFile(email: string): string {
    return join(stateFolder, "accounts", `${email}.json`);
}

/**
 * Reads what the tests remember about an account.
 * @param email The account.
 * @returns The state.
 */
export function readAccount(email: string): AccountState {
    const file = stateFile(email);
    return existsSync(file) ? (JSON.parse(readFileSync(file, "utf8")) as AccountState) : {};
}

/**
 * Remembers more about an account.
 * @param email The account.
 * @param change The values to set.
 */
export function rememberAccount(email: string, change: AccountState): void {
    mkdirSync(join(stateFolder, "accounts"), { recursive: true });
    writeFileSync(stateFile(email), JSON.stringify({ ...readAccount(email), ...change }, null, 2));
}

/**
 * The password of an account: the one it was activated with, else the demo password.
 * @param email The account.
 * @returns The password.
 */
export function passwordOf(email: string): string {
    return readAccount(email).password ?? demoPassword();
}

/**
 * Computes the TOTP code of a key for a time step (RFC 6238: SHA-1, 30 s, 6 digits).
 * @param key The base32 key.
 * @param step The time step.
 * @returns The code.
 */
export function totp(key: string, step: number): string {
    const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    const bits = [...key.toUpperCase().replace(/[\s=]+/g, "")].map((c) => alphabet.indexOf(c).toString(2).padStart(5, "0")).join("");
    const secret = Buffer.from((bits.match(/.{8}/g) ?? []).map((b) => parseInt(b, 2)));
    const counter = Buffer.alloc(8);
    counter.writeBigUInt64BE(BigInt(step));
    const hmac = createHmac("sha1", secret).update(counter).digest();
    const offset = (hmac[hmac.length - 1] ?? 0) & 0xf;
    return String((hmac.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, "0");
}

/**
 * The next authenticator code of an account, for a time step it has not used yet (waits up to 30 s).
 * @param email The account.
 * @returns The code.
 */
export async function nextCode(email: string): Promise<string> {
    const { authenticatorKey, lastStep = 0 } = readAccount(email);
    if (!authenticatorKey) {
        throw new Error(`${email} has an authenticator the tests do not know: drop the tests' database (or its .state).`);
    }

    let step = Math.floor(Date.now() / 30_000);
    while (step <= lastStep) {
        await new Promise((resolve) => setTimeout(resolve, 1000));
        step = Math.floor(Date.now() / 30_000);
    }

    rememberAccount(email, { lastStep: step });
    return totp(authenticatorKey, step);
}

/**
 * The answer of an API call.
 */
export interface ApiAnswer {
    /** The status code. */
    readonly status: number;
    /** The parsed JSON body, or null. */
    readonly body: Record<string, unknown> | null;
}

/**
 * Calls the API with the cookies of a request context and a fresh antiforgery token, as the client does (the token is
 * bound to the identity, which changes at every sign-in step).
 * @param request The request context (`page.request` or `context.request` share the browser's cookies).
 * @param method The method.
 * @param url The address.
 * @param data A JSON body.
 * @param multipart A multipart body instead.
 * @returns The status and the body.
 */
export async function callApi(
    request: APIRequestContext,
    method: string,
    url: string,
    data?: unknown,
    multipart?: Record<string, string | { name: string; mimeType: string; buffer: Buffer }>,
): Promise<ApiAnswer> {
    const context = (await (await request.get("/api/v1/auth/context")).json()) as { antiforgeryToken: string };
    const response = await request.fetch(url, {
        method,
        headers: { "X-CSRF-TOKEN": context.antiforgeryToken },
        ...(multipart ? { multipart } : data === undefined ? {} : { data }),
    });
    const text = await response.text();
    let body: Record<string, unknown> | null;
    try {
        body = text ? (JSON.parse(text) as Record<string, unknown>) : null;
    } catch {
        body = { text };
    }

    return { status: response.status(), body };
}

/**
 * A plain square PNG (a profile photo the server can process).
 * @param size The width and height.
 * @param color The RGB colour.
 * @returns The PNG file.
 */
export function squarePng(size = 96, color: readonly [number, number, number] = [106, 101, 58]): Buffer {
    const row = Buffer.concat([Buffer.from([0]), Buffer.alloc(size * 3).fill(Buffer.from(color))]);
    const chunk = (type: string, data: Buffer) => {
        const length = Buffer.alloc(4);
        length.writeUInt32BE(data.length);
        const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
        const crc = Buffer.alloc(4);
        crc.writeUInt32BE(crc32(body));
        return Buffer.concat([length, body, crc]);
    };
    const header = Buffer.alloc(13);
    header.writeUInt32BE(size, 0);
    header.writeUInt32BE(size, 4);
    header.set([8, 2, 0, 0, 0], 8);
    return Buffer.concat([
        Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
        chunk("IHDR", header),
        chunk("IDAT", deflateSync(Buffer.concat(Array.from({ length: size }, () => row)))),
        chunk("IEND", Buffer.alloc(0)),
    ]);
}

/**
 * Completes the second step of a sign-in whose password was accepted: enrolls an authenticator at the first sign-in
 * (and remembers its key) or confirms the known one.
 * @param request The request context of the browser.
 * @param email The account.
 * @param next What the server asked for (`setup` or `two-factor`).
 */
export async function confirmSignIn(request: APIRequestContext, email: string, next: unknown): Promise<void> {
    if (next === "setup") {
        const setup = await callApi(request, "GET", "/api/v1/auth/login/authenticator");
        expect(setup.status, JSON.stringify(setup.body)).toBe(200);
        rememberAccount(email, { authenticatorKey: String(setup.body?.["sharedKey"] ?? "").replace(/\s+/g, ""), lastStep: 0 });
        const enrolled = await callApi(request, "POST", "/api/v1/auth/login/authenticator", {
            code: await nextCode(email),
            rememberMe: false,
        });
        expect(enrolled.status, JSON.stringify(enrolled.body)).toBeLessThan(300);
    } else {
        const confirmed = await callApi(request, "POST", "/api/v1/auth/login/two-factor", {
            code: await nextCode(email),
            rememberMe: false,
        });
        expect(confirmed.status, JSON.stringify(confirmed.body)).toBeLessThan(300);
    }
}

/**
 * Uploads a profile photo when the account has none (the cabinet asks for one before anything else).
 * @param request The request context of the signed-in browser.
 */
export async function ensurePhoto(request: APIRequestContext): Promise<void> {
    const context = (await (await request.get("/api/v1/auth/context")).json()) as { user?: { photoId?: string | null } | null };
    if (context.user?.photoId) {
        return;
    }

    const uploaded = await callApi(request, "PUT", "/api/v1/profile/photo", undefined, {
        file: { name: "photo.png", mimeType: "image/png", buffer: squarePng() },
    });
    expect(uploaded.status, JSON.stringify(uploaded.body)).toBeLessThan(300);
}

/**
 * Signs an account in through the API in a browser context (password, authenticator, photo), as fast as the server
 * allows; the pages opened afterwards are signed in. Tests of the sign-in pages themselves use the UI instead.
 * @param context The browser context.
 * @param email The account.
 */
export async function signIn(context: BrowserContext, email: string): Promise<void> {
    const login = await callApi(context.request, "POST", "/api/v1/auth/login", { email, password: passwordOf(email), rememberMe: false });
    expect(login.status, `${email}: ${JSON.stringify(login.body)}`).toBe(200);
    await confirmSignIn(context.request, email, login.body?.["next"]);
    await ensurePhoto(context.request);
}
