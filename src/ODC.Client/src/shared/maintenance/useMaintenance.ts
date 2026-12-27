import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import type { MaintenancePhase, MaintenanceWindowNoticeDto } from "@/shared/api/schema";
import { momentOf, untilNextChange, type MaintenanceMoment } from "./phase";
import { browserNow, maintenanceStatusQuery, serverTime, unknownState, type MaintenanceState } from "./status";

/**
 * The announced or running window as everybody sees it.
 */
export type MaintenanceWindowNotice = MaintenanceWindowNoticeDto;

/**
 * What {@link useMaintenanceClock} tells.
 */
export interface MaintenanceClock extends MaintenanceMoment {
    /** The last answer of the server. */
    readonly state: MaintenanceState;
    /** Whether the server has answered at all. */
    readonly known: boolean;
    /** The server's time the moment was worked out for. */
    readonly now: Date;
}

/** The longest wait of the timer, in milliseconds: a longer one is waited for in parts (a browser cannot count further). */
const longestWait = 6 * 60 * 60_000;

/** What the timer adds, in milliseconds: it must not wake a moment too early. */
const margin = 20;

/**
 * Where the maintenance stands, by the server's clock. The component renders again only when something it shows changes: an
 * answer comes, a minute of the last hour passes, the window begins or its planned end comes.
 * @returns The moment with the answer it was worked out from.
 */
export function useMaintenanceClock(): MaintenanceClock {
    const { data } = useQuery(maintenanceStatusQuery);
    const [clock, setClock] = useState(browserNow);
    const state = data ?? unknownState;
    const offset = state.clockOffset ?? 0;
    const now = Math.max(clock + offset, Date.parse(state.now));
    const wait = untilNextChange(state, now);

    useEffect(() => {
        if (wait === null) {
            return;
        }

        const left = Math.min(Math.max(now + wait - (browserNow() + offset), 0), longestWait);
        const timer = setTimeout(() => setClock(browserNow()), left + margin);
        return () => clearTimeout(timer);
    }, [now, wait, offset]);

    return { ...momentOf(state, now), state, known: data !== undefined, now: new Date(now) };
}

/**
 * The cabinet's maintenance as a page needs it.
 */
export interface Maintenance {
    /** Where the cabinet stands. */
    readonly phase: MaintenancePhase;
    /** The announced or running window. */
    readonly window: MaintenanceWindowNotice | null;
    /** Whether the signed-in person may manage the maintenance. */
    readonly canManage: boolean;
    /** Whether this sign-in works in spite of the maintenance. */
    readonly bypass: boolean;
    /** Whether the window goes on after its planned end. */
    readonly overrun: boolean;
    /** The server's time now. */
    readonly serverNow: () => Date;
}

/**
 * The cabinet's maintenance: the phase follows the times of the window and the server's clock between two answers.
 * @returns The maintenance.
 */
export function useMaintenance(): Maintenance {
    const { phase, window, overrun, state } = useMaintenanceClock();
    return {
        phase,
        window,
        overrun,
        canManage: state.canManage,
        bypass: state.bypass,
        serverNow: () => new Date(serverTime(state)),
    };
}
