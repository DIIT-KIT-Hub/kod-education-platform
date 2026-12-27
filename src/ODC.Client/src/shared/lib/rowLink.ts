/** The attribute of the link a row of a grid opens: one per row, in its title cell. */
export const rowLinkAttribute = "data-row-link";

/**
 * What lives in a row and acts by itself: a press there is its own and never opens the row. `data-row-stop` marks
 * anything else that must not.
 */
const controls = [
    "a",
    "button",
    "input",
    "select",
    "textarea",
    "label",
    "summary",
    "dialog",
    "[popover]",
    "[role='button']",
    "[role='separator']",
    "[role='checkbox']",
    "[role='switch']",
    "[role='menu']",
    "[role='menuitem']",
    "[role='tab']",
    "[contenteditable='true']",
    "[data-row-stop]",
].join(", ");

/**
 * What of a press decides whether it opens a row.
 */
export interface RowPress {
    /** What was pressed. */
    readonly target: EventTarget | null;
    /** The button: 0 the main one, 1 the wheel. */
    readonly button: number;
    /** Ctrl was held. */
    readonly ctrlKey: boolean;
    /** ⌘ was held. */
    readonly metaKey: boolean;
    /** Shift was held. */
    readonly shiftKey: boolean;
    /** Alt was held. */
    readonly altKey: boolean;
    /** Somebody already answered the press. */
    readonly defaultPrevented: boolean;
}

/**
 * The link of the row a press landed in, when the press is the row's: not on a control of the row, not in a table,
 * dialog or panel that stands inside one of its cells.
 * @param body The body of the grid.
 * @param target What was pressed.
 * @returns The link the row opens, or null.
 */
export function rowLinkAt(body: HTMLElement, target: EventTarget | null): HTMLAnchorElement | null {
    if (!(target instanceof Element) || !body.contains(target)) {
        return null;
    }

    const row = target.closest("tr");
    if (row?.parentElement !== body) {
        return null;
    }

    const control = target.closest(controls);
    if (control && row.contains(control)) {
        return null;
    }

    const link = row.querySelector<HTMLAnchorElement>(`:scope > td a[${rowLinkAttribute}]`);
    return link?.closest("tr") === row ? link : null;
}

/**
 * Whether the person has just selected a text of the row: the press that ends a selection is no wish to leave the page.
 * @param row The row.
 * @returns True while a text of the row is selected.
 */
function hasSelection(row: Element): boolean {
    const selection = document.getSelection();
    return selection !== null && !selection.isCollapsed && selection.toString().trim() !== "" && row.contains(selection.anchorNode);
}

/**
 * Opens the row a press landed in, the way its link would: a plain press follows the link (through the link itself, so
 * the router or a full load does what it always does), Ctrl, ⌘, Shift or the wheel open it in a new tab. A press on a
 * control of the row, one that selected a text, and one somebody answered open nothing.
 * @param body The body of the grid.
 * @param press The press.
 * @returns Whether the row was opened.
 */
export function followRow(body: HTMLElement, press: RowPress): boolean {
    if (press.defaultPrevented || press.altKey || (press.button !== 0 && press.button !== 1)) {
        return false;
    }

    const link = rowLinkAt(body, press.target);
    const row = link?.closest("tr");
    if (!link || !row || hasSelection(row)) {
        return false;
    }

    if (press.button === 1 || press.ctrlKey || press.metaKey || press.shiftKey) {
        window.open(link.href, "_blank", "noopener");
        return true;
    }

    link.click();
    return true;
}

/**
 * Whether a press of the wheel is on a row that opens: the browser's own answer to it (scrolling by the pointer) is
 * held back then, and the release opens the row in a new tab.
 * @param body The body of the grid.
 * @param press The press.
 * @returns True for the wheel on a row with a link.
 */
export function isRowWheelPress(body: HTMLElement, press: Pick<RowPress, "target" | "button">): boolean {
    return press.button === 1 && rowLinkAt(body, press.target) !== null;
}
