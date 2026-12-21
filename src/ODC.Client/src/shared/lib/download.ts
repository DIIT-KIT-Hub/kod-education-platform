import { reportEndedSignIn } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/**
 * Reads the file name of a `Content-Disposition` header (`filename*` in UTF-8 first, then `filename`).
 * @param header The header value.
 * @returns The name, or null when the header has none.
 */
export function fileNameOf(header: string | null): string | null {
    if (!header) {
        return null;
    }

    const encoded = /filename\*\s*=\s*UTF-8''([^;]+)/i.exec(header)?.[1];
    if (encoded) {
        try {
            return decodeURIComponent(encoded.trim());
        } catch {
            // A broken escape: fall back to the plain name.
        }
    }

    const plain = /filename\s*=\s*("([^"]*)"|[^;]+)/i.exec(header);
    const name = (plain?.[2] ?? plain?.[1])?.trim();
    return name || null;
}

/**
 * Downloads a file of the API and hands it to the browser to save, so the caller knows when it is ready (a plain
 * link gives no sign of the server still preparing it). Fails with an {@link ApiError} when the server refuses.
 * @param url The API address (same origin; the sign-in cookies go along).
 * @param fallbackName The name to save under when the server gives none.
 * @returns The name the file was saved under.
 */
export async function downloadFile(url: string, fallbackName: string): Promise<string> {
    const response = await fetchFile(url);
    return saveAnswer(await response.blob(), response, fallbackName);
}

/**
 * Reads a file of the API into memory: to check it, to show it or to sign it. Fails with an {@link ApiError} when the
 * server refuses.
 * @param url The API address (same origin; the sign-in cookies go along).
 * @param signal Stops the download.
 * @returns The bytes.
 */
export async function readFileBytes(url: string, signal?: AbortSignal): Promise<ArrayBuffer> {
    return (await fetchFile(url, signal)).arrayBuffer();
}

/**
 * Asks the API for a file.
 * @param url The API address.
 * @param signal Stops the download.
 * @returns The successful answer.
 */
async function fetchFile(url: string, signal?: AbortSignal): Promise<Response> {
    const response = await fetch(url, { credentials: "same-origin", signal: signal ?? null });
    reportEndedSignIn(response, new URL(url, window.location.href).pathname);
    if (!response.ok) {
        const body: unknown = await response.json().catch(() => undefined);
        await unwrap(Promise.resolve({ error: body, response }));
    }

    return response;
}

/**
 * The answer of an API call made with `parseAs: "blob"`.
 */
interface BlobAnswer {
    readonly data?: Blob;
    readonly error?: unknown;
    readonly response: Response;
}

/**
 * Saves the file an API call answers with: for a file asked for with a POST, whose body carries what must not stand in
 * an address. Fails with an {@link ApiError} when the server refuses.
 * @param answer The call, made with `parseAs: "blob"`.
 * @param fallbackName The name to save under when the server gives none.
 * @returns The name the file was saved under.
 */
export async function downloadAnswer(answer: Promise<BlobAnswer>, fallbackName: string): Promise<string> {
    const { response } = await answer;
    return saveAnswer(await unwrap(answer), response, fallbackName);
}

/**
 * Saves the content of an answer under the name the server gave it.
 * @param blob The content.
 * @param response The answer.
 * @param fallbackName The name to save under when the server gives none.
 * @returns The name the file was saved under.
 */
function saveAnswer(blob: Blob, response: Response, fallbackName: string): string {
    const name = fileNameOf(response.headers.get("Content-Disposition")) ?? fallbackName;
    saveBlob(blob, name);
    return name;
}

/**
 * Hands content to the browser to save through a temporary link. The object address is made only now and let go
 * soon after, so nothing holds the content once the download started.
 * @param blob The content.
 * @param name The file name.
 */
export function saveBlob(blob: Blob, name: string): void {
    const href = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = href;
    link.download = name;
    link.hidden = true;
    document.body.append(link);
    link.click();
    link.remove();
    // The browser reads the object address when the download starts; let it go a little later.
    setTimeout(() => URL.revokeObjectURL(href), 60_000);
}
