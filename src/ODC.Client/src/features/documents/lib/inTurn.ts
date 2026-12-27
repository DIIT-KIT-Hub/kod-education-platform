import { ApiError, isMaintenanceRefusal } from "@/shared/api/problem";

/** The longest pause after an answer that asks to come back later, in milliseconds. */
const longestPause = 10_000;

/** How often a pause looks whether it was stopped, in milliseconds. */
const pauseStep = 200;

/**
 * How far the work on a document went.
 */
export interface Progress {
    /** Waiting for its turn, under way, done or refused. */
    readonly state: "waiting" | "running" | "done" | "refused";
    /** Why it was refused. */
    readonly message?: string;
}

/**
 * How {@link inTurn} treats the documents.
 */
export interface InTurnOptions {
    /** Does the work on one document; a failure is that document's alone. */
    readonly work: (id: string) => Promise<void>;
    /** Told of every change. */
    readonly onProgress: (id: string, progress: Progress) => void;
    /** The words for a failure. */
    readonly describe: (failure: unknown) => string;
    /** Whether a failure stops everything: it is nobody's refusal of one document. */
    readonly endsAll: (failure: unknown) => boolean;
    /** Whether the person asked to stop, or left. */
    readonly stopped: () => boolean;
}

/**
 * Tells whether a failure is the server's refusal of one document. Anything else — an ended sign-in, no connection, the
 * cabinet's maintenance — would meet every other document too.
 * @param failure The failure.
 * @returns Whether the next document may follow.
 */
export function isRefusalOfOne(failure: unknown): boolean {
    return failure instanceof ApiError && failure.status !== 401 && !isMaintenanceRefusal(failure);
}

/**
 * Works on documents strictly one after another: the server lets a person sign or decide on one at a time. A failure is
 * kept with its document and the next one follows; nothing is tried again by itself. After a refusal that names when to
 * come back (429, 503) the next document waits that long, at most ten seconds.
 * @param ids The documents.
 * @param options The work and what is told of it.
 * @returns The failure that stopped everything (null when there was none) and the documents that were done.
 */
export async function inTurn(
    ids: readonly string[],
    { work, onProgress, describe, endsAll, stopped }: InTurnOptions,
): Promise<{ readonly ended: unknown; readonly done: readonly string[] }> {
    const done: string[] = [];
    for (const [index, id] of ids.entries()) {
        if (stopped()) {
            break;
        }

        onProgress(id, { state: "running" });
        try {
            await work(id);
            done.push(id);
            onProgress(id, { state: "done" });
        } catch (failure) {
            onProgress(id, { state: "refused", message: describe(failure) });
            if (endsAll(failure)) {
                return { ended: failure, done };
            }

            if (index < ids.length - 1) {
                await pause(failure instanceof ApiError ? (failure.retryAfter ?? 0) : 0, stopped);
            }
        }
    }

    return { ended: null, done };
}

/**
 * Waits before the next document.
 * @param asked How long the server asked to wait, in milliseconds.
 * @param stopped Whether the person asked to stop.
 */
async function pause(asked: number, stopped: () => boolean): Promise<void> {
    for (let left = Math.min(asked, longestPause); left > 0 && !stopped(); left -= pauseStep) {
        await new Promise((resolve) => setTimeout(resolve, Math.min(left, pauseStep)));
    }
}
