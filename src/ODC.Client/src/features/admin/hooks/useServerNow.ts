import { useEffect, useEffectEvent, useState } from "react";

/** How often the shown time moves (ms): the page counts in minutes. */
const tickInterval = 10_000;

/**
 * The server's time as a value that moves by itself, so a page may count from it while it renders.
 * @param serverNow The server's clock.
 * @param known Changes when an answer of the server may have corrected the clock: the time is then read at once.
 * @returns The time.
 */
export function useServerNow(serverNow: () => Date, known: string): Date {
    const [now, setNow] = useState(serverNow);
    const tick = useEffectEvent(() => setNow(serverNow()));

    useEffect(() => {
        const first = window.setTimeout(() => tick(), 0);
        const timer = window.setInterval(() => tick(), tickInterval);
        return () => {
            window.clearTimeout(first);
            window.clearInterval(timer);
        };
    }, [known]);

    return now;
}
