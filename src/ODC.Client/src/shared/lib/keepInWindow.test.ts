import { describe, expect, it } from "vitest";
import { shiftInside, shiftIntoWindow } from "./keepInWindow";

describe("shiftInside", () => {
    it("leaves a panel that stands in the frame where it is", () => {
        expect(shiftInside(800, 196, 713, 1232)).toBe(0);
        expect(shiftInside(721, 196, 713, 1232)).toBe(0);
    });

    it("moves a panel back from either edge of the frame", () => {
        // A picker of reactions beside a message, in a list of messages that ends at 1232 px.
        expect(shiftInside(1040, 196, 713, 1232)).toBe(-12);
        expect(shiftInside(700, 196, 713, 1232)).toBe(21);
    });

    it("begins a panel wider than the frame at its left edge", () => {
        expect(shiftInside(150, 196, 100, 300)).toBe(-42);
    });
});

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
