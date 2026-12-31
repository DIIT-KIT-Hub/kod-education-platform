import type { Middleware } from "openapi-fetch";

/** The header by which the server knows a request that is sent again. */
const keyHeader = "Idempotency-Key";

/** The header of a request that orders a job, before the key is known. */
export const orders = { [keyHeader]: "new" } as const;

/** The keys of the requests nobody answered yet, by what they ask for. */
const unanswered = new Map<string, string>();

/** What the request with a key asks for. */
const asked = new WeakMap<Request, string>();

/**
 * Writes the digest of bytes.
 * @param bytes The bytes.
 * @returns The hexadecimal SHA-256.
 */
async function digestOf(bytes: BufferSource): Promise<string> {
    return Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", bytes)), (byte) => byte.toString(16).padStart(2, "0")).join("");
}

/**
 * Describes what a request asks for, so that another file or another filter is another request.
 * @param request The request.
 * @returns The description.
 */
async function describe(request: Request): Promise<string> {
    const copy = request.clone();
    if (!copy.headers.get("Content-Type")?.startsWith("multipart/form-data")) {
        return `${request.url}\n${await copy.text()}`;
    }

    // The form is written with another boundary every time.
    const fields = [...(await copy.formData()).entries()].map(async ([name, value]) =>
        typeof value === "string" ? [name, value] : [name, value.name, await digestOf(await value.arrayBuffer())],
    );
    return `${request.url}\n${JSON.stringify(await Promise.all(fields))}`;
}

/**
 * Gives a request that orders a job (`headers: orders`) its key (review R12-F08): a fresh one, or the former one when the
 * same thing was asked for and no answer came, since the server may have taken that order. It then answers with the job it
 * has instead of beginning a second one.
 */
export const requestKeys: Middleware = {
    async onRequest({ request }) {
        if (!request.headers.has(keyHeader)) {
            return undefined;
        }

        const what = await describe(request);
        const key = unanswered.get(what) ?? crypto.randomUUID();
        unanswered.set(what, key);
        request.headers.set(keyHeader, key);
        asked.set(request, what);
        return request;
    },
    onResponse({ request, response }) {
        const what = asked.get(request);
        // A proxy that waited in vain answers with an error of the server: what became of the order nobody knows.
        if (what !== undefined && response.status < 500) {
            unanswered.delete(what);
        }
    },
};
