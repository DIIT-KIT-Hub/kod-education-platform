/** The attribute a frame carries while its content goes on to the left of what is shown. */
export const moreBeforeAttribute = "data-more-before";

/** The attribute a frame carries while its content goes on to the right of what is shown. */
export const moreAfterAttribute = "data-more-after";

/**
 * Follows an area that scrolls sideways (a table wider than its room) and says, on the element that frames it, on which
 * sides more is waiting, so the styles can draw an edge there. While the content does not fit, the area can also be
 * reached and scrolled from the keyboard: it takes the focus and is a named region (WCAG 2.1.1, 4.1.2); while everything
 * fits it is no stop of the Tab key. The attributes are set outside React: nothing is drawn again for them.
 * @param scroller The area that scrolls; its parent is the frame.
 * @param labelledBy The identifier of the element that names the area (the caption of the table).
 * @returns Stops following.
 */
export function watchScrollEdges(scroller: HTMLElement, labelledBy: string): () => void {
    const frame = scroller.parentElement;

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

    const observer = typeof ResizeObserver === "function" ? new ResizeObserver(update) : null;
    observer?.observe(scroller);
    if (scroller.firstElementChild) {
        observer?.observe(scroller.firstElementChild);
    }

    scroller.addEventListener("scroll", update, { passive: true });
    update();
    return () => {
        observer?.disconnect();
        scroller.removeEventListener("scroll", update);
        frame?.removeAttribute(moreBeforeAttribute);
        frame?.removeAttribute(moreAfterAttribute);
    };
}
