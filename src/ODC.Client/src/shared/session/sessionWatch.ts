import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { SessionDto } from "@/shared/api/schema";

/**
 * How long before an idle sign-in ends the person is asked whether they are still here.
 */
export const idleWarning = 2 * 60_000;

/**
 * How long before the longest time after a sign-in runs out the person is told: nothing moves that end, so there must be
 * time to save the work.
 */
export const lastWarning = 5 * 60_000;

/**
 * How often the server hears at most that the person is at work.
 */
export const reportInterval = 2 * 60_000;

/**
 * The pause before a failed request is made again.
 */
const retryPause = 30_000;

/**
 * How long after the expected end the server is asked whether it came.
 */
const grace = 1000;

/**
 * The longest report the server takes: a day.
 */
const longestAgo = 86_400;

/**
 * The channel over which the tabs of this browser share what they learn of the sign-in: here its end, in `identity.ts` whose
 * it is.
 */
export const sessionChannel = "odc-session";

/**
 * What a person does with a page. Scrolling is not listed: a page also scrolls by itself, and the wheel, a finger and the
 * keys that scroll are.
 */
const activityEvents = ["pointerdown", "keydown", "wheel", "touchstart", "input"] as const;

/**
 * When the sign-in of this browser ends.
 */
export interface SessionEnd {
    /** The moment, by this computer's clock. */
    readonly at: number;
    /** Whether the person's activity moves it. */
    readonly canExtend: boolean;
}

/**
 * A running watch.
 */
export interface SessionWatchHandle {
    /** The person said they are still here. */
    readonly stay: () => void;
    /** Ends the watch. */
    readonly stop: () => void;
}

/**
 * Tells whether a message of another tab is an end of the sign-in.
 * @param value The message.
 * @returns True when it is.
 */
function isSessionEnd(value: unknown): value is SessionEnd {
    return (
        typeof value === "object" &&
        value !== null &&
        "at" in value &&
        typeof value.at === "number" &&
        "canExtend" in value &&
        typeof value.canExtend === "boolean"
    );
}

/**
 * Watches how long the sign-in still lasts. The server ends it after an hour without the person's activity, and only this
 * report counts as such: what an open page sends by itself (the live connection, a list read again) does not. The pointer
 * and the keyboard are reported at most every two minutes, the last use always; shortly before the end the caller is told,
 * and right after it the server is asked, whose 401 leads to the sign-in page like any other. The tabs share what they
 * learn, so one where nobody works does not warn while the person works in another.
 * @param show Called with the end that is near, and with null once it no longer is.
 * @returns The watch.
 */
export function watchSession(show: (end: SessionEnd | null) => void): SessionWatchHandle {
    const channel = typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(sessionChannel);
    let stopped = false;
    let end: SessionEnd | null = null;
    // Counts what was learned, so an answer that was overtaken by a newer one says nothing.
    let learned = 0;
    let warned = false;
    let askTimer: ReturnType<typeof setTimeout> | undefined;
    let nextAsk = 0;
    let reportTimer: ReturnType<typeof setTimeout> | undefined;
    let nextReport = 0;
    let sending = false;
    let failing = false;
    let active = 0;
    let reported = 0;
    let pointer = "";

    /**
     * The moment the person is to be warned of an end.
     * @param of The end.
     * @returns The moment.
     */
    function warningOf(of: SessionEnd): number {
        return of.at - (of.canExtend ? idleWarning : lastWarning);
    }

    /**
     * Asks the server at a moment.
     * @param moment The moment.
     */
    function askAt(moment: number): void {
        clearTimeout(askTimer);
        nextAsk = moment;
        askTimer = setTimeout(() => void ask(), Math.max(0, moment - Date.now()));
    }

    /**
     * Takes a new end over: warns of it or withdraws the warning, and plans the next question.
     * @param next The end.
     */
    function take(next: SessionEnd): void {
        end = next;
        learned++;
        const near = Date.now() >= warningOf(next);
        if (near || warned) {
            show(near ? next : null);
        }

        warned = near;
        askAt(near ? next.at + grace : warningOf(next));
    }

    /**
     * Takes the server's answer over and shares it with the other tabs.
     * @param session The answer.
     */
    function learn(session: SessionDto): void {
        const next = { at: Date.now() + session.secondsLeft * 1000, canExtend: session.canExtend };
        channel?.postMessage(next);
        take(next);
    }

    /**
     * Asks the server how long the sign-in lasts; asking does not prolong it. A failure decides nothing (a 401 has already
     * led to the sign-in page): the question is repeated.
     * @returns A promise of the end of the question.
     */
    async function ask(): Promise<void> {
        const before = learned;
        // Until the answer: the page shown again must not ask a second time.
        askAt(Date.now() + retryPause);
        try {
            const session = await unwrap(api.GET("/api/v1/auth/session"));
            if (!stopped && before === learned) {
                learn(session);
            }
        } catch {
            // Asked again in half a minute.
        }
    }

    /**
     * Plans a report when there is something to tell and nothing is on its way.
     */
    function planReport(): void {
        if (stopped || sending || active <= reported || end?.canExtend === false) {
            return;
        }

        clearTimeout(reportTimer);
        reportTimer = setTimeout(() => void report(), Math.max(0, nextReport - Date.now()));
    }

    /**
     * Tells the server when the person last did something.
     * @returns A promise of the end of the report.
     */
    async function report(): Promise<void> {
        const moment = active;
        const secondsAgo = Math.min(longestAgo, Math.max(0, Math.round((Date.now() - moment) / 1000)));
        sending = true;
        nextReport = Date.now() + reportInterval;
        try {
            const session = await unwrap(api.PUT("/api/v1/auth/session/activity", { body: { secondsAgo } }));
            reported = moment;
            failing = false;
            if (!stopped) {
                learn(session);
            }
        } catch {
            failing = true;
            nextReport = Date.now() + retryPause;
        } finally {
            sending = false;
            planReport();
        }
    }

    /**
     * Notes that the person did something. Somebody back in front of a warning is heard at once.
     */
    function note(): void {
        active = Date.now();
        if (warned && !failing) {
            nextReport = 0;
        }

        planReport();
    }

    /**
     * Notes a movement of the pointer; one the page makes by moving under a still pointer is none.
     * @param event The event.
     */
    function noteMove(event: PointerEvent): void {
        const position = `${String(event.screenX)},${String(event.screenY)}`;
        if (pointer && position !== pointer) {
            note();
        }

        pointer = position;
    }

    /**
     * Asks at once on a page shown again after the planned moment: a sleeping computer and a hidden tab hold the timers.
     */
    function onVisible(): void {
        if (document.visibilityState === "visible" && Date.now() >= nextAsk) {
            void ask();
        }
    }

    /**
     * Takes over what another tab learned.
     * @param event The message.
     */
    function onShared(event: MessageEvent<unknown>): void {
        if (!stopped && isSessionEnd(event.data)) {
            take(event.data);
        }
    }

    const listening = { capture: true, passive: true };
    activityEvents.forEach((name) => window.addEventListener(name, note, listening));
    window.addEventListener("pointermove", noteMove, listening);
    document.addEventListener("visibilitychange", onVisible);
    channel?.addEventListener("message", onShared);
    void ask();

    return {
        stay: () => {
            failing = false;
            active = Date.now();
            nextReport = 0;
            planReport();
        },
        stop: () => {
            stopped = true;
            clearTimeout(askTimer);
            clearTimeout(reportTimer);
            activityEvents.forEach((name) => window.removeEventListener(name, note, listening));
            window.removeEventListener("pointermove", noteMove, listening);
            document.removeEventListener("visibilitychange", onVisible);
            channel?.close();
        },
    };
}
