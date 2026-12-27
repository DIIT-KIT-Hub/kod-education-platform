/** The attribute of an element whose tooltip this module wrote: it may take it away again. */
const ownTitleAttribute = "data-cut-title";

/** The attribute of the inside of a grid's cell: it answers for everything in it. */
const cellAttribute = "data-grid-cell";

/**
 * Tells whether an element ends in an ellipsis because its text does not fit.
 * @param element The element.
 * @returns Whether its text is cut.
 */
function isCut(element: HTMLElement): boolean {
    return element.scrollWidth > element.clientWidth + 1 && getComputedStyle(element).textOverflow === "ellipsis";
}

/**
 * Tells whether a cell shows less than it holds: its own line is cut, or a line of something inside it (a name beside a
 * photo, the muted line under a title).
 * @param cell The inside of the cell.
 * @returns Whether some text of it is cut.
 */
function holdsCutText(cell: HTMLElement): boolean {
    if (isCut(cell)) {
        return true;
    }

    for (const inner of cell.querySelectorAll<HTMLElement>("*")) {
        if (isCut(inner)) {
            return true;
        }
    }

    return false;
}

/**
 * Gives a text that is cut with an ellipsis its whole self as the tooltip, and takes the tooltip away once the text
 * fits again (the column was widened). It looks at what the pointer or the focus is on and at everything around it up
 * to the root, and only at what ends in an ellipsis when it does not fit (`text-overflow: ellipsis`); a tooltip
 * somebody else wrote is left alone. The inside of a grid's cell (`data-grid-cell`) answers for all it holds: with a
 * line of it cut, the cell names its whole text wherever in it the pointer stands — on the photo beside a name too. The
 * text itself stays in the page whole, so a screen reader reads all of it either way.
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
        if (element.hasAttribute(cellAttribute) ? holdsCutText(element) : isCut(element)) {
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
