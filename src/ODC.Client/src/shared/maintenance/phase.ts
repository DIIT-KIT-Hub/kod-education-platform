import type { MaintenancePhase, MaintenanceStatusDto, MaintenanceWindowNoticeDto } from "@/shared/api/schema";

/** A minute, in milliseconds. */
const minute = 60_000;

/** From when before the start the banner counts the minutes and cannot be hidden, in milliseconds. */
const near = 60 * minute;

/**
 * Where the cabinet's maintenance stands at a moment.
 */
export interface MaintenanceMoment {
    /** The phase. */
    readonly phase: MaintenancePhase;
    /** The announced or running window. */
    readonly window: MaintenanceWindowNoticeDto | null;
    /** Whether the window goes on after its planned end. */
    readonly overrun: boolean;
    /** The whole minutes left before the start, the one under way counted; null unless the window is only announced. */
    readonly minutesLeft: number | null;
}

/**
 * Works out where the maintenance stands from the times of its window: between two answers of the server the page knows by
 * itself that a window began, or ended by itself. A planned end alone ends nothing.
 * @param status The last answer of the server.
 * @param now The server's time, in milliseconds.
 * @returns The moment.
 */
export function momentOf(status: Pick<MaintenanceStatusDto, "phase" | "window">, now: number): MaintenanceMoment {
    const { window } = status;
    if (!window) {
        // Closed without a window: the proxy answered for a server that is stopped.
        return { phase: status.phase, window: null, overrun: false, minutesLeft: null };
    }

    const left = Date.parse(window.startsAt) - now;
    if (left > 0) {
        return { phase: "Announced", window, overrun: false, minutesLeft: Math.ceil(left / minute) };
    }

    const ended = now >= Date.parse(window.endsAt);
    if (ended && window.endsAutomatically) {
        return { phase: "None", window: null, overrun: false, minutesLeft: null };
    }

    return { phase: window.mode, window: { ...window, overrun: ended }, overrun: ended, minutesLeft: null };
}

/**
 * Tells whether an announced window is so near that everybody should finish their work.
 * @param minutesLeft The minutes before the start.
 * @returns True within the last hour.
 */
export function isNear(minutesLeft: number): boolean {
    return minutesLeft * minute <= near;
}

/**
 * When what a page shows changes next by the clock alone: the last hour begins, a minute of it passes, the window begins or
 * its planned end comes.
 * @param status The last answer of the server.
 * @param now The server's time, in milliseconds.
 * @returns The time until then in milliseconds, or null when nothing more changes by itself.
 */
export function untilNextChange(status: Pick<MaintenanceStatusDto, "window">, now: number): number | null {
    const { window } = status;
    if (!window) {
        return null;
    }

    const left = Date.parse(window.startsAt) - now;
    if (left > near) {
        return left - near;
    }

    if (left > 0) {
        return left - (Math.ceil(left / minute) - 1) * minute;
    }

    const toEnd = Date.parse(window.endsAt) - now;
    return toEnd > 0 ? toEnd : null;
}

/** How many minutes before the start a screen reader is told of it. */
const thresholds = [60, 15, 5, 2];

/**
 * What was known at a moment, for telling what has changed since.
 */
export interface MaintenanceMark {
    /** Whether the server has answered at all. */
    readonly known: boolean;
    /** The phase. */
    readonly phase: MaintenancePhase;
    /** The minutes left before the start. */
    readonly minutesLeft: number | null;
}

/**
 * Tells what a screen reader is told of when time passes: a new phase, or a threshold before the start. The minutes between
 * them are only shown.
 * @param before What was known before.
 * @param after What is known now.
 * @returns `phase`, `minutes`, or null when there is nothing to tell.
 */
export function announcementOf(before: MaintenanceMark, after: MaintenanceMark): "phase" | "minutes" | null {
    if (!before.known || !after.known) {
        return null;
    }

    const { minutesLeft: earlier } = before;
    const { minutesLeft: left } = after;
    if (before.phase !== after.phase) {
        return "phase";
    }

    return earlier !== null && left !== null && thresholds.some((at) => earlier > at && left <= at) ? "minutes" : null;
}
