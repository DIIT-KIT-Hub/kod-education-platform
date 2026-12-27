import { describe, expect, it } from "vitest";
import { shiftIntoWindow } from "./keepInWindow";

describe("shiftIntoWindow", () => {
    it("leaves a panel that stands in the window where it is", () => {
        expect(shiftIntoWindow(100, 400, 1280)).toBe(0);
        expect(shiftIntoWindow(8, 400, 1280)).toBe(0);
        expect(shiftIntoWindow(872, 400, 1280)).toBe(0);
    });

    it("moves a panel that leaves the window on the right back to its edge", () => {
        // A menu of reactions under a comment at the right side of a 1280 px window.
        expect(shiftIntoWindow(1017, 414, 1280)).toBe(-159);
        expect(shiftIntoWindow(200, 240, 320)).toBe(-128);
    });

    it("moves a panel that begins before the window to its left edge", () => {
        expect(shiftIntoWindow(-20, 200, 1280)).toBe(28);
        expect(shiftIntoWindow(2, 200, 320)).toBe(6);
    });

    it("begins a panel wider than the window at its left edge", () => {
        expect(shiftIntoWindow(60, 400, 320)).toBe(-52);
        expect(shiftIntoWindow(60, 304, 320)).toBe(-52);
    });

    it("keeps the room it is told to keep", () => {
        expect(shiftIntoWindow(1000, 300, 1280, 16)).toBe(-36);
        expect(shiftIntoWindow(1000, 300, 1280, 0)).toBe(-20);
    });
});
