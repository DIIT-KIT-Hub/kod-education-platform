import { sha256Hex } from "./libraryIntegrity";

/**
 * The trust list both signing paths hand to the IIT library (review R6-V02): the providers (`CAs.json`: their CA names
 * and the OCSP, TSP and CMP servers the library contacts) and the CA certificates (`CACertificates.p7b`). Neither is
 * pinned in the bundle like the library's scripts (`libraryIntegrity.ts`): the server refreshes the list from IIT and
 * serves the one its operator approved (`TrustListStore`, `TrustDecisions`; the copy shipped with the app is only its
 * fallback), so the client checks each file against what the server says it approved — the strong entity tag of the
 * answer, which is the SHA-256 of the very bytes the server's list holds (`TrustList.ETag`) — and hands the library
 * nothing else. The worker (file keys) and the page (keys on secure carriers, `token.ts`, where the native library on
 * the computer talks to the providers' servers directly, outside the relay) read it through {@link readTrustList}.
 */

/** The providers and the CA certificates, as checked. */
export interface TrustList {
    /** The providers (`CAs.json`). */
    readonly providers: unknown[];
    /** The CA certificates (`CACertificates.p7b`). */
    readonly certificates: Uint8Array<ArrayBuffer>;
}

/** What the server answered for a file of the trust list. */
export interface TrustFile {
    /** The bytes. */
    readonly bytes: Uint8Array<ArrayBuffer>;
    /** The entity tag of the answer (`ETag`), if any. */
    readonly etag: string | null;
}

/** The addresses of both files (the same origin). */
export const trustListUrls = {
    providers: "/api/v1/eusign/providers",
    certificates: "/api/v1/eusign/certificates",
} as const;

/** A file of the trust list is not the one the server approved (its name in `args`). */
export const trustListChanged =
    "Файл списку довіри {0} не збігається з тим, що схвалив сервер. Підписання неможливе: оновіть сторінку або повідомте адміністратора кабінету.";

/** A file of the trust list could not be fetched (the address and the status in `args`). */
export const trustListUnavailable = "Не вдалося завантажити {0} ({1}).";

/**
 * The SHA-256 an entity tag names: the server tags each file of the trust list with the hexadecimal SHA-256 of its
 * content in quotes. A proxy that compresses the answer may mark the tag weak (`W/`, as nginx does); the digest still
 * names the content, which the browser has decompressed by then.
 * @param etag The entity tag.
 * @returns The digest in lower case, or undefined for another form or none.
 */
export function digestOfEntityTag(etag: string | null): string | undefined {
    const match = /^(?:W\/)?"([0-9a-fA-F]{64})"$/.exec(etag?.trim() ?? "");
    return match?.[1]?.toLowerCase();
}

/**
 * Checks a file of the trust list against the digest the server gave it.
 * @param name The file's name (for the message).
 * @param file What the server answered.
 * @returns The checked bytes.
 * @throws {Error} With {@link trustListChanged} (the name in `args`) when the answer has no such digest or other bytes.
 */
export async function verifiedTrustFile(name: string, file: TrustFile): Promise<Uint8Array<ArrayBuffer>> {
    const expected = digestOfEntityTag(file.etag);
    if (expected === undefined || (await sha256Hex(file.bytes)) !== expected) {
        throw Object.assign(new Error(trustListChanged), { args: [name] });
    }

    return file.bytes;
}

/**
 * Fetches a file of the trust list from the same origin; a copy the browser keeps is revalidated first, and its tag
 * comes with it.
 * @param url The address.
 * @returns The bytes and the entity tag.
 * @throws {Error} With {@link trustListUnavailable} (the address and the status in `args`) for a failed answer.
 */
export async function fetchTrustFile(url: string): Promise<TrustFile> {
    const response = await fetch(url, { credentials: "same-origin", cache: "no-cache" });
    if (!response.ok) {
        throw Object.assign(new Error(trustListUnavailable), { args: [url, String(response.status)] });
    }

    return { bytes: new Uint8Array(await response.arrayBuffer()), etag: response.headers.get("ETag") };
}

/**
 * Reads the trust list: fetches both files, checks each against the digest the server gave it and only then parses the
 * providers (a JSON array). Nothing is returned when one file differs.
 * @param urls The addresses of the providers and of the CA certificates.
 * @param fetchFile Fetches a file (the tests put a stand-in in).
 * @returns The trust list.
 * @throws {Error} With {@link trustListChanged} or {@link trustListUnavailable}.
 */
export async function readTrustList(
    urls: { readonly providers: string; readonly certificates: string },
    fetchFile: (url: string) => Promise<TrustFile> = fetchTrustFile,
): Promise<TrustList> {
    const [providerFile, certificateFile] = await Promise.all([fetchFile(urls.providers), fetchFile(urls.certificates)]);
    const [providers, certificates] = await Promise.all([
        verifiedTrustFile("CAs.json", providerFile),
        verifiedTrustFile("CACertificates.p7b", certificateFile),
    ]);
    let parsed: unknown;
    try {
        parsed = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(providers));
    } catch {
        parsed = undefined;
    }

    if (!Array.isArray(parsed)) {
        throw Object.assign(new Error(trustListChanged), { args: ["CAs.json"] });
    }

    return { providers: parsed as unknown[], certificates };
}
