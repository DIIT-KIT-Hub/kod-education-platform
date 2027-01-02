import { scrollBehavior } from "./motion";

/** The attribute a frame carries while its content goes on to the left of what is shown. */
export const moreBeforeAttribute = "data-more-before";

/** The attribute a frame carries while its content goes on to the right of what is shown. */
export const moreAfterAttribute = "data-more-after";

/** The custom property of the area that says how wide the columns that stay in place at its left side are together. */
export const staysBeforeProperty = "--stays-before";

/** The custom property of the area that says how wide the columns that stay in place at its right side are together. */
export const staysAfterProperty = "--stays-after";

/**
 * Whether the keyboard, not a press of the pointer, gave an element the focus.
 * @param element The element with the focus.
 * @returns True when the browser shows the focus on it.
 */
function cameByKeyboard(element: HTMLElement): boolean {
    try {
        return element.matches(":focus-visible");
    } catch {
        // A browser that does not know the selector.
        return false;
    }
}

/**
 * Follows an area that scrolls sideways (a table wider than its room) and says, on the element that frames it, on which
 * sides more is waiting, so the styles can draw an edge there. While the content does not fit, the area can also be
 * reached and scrolled from the keyboard: it takes the focus and is a named region (WCAG 2.1.1, 4.1.2); while everything
 * fits it is no stop of the Tab key. The attributes are set outside React: nothing is drawn again for them.
 * It also says, in two custom properties of the area, how much of each side the columns of a table that stay in place
 * take, and brings what the keyboard gave the focus into view beside them, not under them (WCAG 2.4.11): a browser scrolls
 * by itself only to what lies outside the area, and a cell under a column that stays lies inside it.
 * @param scroller The area that scrolls; its parent is the frame.
 * @param labelledBy The identifier of the element that names the area (the caption of the table).
 * @returns Stops following.
 */
export function watchScrollEdges(scroller: HTMLElement, labelledBy: string): () => void {
    const frame = scroller.parentElement;
    let stays = 0;

    /** Reads how far the area is scrolled and marks the frame and the area. */
    function update(): void {
        const hidden = scroller.scrollWidth - scroller.clientWidth;
        const overflows = hidden > 1;
        // A right-to-left page counts `scrollLeft` down from zero.
        const scrolled = Math.abs(scroller.scrollLeft);
        frame?.toggleAttribute(moreBeforeAttribute, overflows && scrolled > 1);
        frame?.toggleAttribute(moreAfterAttribute, overflows && scrolled < hidden - 1);
        if (overflows) {
            scroller.setAttribute("tabindex", "0");
            scroller.setAttribute("role", "region");
            scroller.setAttribute("aria-labelledby", labelledBy);
        } else {
            scroller.removeAttribute("tabindex");
            scroller.removeAttribute("role");
            scroller.removeAttribute("aria-labelledby");
        }
    }

    /** Measures the columns of a table that stay in place at the sides while the others scroll under them. */
    function measure(): void {
        let before = 0;
        let after = 0;
        for (const cell of scroller.querySelectorAll<HTMLElement>("thead > tr > th")) {
            const style = getComputedStyle(cell);
            if (style.position === "sticky") {
                observer?.observe(cell);
                const width = cell.getBoundingClientRect().width;
                if (style.left !== "auto" && style.left !== "") {
                    before += width;
                } else if (style.right !== "auto" && style.right !== "") {
                    after += width;
                }
            }
        }

        scroller.style.setProperty(staysBeforeProperty, `${before}px`);
        scroller.style.setProperty(staysAfterProperty, `${after}px`);
        stays = before + after;
    }

    /**
     * Something inside took the focus: what the keyboard led to is scrolled clear of the columns that stay, by the margins
     * the styles give it. A press of the pointer moves nothing: the pressed thing would slip from under it.
     * @param event The focus event.
     */
    function reveal(event: FocusEvent): void {
        const target = event.target;
        if (stays > 0 && target instanceof HTMLElement && target !== scroller && cameByKeyboard(target)) {
            target.scrollIntoView({ block: "nearest", inline: "nearest", behavior: scrollBehavior() });
        }
    }

    /** The area, its content or a column that stays changed its size. */
    function resized(): void {
        measure();
        update();
    }

    const observer = typeof ResizeObserver === "function" ? new ResizeObserver(resized) : null;
    observer?.observe(scroller);
    if (scroller.firstElementChild) {
        observer?.observe(scroller.firstElementChild);
    }

    scroller.addEventListener("scroll", update, { passive: true });
    scroller.addEventListener("focusin", reveal);
    resized();
    return () => {
        observer?.disconnect();
        scroller.removeEventListener("scroll", update);
        scroller.removeEventListener("focusin", reveal);
        frame?.removeAttribute(moreBeforeAttribute);
        frame?.removeAttribute(moreAfterAttribute);
        scroller.style.removeProperty(staysBeforeProperty);
        scroller.style.removeProperty(staysAfterProperty);
    };
}
