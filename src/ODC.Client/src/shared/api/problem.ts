import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { closedCode, isMaintenanceCode, noticeOf, readOnlyCode, reportMaintenanceRefusal, type MaintenanceNotice } from "./maintenance";

/** The message of a refusal the proxy sent while the server is stopped: its own text knows no language. */
const closedMessage = msg`Кабінет на обслуговуванні. Введене залишилося на сторінці: спробуйте ще раз, коли він запрацює.`;

/** The message of a change refused while the cabinet is read-only, when the server sent none. */
const readOnlyMessage = msg`Не збережено: кабінет зараз працює лише на читання. Введене залишилося на сторінці.`;

/**
 * An RFC 9457 problem returned by the API. `detail` is already in the user's language; `code` identifies the case
 * (e.g. `validation`, `locked_out`).
 */
export class ApiError extends Error {
    /**
     * Creates the error.
     * @param status The HTTP status.
     * @param code The application error code.
     * @param detail The message for the user.
     * @param path The API path that answered (empty when unknown).
     * @param traceId The trace identifier of the request (32 hexadecimal digits; empty when unknown): the key to its log
     * lines and audit entries on the server, which a person quotes to the support.
     * @param retryAfter When the server wants to be asked again (`Retry-After` of a 429 or 503), in milliseconds.
     * @param maintenance The state of the cabinet's maintenance, when that is why the server refused.
     */
    constructor(
        readonly status: number,
        readonly code: string,
        readonly detail: string,
        readonly path = "",
        readonly traceId = "",
        readonly retryAfter?: number,
        readonly maintenance?: MaintenanceNotice,
    ) {
        super(detail);
        this.name = "ApiError";
    }
}

/**
 * The shape of a problem response.
 */
interface ProblemBody {
    readonly status?: number;
    readonly title?: string;
    readonly detail?: string;
    readonly code?: string;
    readonly traceId?: string;
    readonly maintenance?: unknown;
}

/**
 * Reads the trace identifier of a problem: 32 hexadecimal digits, or the middle of a W3C `traceparent`.
 * @param value The `traceId` member of the problem.
 * @returns The identifier in lower case, or an empty string.
 */
export function traceIdOf(value: unknown): string {
    if (typeof value !== "string") {
        return "";
    }

    const match = /^(?:00-)?([0-9a-f]{32})(?:-[0-9a-f]{16}-[0-9a-f]{2})?$/i.exec(value.trim());
    return match?.[1]?.toLowerCase() ?? "";
}

/**
 * Reads the `Retry-After` header: seconds, or a date (a proxy may send one).
 * @param value The header.
 * @param now The current moment in milliseconds.
 * @returns The time to wait in milliseconds, or undefined when the server named none.
 */
export function retryAfterOf(value: string | null, now = Date.now()): number | undefined {
    if (value === null) {
        return undefined;
    }

    if (/^\d+$/.test(value.trim())) {
        return Number(value) * 1000;
    }

    const date = Date.parse(value);
    return Number.isNaN(date) ? undefined : Math.max(0, date - now);
}

/**
 * Narrows an unknown value to a problem body.
 * @param value The value.
 * @returns True when it looks like a problem.
 */
function isProblem(value: unknown): value is ProblemBody {
    return typeof value === "object" && value !== null && ("detail" in value || "title" in value);
}

/**
 * The result of an openapi-fetch call.
 */
interface FetchResult<T> {
    readonly data?: T;
    readonly error?: unknown;
    readonly response: Response;
}

/**
 * Returns the data of a successful call or throws an {@link ApiError}, so TanStack Query and forms see one error type.
 * @param result The openapi-fetch result.
 * @returns The data.
 */
export async function unwrap<T>(result: Promise<FetchResult<T>>): Promise<T> {
    const { data, error, response } = await result;
    if (response.ok) {
        return data as T;
    }

    const problem = isProblem(error) ? error : undefined;
    const code = problem?.code ?? problem?.title ?? String(response.status);
    const retryAfter = retryAfterOf(response.headers.get("Retry-After"));
    const notice = noticeOf(problem?.maintenance);
    if (response.status === 503 && isMaintenanceCode(code)) {
        reportMaintenanceRefusal({ closed: code === closedCode, notice, retryAfter });
    }

    throw new ApiError(
        response.status,
        code,
        maintenanceMessage(response.status, code, notice, problem?.detail) ??
            // Without a problem body (a proxy, a dropped connection) there is no message for the user: callers fall back.
            problem?.detail ??
            problem?.title ??
            "",
        response.url ? new URL(response.url).pathname : "",
        traceIdOf(problem?.traceId),
        retryAfter,
        notice,
    );
}

/**
 * The message of a refusal of the maintenance the server did not word for this person: every caller shows it like any other
 * message of the server, so none of them has to know of the maintenance.
 * @param status The HTTP status.
 * @param code The code.
 * @param notice The state the refusal carries.
 * @param detail The message that came with it.
 * @returns The message, or undefined when the one that came is right.
 */
function maintenanceMessage(
    status: number,
    code: string,
    notice: MaintenanceNotice | undefined,
    detail: string | undefined,
): string | undefined {
    if (status !== 503) {
        return undefined;
    }

    if (code === closedCode && (!notice || !detail)) {
        return i18n._(closedMessage);
    }

    return code === readOnlyCode && !detail ? i18n._(readOnlyMessage) : undefined;
}

/**
 * Tells whether the server refused because the cabinet is under maintenance: nothing is wrong, and asking again at once
 * changes nothing.
 * @param error What a call threw.
 * @returns True for both kinds of the maintenance.
 */
export function isMaintenanceRefusal(error: unknown): error is ApiError {
    return error instanceof ApiError && error.status === 503 && isMaintenanceCode(error.code);
}

/**
 * The message to show for a failed call: the server's own message when it sent one, else the given text.
 * @param error The caught error.
 * @param fallback The message for network failures and unexpected answers (already translated).
 * @returns The message.
 */
export function describeError(error: unknown, fallback: string): string {
    return error instanceof ApiError && error.detail ? withSupportCode(error, error.detail) : fallback;
}

/**
 * Adds the code of the request to the message of a failure of the server (5xx): the person quotes it to the support,
 * who finds the request's log lines and audit entries by it. A refusal (4xx, or the cabinet's maintenance) explains itself
 * and gets none.
 * @param error The failure.
 * @param message The message shown for it.
 * @returns The message, with the code when there is one to quote.
 */
export function withSupportCode(error: ApiError, message: string): string {
    const code = error.traceId;
    return error.status >= 500 && code && !isMaintenanceRefusal(error)
        ? `${message} ${i18n._(msg`Код запиту для підтримки: ${code}`)}`
        : message;
}

/**
 * Tells whether an answer ended the sign-in: a 401 outside the sign-in steps (`/api/v1/auth/*` answer 401 as part of
 * the flow, with a message; only `/api/v1/auth/session` and `/api/v1/auth/step-up` are about the sign-in that stands).
 * A visit of a person without an account (`/api/v1/external-signing/*`) ends with a 401 of its own, which says nothing of
 * the sign-in of the same browser. The API client then leads to the sign-in page, so nothing else needs to report it.
 * @param status The HTTP status.
 * @param path The API path (an organization's prefix `/o/{code}` is ignored).
 * @returns True when the sign-in ended.
 */
export function endsSignIn(status: number, path: string): boolean {
    const plain = path.replace(/^\/o\/[A-Za-z0-9_-]{1,32}(?=\/)/, "");
    if (plain.startsWith("/api/v1/external-signing/")) {
        return false;
    }

    return status === 401 && (!plain.startsWith("/api/v1/auth/") || /^\/api\/v1\/auth\/(session|step-up)(\/|$)/.test(plain));
}
