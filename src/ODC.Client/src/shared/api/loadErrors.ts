import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { isCancelledError, QueryCache } from "@tanstack/react-query";
import { toast } from "@/shared/ui/Toast";
import { closedCode } from "./maintenance";
import { ApiError, endsSignIn, isMaintenanceRefusal, withSupportCode } from "./problem";

/**
 * How a query reports a failed load: `toast` (the default) shows the reason as a toast; `refusal-is-content` does the
 * same except for an answer the server refused with on purpose (`isRefusal`: not found, not yours, cannot be changed), which
 * the page shows as its own state; `quiet` leaves the failure to the page (the sign-in context, whose failure is the
 * route error page).
 */
export type LoadErrorMode = "toast" | "refusal-is-content" | "quiet";

/**
 * The `meta` of the queries (registered with TanStack Query below).
 */
export type QueryMeta = {
    /** How a failed load is reported. */
    readonly loadErrors?: LoadErrorMode;
};

declare module "@tanstack/react-query" {
    interface Register {
        queryMeta: QueryMeta;
    }
}

/** The message when the server could not be reached at all. */
const unreachable = msg`Не вдалося зв'язатися з сервером. Перевірте з'єднання й спробуйте ще раз.`;

/** The message when the server failed without saying why. */
const failed = msg`Не вдалося завантажити дані. Спробуйте ще раз.`;

/**
 * Tells whether the server refused on purpose (the item does not exist, is not the user's, cannot be used now) rather
 * than failed. A 401 is not a refusal: it ends the sign-in or asks to sign in again. Neither is a limit of requests (429)
 * nor a request that took too long (408): they say nothing of the item, and a page that took them for "not found" lost its
 * open form with what was typed (review R11-E03).
 * @param error The error of a query.
 * @returns True for 4xx answers other than 401, 408 and 429.
 */
export function isRefusal(error: unknown): error is ApiError {
    return error instanceof ApiError && error.status >= 400 && error.status < 500 && ![401, 408, 429].includes(error.status);
}

/**
 * Tells whether the server says that an item is gone or out of reach now (403, 404, 410). Only such an answer takes away
 * what a page already shows: after a reload that failed for another reason (no connection, a busy server, a limit) the
 * loaded data stays, and the reason is a toast.
 * @param error The error of a query.
 * @returns True when nothing of the item may be shown any more.
 */
export function isGone(error: unknown): boolean {
    return error instanceof ApiError && (error.status === 403 || error.status === 404 || error.status === 410);
}

/**
 * The text of a failed load: the server's own message when it sent one, else what went wrong in general.
 * @param error The error of a query.
 * @returns The translated text.
 */
export function loadErrorMessage(error: unknown): string {
    if (error instanceof ApiError) {
        return error.detail ? withSupportCode(error, error.detail) : i18n._(failed);
    }

    return i18n._(isNetworkFailure(error) ? unreachable : failed);
}

/**
 * The messages with which `fetch` rejects when no answer came at all (Chrome, Firefox, Safari, Node's undici); the
 * script's own mistakes are TypeErrors too, so the message decides.
 */
const networkFailure =
    /failed to fetch|network error|networkerror|load failed|fetch failed|network request failed|network connection was lost/i;

/**
 * Tells whether a request failed because nothing answered (no connection, a dropped connection, a server that is down),
 * as opposed to an answer the page could not use or a mistake in the page itself.
 * @param error What a query threw.
 * @returns True for the rejection of `fetch`.
 */
export function isNetworkFailure(error: unknown): boolean {
    if (error instanceof DOMException) {
        return error.name === "NetworkError";
    }

    return error instanceof TypeError && networkFailure.test(error.message);
}

/**
 * Tells whether nobody knows what became of a change: the connection broke, or the proxy gave no answer of the application
 * (502, 504, its own 503 `unavailable`). The server may have made the change all the same, so making it again may make it
 * twice (review R11-E07).
 * @param error What the change threw.
 * @returns True when the change may have been made.
 */
export function mayHaveBeenMade(error: unknown): boolean {
    if (!(error instanceof ApiError)) {
        return isNetworkFailure(error);
    }

    return error.status === 502 || error.status === 504 || (error.status === 503 && error.code === "unavailable");
}

/**
 * Reports a failed load as a toast. A 401 that ended the sign-in is skipped: the API client already leads to the
 * sign-in page (a 401 of a sign-in step carries its own message and is shown). So is a load refused because the cabinet is
 * closed for maintenance: the page says so once, and loads again when it is over.
 * @param error The error of the query.
 * @param meta The query's meta.
 */
export function reportLoadError(error: unknown, meta: QueryMeta | undefined): void {
    const mode = meta?.loadErrors ?? "toast";
    if (mode === "quiet" || isCancelledError(error) || (error instanceof ApiError && endsSignIn(error.status, error.path))) {
        return;
    }

    if (isMaintenanceRefusal(error) && error.code === closedCode) {
        return;
    }

    if (mode === "refusal-is-content" && isRefusal(error)) {
        return;
    }

    toast(loadErrorMessage(error), { tone: "error" });
}

/**
 * The query cache of the application: every query that fails (after its retries) is reported once as a toast, so
 * pages keep their frame instead of showing an error block.
 * @returns The cache.
 */
export function createQueryCache(): QueryCache {
    return new QueryCache({ onError: (error, query) => reportLoadError(error, query.meta) });
}
