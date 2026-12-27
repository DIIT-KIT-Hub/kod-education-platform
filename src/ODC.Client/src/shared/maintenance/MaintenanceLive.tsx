import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { holdLive, useLiveEvent } from "@/shared/realtime/live";
import { checkSoon, maintenanceStatusQuery, randomPause } from "./status";
import { useMaintenanceClock } from "./useMaintenance";

/** The longest random pause before the connection starts again after the cabinet opened, in milliseconds. */
const longestReturnPause = 5000;

/**
 * Hears of a change of the maintenance over the live connection, which only the signed-in pages have (imported by itself, so
 * the sign-in page does not load the connection's library), and holds that connection back while the cabinet is closed to the
 * person: the server would refuse it. It stands before everything else that listens, so its effect runs first. Renders
 * nothing.
 * @returns Nothing.
 */
export function MaintenanceLive() {
    const queryClient = useQueryClient();
    const { phase, state } = useMaintenanceClock();
    const { isFetched } = useQuery(maintenanceStatusQuery);
    const wasClosed = useRef(false);
    const closed = phase === "Full" && !state.bypass;
    // Until the server said where the cabinet stands, a start may be refused; a server that does not answer holds nothing.
    const hold = closed || !isFetched;

    useEffect(() => {
        if (closed) {
            wasClosed.current = true;
        }

        if (hold) {
            holdLive(true);
            return;
        }

        const pause = wasClosed.current ? randomPause(longestReturnPause) : 0;
        wasClosed.current = false;
        holdLive(false, pause);
    }, [hold, closed]);
    useEffect(() => () => holdLive(false), []);

    /**
     * Asks for the state after a moment of its own; also when the connection came back, since a message may have been missed.
     */
    const check = () => checkSoon(queryClient);
    useLiveEvent("MaintenanceChanged", check, check);
    return null;
}
