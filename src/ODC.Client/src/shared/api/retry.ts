import { ApiError, isMaintenanceRefusal } from "@/shared/api/problem";

/**
 * The longest time the server may ask for (`Retry-After`) that a load waits by itself, in milliseconds: a page that would
 * wait longer shows the refusal instead, and the person decides when to try again.
 */
const longestWait = 10_000;

/**
 * Tells whether a failed load is asked for again. What the server refused on purpose (4xx) is not, but for a limit of
 * requests (429) that soon has room again; nor is anything the server wants to be left alone with for longer, or refuses
 * during a maintenance (the page asks for the maintenance itself and loads everything again when it is over).
 * @param failures The failures so far.
 * @param error The failure.
 * @returns True to ask again.
 */
export function retryLoad(failures: number, error: unknown): boolean {
    if (failures >= 2 || isMaintenanceRefusal(error)) {
        return false;
    }

    if (!(error instanceof ApiError)) {
        return true;
    }

    const wait = error.retryAfter;
    return wait === undefined ? error.status >= 500 : (error.status === 429 || error.status >= 500) && wait <= longestWait;
}

/**
 * The pause before a load is asked for again: the time the server named, else one that doubles from a second. A little is
 * added to the server's time, so the loads of one page do not all come back in the same moment.
 * @param failures The failures so far.
 * @param error The failure.
 * @returns The pause in milliseconds.
 */
export function retryPause(failures: number, error: unknown): number {
    return error instanceof ApiError && error.retryAfter !== undefined ? error.retryAfter + Math.random() * 1000 : 1000 * 2 ** failures;
}
