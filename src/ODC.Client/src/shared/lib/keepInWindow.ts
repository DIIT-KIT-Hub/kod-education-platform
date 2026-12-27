/** The room a panel keeps to the edge of the window, in pixels. */
export const windowMargin = 8;

/**
 * The width of the window the page can use. The root keeps the room of its scrollbar (`scrollbar-gutter: stable`), and
 * its `clientWidth` counts that room in: a panel placed by it ended under the scrollbar, and one laid out in the page
 * made the page scroll sideways. The root's own box does not count it.
 * @returns The width in pixels.
 */
export function pageWidth(): number {
    const root = document.documentElement;
    const box = root.getBoundingClientRect().width;
    return box > 0 ? Math.min(root.clientWidth, box) : root.clientWidth;
}

/**
 * How far a panel must move sideways to stand inside a frame: a panel laid out beside its button begins where the
 * button does (or ends where it ends), and a button near an edge would send it out of sight.
 * @param left Where the panel begins, in pixels.
 * @param width The panel's width in pixels.
 * @param from Where the frame begins.
 * @param to Where the frame ends.
 * @param margin The room to keep to either edge of the frame.
 * @returns The shift in pixels: negative to the left, positive to the right, 0 when the panel is in the frame. A panel
 * wider than the frame begins at its left edge.
 */
export function shiftInside(left: number, width: number, from: number, to: number, margin = windowMargin): number {
    if (left < from + margin || width + 2 * margin >= to - from) {
        return from + margin - left;
    }

    return Math.min(0, to - margin - (left + width));
}

/**
 * How far a panel must move sideways to stand inside the window.
 * @param left Where the panel begins, in pixels from the window's left edge.
 * @param width The panel's width in pixels.
 * @param viewport The width the page has in the window, in pixels ({@link pageWidth}).
 * @param margin The room to keep to either edge.
 * @returns The shift in pixels, as {@link shiftInside} gives it.
 */
export function shiftIntoWindow(left: number, width: number, viewport: number, margin = windowMargin): number {
    return shiftInside(left, width, 0, viewport, margin);
}
