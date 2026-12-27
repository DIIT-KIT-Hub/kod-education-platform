import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { onMaintenanceRefusal } from "@/shared/api/maintenance";
import { useAuthContext } from "@/shared/session/session";
import { cancelCheck, checkNow, checkSoon, maintenanceStatusQuery, pollPeriod, randomPause, takeRefusal } from "./status";
import { useMaintenanceClock } from "./useMaintenance";

/** The longest random pause before a page loads its data again after the cabinet opened, in milliseconds. */
const longestReturnPause = 5000;

/**
 * Picks the page's own place among all pages, which keeps them from asking together.
 * @returns A number from 0 to 1.
 */
function ownShare(): number {
    return randomPause(1);
}

/**
 * Keeps the state of the maintenance current on every page: asks for it in turn, takes it from refusals, checks when a window
 * begins or ends by the clock, and loads everything again once the cabinet opened. Mounted once, by the root. Renders nothing.
 * @returns Nothing.
 */
export function MaintenanceSync() {
    const queryClient = useQueryClient();
    const [share] = useState(ownShare);
    const { phase, state } = useMaintenanceClock();
    const userId = useAuthContext().user?.id ?? null;
    const shownFor = useRef(userId);
    const wasClosed = useRef(false);
    const closed = phase === "Full" && !state.bypass;
    const told = state.phase;

    // In a hidden tab nothing is asked; one that becomes visible asks at once.
    useQuery({
        ...maintenanceStatusQuery,
        refetchInterval: (query) => pollPeriod(query.state.data, share),
        refetchOnWindowFocus: "always",
    });

    useEffect(() => onMaintenanceRefusal((refusal) => takeRefusal(queryClient, refusal)), [queryClient]);
    useEffect(() => cancelCheck, []);

    // The clock is ahead of the last answer: the window may have been moved or cancelled meanwhile.
    useEffect(() => {
        if (told !== phase) {
            checkSoon(queryClient);
        }
    }, [told, phase, queryClient]);

    // Who may manage the maintenance, or has the bypass, is a matter of the sign-in.
    useEffect(() => {
        if (shownFor.current !== userId) {
            shownFor.current = userId;
            void checkNow(queryClient, true);
        }
    }, [userId, queryClient]);

    useEffect(() => {
        if (closed) {
            wasClosed.current = true;
            return;
        }

        if (!wasClosed.current) {
            return;
        }

        wasClosed.current = false;
        const timer = setTimeout(() => void queryClient.invalidateQueries(), randomPause(longestReturnPause));
        return () => clearTimeout(timer);
    }, [closed, queryClient]);

    return null;
}
