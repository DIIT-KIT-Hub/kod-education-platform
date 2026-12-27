import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import type { MaintenanceRefusal } from "@/shared/api/maintenance";
import { unwrap } from "@/shared/api/problem";
import type { MaintenanceStatusDto } from "@/shared/api/schema";
import { momentOf } from "./phase";

/**
 * The query keys of the cabinet's maintenance.
 */
export const maintenanceKeys = {
    /** Everything about the maintenance. */
    all: ["maintenance"] as const,
    /** What every page shows of it. */
    status: ["maintenance", "status"] as const,
};

/**
 * The last answer about the maintenance, with what the page noted as it came.
 */
export type MaintenanceState = MaintenanceStatusDto & {
    /** How far the server's clock is ahead of the browser's, in milliseconds. */
    readonly clockOffset?: number | undefined;
    /** When the server last wanted to be asked again, in milliseconds. */
    readonly retryAfter?: number | undefined;
};

/** The state before the first answer: the cabinet works as usual until somebody says otherwise. */
export const unknownState: MaintenanceState = {
    now: new Date(0).toISOString(),
    phase: "None",
    window: null,
    canManage: false,
    bypass: false,
};

/** The longest random pause before the page asks again after it heard of a change, in milliseconds. */
export const longestCheckPause = 3000;

/**
 * The browser's time.
 * @returns The time in milliseconds.
 */
export function browserNow(): number {
    return Date.now();
}

/**
 * The server's time.
 * @param state The last answer.
 * @returns The time in milliseconds.
 */
export function serverTime(state: MaintenanceState): number {
    return Date.now() + (state.clockOffset ?? 0);
}

/**
 * A pause that differs from page to page, so that a thousand of them do not ask in the same moment.
 * @param longest The longest one, in milliseconds.
 * @returns The pause in milliseconds.
 */
export function randomPause(longest: number): number {
    return Math.random() * longest;
}

/**
 * Notes with an answer how far the server's clock is ahead.
 * @param status The answer.
 * @param retryAfter When the server last wanted to be asked again, in milliseconds.
 * @returns The state to keep.
 */
function noted(status: MaintenanceStatusDto, retryAfter: number | undefined): MaintenanceState {
    return { ...status, clockOffset: Date.parse(status.now) - Date.now(), retryAfter };
}

/**
 * The state of the cabinet's maintenance. A failed request keeps the last answer and is nobody's error: the next one comes
 * within a minute (`MaintenanceSync`).
 */
export const maintenanceStatusQuery = queryOptions({
    queryKey: maintenanceKeys.status,
    queryFn: async ({ signal, client }): Promise<MaintenanceState> => {
        const status = await unwrap(api.GET("/api/v1/maintenance", { signal }));
        const known = client.getQueryData<MaintenanceState>(maintenanceKeys.status);
        return noted(status, status.phase === "Full" ? known?.retryAfter : undefined);
    },
    staleTime: 30_000,
    retry: false,
    meta: { loadErrors: "quiet" },
});

/**
 * Asks for the state at once; a request already on its way is waited for instead.
 * @param queryClient The query client.
 * @param anew Whether to give up the request on its way: its answer would be about somebody else.
 */
export async function checkNow(queryClient: QueryClient, anew = false): Promise<void> {
    await queryClient.refetchQueries({ queryKey: maintenanceKeys.status, exact: true }, { cancelRefetch: anew });
}

/**
 * The check that waits for its random pause.
 */
let pendingCheck: ReturnType<typeof setTimeout> | undefined;

/**
 * Asks for the state after a short random pause; what is heard meanwhile is answered by the same request.
 * @param queryClient The query client.
 */
export function checkSoon(queryClient: QueryClient): void {
    pendingCheck ??= setTimeout(() => {
        pendingCheck = undefined;
        void checkNow(queryClient);
    }, randomPause(longestCheckPause));
}

/**
 * Forgets the check that waits (the page goes away).
 */
export function cancelCheck(): void {
    clearTimeout(pendingCheck);
    pendingCheck = undefined;
}

/**
 * Takes the state from a refusal, so the page shows it without asking. Whoever is refused has no bypass (any more).
 * @param queryClient The query client.
 * @param refusal The refusal.
 */
export function takeRefusal(queryClient: QueryClient, { closed, notice, retryAfter }: MaintenanceRefusal): void {
    const known = queryClient.getQueryData<MaintenanceState>(maintenanceKeys.status);
    const canManage = known?.canManage ?? false;
    if (notice) {
        // An answer that was long on its way says less than what is known since.
        if (known && Date.parse(notice.now) < Date.parse(known.now)) {
            return;
        }

        const { now, phase, window } = notice;
        queryClient.setQueryData<MaintenanceState>(
            maintenanceKeys.status,
            noted({ now, phase, window, canManage, bypass: false }, retryAfter ?? known?.retryAfter),
        );
        if (!known || known.bypass) {
            // The refusal does not say whether the person manages the maintenance, nor why their bypass is gone.
            void checkNow(queryClient);
        }
    } else if (closed) {
        // The proxy answers for a server that is stopped: only that the cabinet is closed is known.
        const at = serverTime(known ?? unknownState);
        const window = known && momentOf(known, at).phase === "Full" ? known.window : null;
        queryClient.setQueryData<MaintenanceState>(maintenanceKeys.status, {
            now: new Date(at).toISOString(),
            phase: "Full",
            window,
            canManage,
            bypass: false,
            clockOffset: known?.clockOffset,
            retryAfter: retryAfter ?? known?.retryAfter,
        });
    }
}

/** How often a page asks while the cabinet works, in milliseconds. */
const usualPeriod = 60_000;

/** How often it asks while the cabinet is closed and the server named no time, in milliseconds. */
const closedPeriod = 30_000;

/** The bounds of what the server may ask for while the cabinet is closed, in milliseconds. */
const [shortestPeriod, longestPeriod] = [15_000, 120_000];

/**
 * How often a page asks for the state.
 * @param state The last answer.
 * @param share The page's own place among all pages, 0–1: it keeps them from asking together.
 * @returns The period in milliseconds.
 */
export function pollPeriod(state: MaintenanceState | undefined, share: number): number {
    if (!state || state.bypass || momentOf(state, serverTime(state)).phase !== "Full") {
        return usualPeriod + (share * 2 - 1) * 10_000;
    }

    const asked = Math.min(Math.max(state.retryAfter ?? closedPeriod, shortestPeriod), longestPeriod);
    return asked * (1 + share / 4);
}
