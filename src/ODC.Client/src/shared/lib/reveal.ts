import { useEffect, useRef, type RefObject } from "react";
import { scrollBehavior } from "./motion";

/**
 * Brings the start of what an action has just shown into view, so nobody scrolls by hand to the answer of the button they
 * pressed. Moves nothing while the start is already in sight and what follows fits, or begins in the upper part of the
 * window. Works in a dialog that scrolls as on the page: the space of the fixed bars comes from `scroll-padding` of the
 * page (global.module.css).
 * @param element What appeared (nothing happens without it).
 */
export function revealTop(element: HTMLElement | null | undefined): void {
    if (!element) {
        return;
    }

    const root = document.documentElement;
    const dialog = element.closest("dialog")?.getBoundingClientRect();
    const top = dialog?.top ?? (Number.parseFloat(getComputedStyle(root).scrollPaddingTop) || 0);
    const bottom = dialog?.bottom ?? root.clientHeight;
    const rect = element.getBoundingClientRect();
    const starts = rect.top >= top;
    const fits = rect.bottom <= bottom || rect.top <= top + (bottom - top) / 3;
    if (!starts || !fits) {
        element.scrollIntoView({ block: "start", behavior: scrollBehavior() });
    }
}

/**
 * Brings an element into view (see {@link revealTop}) each time a state shows something new in it: the result of a
 * check, the next step of a flow. Not when the page opens: the router decides where that starts.
 * @param shown What is shown; nothing moves when it becomes empty.
 * @returns The ref of the element.
 */
export function useReveal<T extends HTMLElement = HTMLDivElement>(shown: unknown): RefObject<T | null> {
    const element = useRef<T>(null);
    const last = useRef(shown);
    useEffect(() => {
        if (last.current !== shown) {
            last.current = shown;
            if (shown) {
                revealTop(element.current);
            }
        }
    }, [shown]);
    return element;
}
