/**
 * The integrity of the IIT signing library the worker loads (review I10 item 2): every script is fetched, its SHA-256
 * compared with the one built into the bundle — the IIT manifest of ODC.Web (`Native/iit/manifest.json`, read by
 * `vite.config.ts`), which the server checks the same files against at start — and only then run, from a `blob:` URL
 * of the very bytes that were checked. The worker's own Content-Security-Policy allows scripts from `blob:` only, so
 * nothing else can be imported there.
 */

/** The SHA-256 (hexadecimal) of every script of the library, by file name. */
export const libraryHashes: Readonly<Record<string, string>> = __EUSIGN_LIBRARY__;

/** A script of the library does not match the checked version. */
export const libraryChanged =
    "Файл бібліотеки підпису {0} не збігається з перевіреною версією. Підписання неможливе: повідомте адміністратора.";

/**
 * The hexadecimal SHA-256 of bytes.
 * @param bytes The bytes.
 * @returns The hash.
 */
export async function sha256Hex(bytes: Uint8Array<ArrayBuffer>): Promise<string> {
    const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
    return Array.from(digest, (b) => b.toString(16).padStart(2, "0")).join("");
}

/**
 * Checks a script of the library against its hash and returns it as a script to import.
 * @param url The address it was fetched from (its file name names it in the manifest).
 * @param bytes What was fetched.
 * @param hashes The expected hashes.
 * @returns The checked bytes as a JavaScript blob.
 * @throws {Error} With {@link libraryChanged} (the file name in `args`) for a file the manifest does not name or another content.
 */
export async function verifiedScript(
    url: string,
    bytes: Uint8Array<ArrayBuffer>,
    hashes: Readonly<Record<string, string>> = libraryHashes,
): Promise<Blob> {
    const name = new URL(url).pathname.split("/").at(-1) ?? "";
    const expected = Object.hasOwn(hashes, name) ? hashes[name] : undefined;
    if (expected === undefined || (await sha256Hex(bytes)) !== expected.toLowerCase()) {
        throw Object.assign(new Error(libraryChanged), { args: [name] });
    }

    return new Blob([bytes], { type: "text/javascript" });
}

/**
 * What {@link importVerified} needs of the worker.
 */
export interface ScriptLoader {
    /** Fetches a script's bytes. */
    readonly fetchBytes: (url: string) => Promise<Uint8Array<ArrayBuffer>>;
    /** Runs scripts (the worker's `importScripts`). */
    readonly importScripts: (...urls: string[]) => void;
}

/**
 * Fetches every script, checks them all, and only then runs them in their order from `blob:` URLs of the checked
 * bytes; the URLs are revoked once the scripts ran (or failed). Nothing runs when one script differs.
 * @param scripts The addresses of the scripts, in the order they must run.
 * @param loader The worker's fetch and import.
 * @param hashes The expected hashes.
 * @returns Resolves when the scripts ran.
 */
export async function importVerified(
    scripts: readonly string[],
    loader: ScriptLoader,
    hashes: Readonly<Record<string, string>> = libraryHashes,
): Promise<void> {
    const checked = await Promise.all(scripts.map(async (url) => verifiedScript(url, await loader.fetchBytes(url), hashes)));
    const urls = checked.map((script) => URL.createObjectURL(script));
    try {
        loader.importScripts(...urls);
    } finally {
        for (const url of urls) {
            URL.revokeObjectURL(url);
        }
    }
}
