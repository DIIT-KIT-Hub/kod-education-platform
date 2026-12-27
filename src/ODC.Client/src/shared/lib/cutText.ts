/** The attribute of an element whose tooltip this module wrote: it may take it away again. */
const ownTitleAttribute = "data-cut-title";

/**
 * Gives a text that is cut with an ellipsis its whole self as the tooltip, and takes the tooltip away once the text
 * fits again (the column was widened). It looks at what the pointer or the focus is on and at everything around it up
 * to the root, and only at what ends in an ellipsis when it does not fit (`text-overflow: ellipsis`); a tooltip
 * somebody else wrote is left alone. The text itself stays in the page whole, so a screen reader
 * reads all of it either way.
 * @param root Where to stop looking (the table).
 * @param target What the pointer or the focus came to.
 */
export function titleCutText(root: HTMLElement, target: EventTarget | null): void {
    if (!(target instanceof HTMLElement) || !root.contains(target)) {
        return;
    }

    let element: HTMLElement | null = target;
    while (element && element !== root) {
        const own = element.hasAttribute(ownTitleAttribute);
        if (element.scrollWidth > element.clientWidth + 1 && getComputedStyle(element).textOverflow === "ellipsis") {
            if (own || !element.hasAttribute("title")) {
                element.title = (element.textContent ?? "").replace(/\s+/g, " ").trim();
                element.setAttribute(ownTitleAttribute, "");
            }
        } else if (own) {
            element.removeAttribute("title");
            element.removeAttribute(ownTitleAttribute);
        }

        element = element.parentElement;
    }
}
