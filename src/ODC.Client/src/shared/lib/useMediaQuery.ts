import { useSyncExternalStore } from "react";

/**
 * Follows a media query.
 * @param query The query, as CSS writes it (`(max-width: 47.99rem)`).
 * @returns Whether it holds now.
 */
export function useMediaQuery(query: string): boolean {
    return useSyncExternalStore(
        (changed) => {
            const list = window.matchMedia(query);
            list.addEventListener("change", changed);
            return () => list.removeEventListener("change", changed);
        },
        () => window.matchMedia(query).matches,
        () => false,
    );
}
