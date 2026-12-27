/** The room a panel keeps to the edge of the window, in pixels. */
export const windowMargin = 8;

/**
 * How far a panel must move sideways to stand inside the window: a panel laid out beside its button begins where the
 * button does, and a button near the right edge would send it out of sight.
 * @param left Where the panel begins, in pixels from the window's left edge.
 * @param width The panel's width in pixels.
 * @param viewport The window's width in pixels.
 * @param margin The room to keep to either edge.
 * @returns The shift in pixels: negative to the left, positive to the right, 0 when the panel is in the window. A panel
 * wider than the window begins at its left edge.
 */
export function shiftIntoWindow(left: number, width: number, viewport: number, margin = windowMargin): number {
    if (left < margin || width + 2 * margin >= viewport) {
        return margin - left;
    }

    return Math.min(0, viewport - margin - (left + width));
}
