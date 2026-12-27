import { describe, expect, it, vi } from "vitest";
import { pageWidth, shiftInside, shiftIntoWindow } from "./keepInWindow";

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

describe("pageWidth", () => {
    /**
     * Gives the root the sizes a browser would.
     * @param client What `clientWidth` says.
     * @param box The width of the root's own box.
     * @returns Takes the sizes away again.
     */
    function sizes(client: number, box: number): () => void {
        const width = vi.spyOn(document.documentElement, "clientWidth", "get").mockReturnValue(client);
        const rect = vi.spyOn(document.documentElement, "getBoundingClientRect").mockReturnValue(new DOMRect(0, 0, box, 600));
        return () => {
            width.mockRestore();
            rect.mockRestore();
        };
    }

    it("leaves out the room the page keeps for its scrollbar", () => {
        // `scrollbar-gutter: stable` on the root: its `clientWidth` counts the 15 px of the scrollbar in, its box does not.
        const restore = sizes(1280, 1265);
        try {
            expect(pageWidth()).toBe(1265);
        } finally {
            restore();
        }
    });

    it("is the window's width where the scrollbar takes no room", () => {
        const restore = sizes(390, 390);
        try {
            expect(pageWidth()).toBe(390);
        } finally {
            restore();
        }
    });

    it("falls back to the root's width where nothing is laid out", () => {
        const restore = sizes(1024, 0);
        try {
            expect(pageWidth()).toBe(1024);
        } finally {
            restore();
        }
    });
});
