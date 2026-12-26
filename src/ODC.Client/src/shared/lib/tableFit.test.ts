import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cardsAttribute, denseAttribute, measuringAttribute, TableFit } from "./tableFit";

/** The observers the code under test created, so a test can report a change of size. */
let observers: { callback: () => void; watched: Element[]; disconnected: boolean }[] = [];

/**
 * Builds a list as the grid draws it: a room, the frame of the table and the table, with the sizes a browser would give.
 * @param sizes The width of the room, the width the table asks for and what the denser cells save, in pixels.
 * @returns The elements and a way to change the sizes.
 */
function list(sizes: { room: number; table: number; saved?: number }) {
    const room = document.createElement("div");
    const frame = document.createElement("div");
    const table = document.createElement("table");
    frame.append(table);
    room.append(frame);
    document.body.append(room);
    Object.defineProperty(room, "clientWidth", { get: () => sizes.room });
    Object.defineProperty(frame, "clientWidth", { get: () => sizes.room });
    // As cards the table asks for no more than its room; with the denser cells for less than with the usual ones.
    Object.defineProperty(frame, "scrollWidth", {
        get: () => {
            measuredStill &&= room.hasAttribute(measuringAttribute);
            if (room.hasAttribute(cardsAttribute)) {
                return sizes.room;
            }

            return Math.max(sizes.room, sizes.table - (room.hasAttribute(denseAttribute) ? (sizes.saved ?? 40) : 0));
        },
    });
    return { room, frame, sizes };
}

/** Whether every measurement so far was taken while the room was marked as being measured. */
let measuredStill = true;

/** Tells every observer that a size changed. */
function resized() {
    for (const observer of observers.filter((one) => !one.disconnected)) {
        observer.callback();
    }
}

beforeEach(() => {
    observers = [];
    measuredStill = true;
    vi.stubGlobal(
        "ResizeObserver",
        class {
            private readonly entry: (typeof observers)[number];

            constructor(callback: () => void) {
                this.entry = { callback, watched: [], disconnected: false };
                observers.push(this.entry);
            }

            observe(element: Element) {
                this.entry.watched.push(element);
            }

            disconnect() {
                this.entry.disconnected = true;
            }
        },
    );
});

afterEach(() => {
    vi.unstubAllGlobals();
    document.body.replaceChildren();
});

describe("TableFit", () => {
    it("keeps the table where it fits its room", () => {
        const { room, frame } = list({ room: 1000, table: 900 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
    });

    it("gives the table denser cells where they are what makes it fit, and the usual ones back with more room", () => {
        const { room, frame, sizes } = list({ room: 1000, table: 1030, saved: 60 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(denseAttribute)).toBe(true);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);

        sizes.room = 1020;
        resized();
        expect(room.hasAttribute(denseAttribute)).toBe(true);

        sizes.room = 1040;
        resized();
        expect(room.hasAttribute(denseAttribute)).toBe(false);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
    });

    it("turns the rows into cards in a narrow room, whatever the table asks for", () => {
        const { room, frame } = list({ room: 700, table: 300 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(true);
    });

    it("turns the rows into cards where the table is wider than a room that is wide enough for most", () => {
        const { room, frame } = list({ room: 887, table: 998 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(true);
        expect(room.hasAttribute(denseAttribute)).toBe(false);
    });

    it("brings the table back once the room has what the table asked for, and not before", () => {
        const { room, frame, sizes } = list({ room: 887, table: 998 });
        new TableFit().attach(room, frame);

        sizes.room = 950;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(true);

        sizes.room = 1100;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(false);

        sizes.room = 900;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(true);
    });

    it("measures the table again after the list was drawn again", () => {
        const { room, frame, sizes } = list({ room: 887, table: 998 });
        const fit = new TableFit();
        fit.attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(true);

        // A column went away (no row has an action any more): the same room is enough now.
        sizes.table = 850;
        fit.attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
        expect(observers).toHaveLength(1);
    });

    it("follows a table that grows after it was drawn (a font that arrived, a longer value)", () => {
        const { room, frame, sizes } = list({ room: 900, table: 880 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);

        sizes.table = 930;
        resized();
        expect(room.hasAttribute(denseAttribute)).toBe(true);

        sizes.table = 960;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(true);
    });

    it("brings the table back when it is the table that shrank (the font arrived after the rows)", () => {
        const { room, frame, sizes } = list({ room: 1000, table: 1080 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(true);

        sizes.table = 990;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
        expect(room.hasAttribute(denseAttribute)).toBe(false);
    });

    it("measures only while nothing in the room moves from one style to the next, and leaves no mark behind", () => {
        const { room, frame, sizes } = list({ room: 887, table: 998 });
        new TableFit().attach(room, frame);
        sizes.room = 1100;
        resized();

        expect(measuredStill).toBe(true);
        expect(room.hasAttribute(measuringAttribute)).toBe(false);
    });

    it("ends with the cards when the table's size keeps changing the choice", () => {
        const { room, frame, sizes } = list({ room: 1000, table: 900 });
        new TableFit().attach(room, frame);

        // Something that never settles: the table asks for more as a table and for less as cards.
        for (let turn = 0; turn < 12; turn++) {
            sizes.table = room.hasAttribute(cardsAttribute) ? 900 : 1100;
            resized();
        }

        expect(room.hasAttribute(cardsAttribute)).toBe(true);
        sizes.table = 900;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(true);

        // Another width of the room is a new question.
        sizes.room = 1010;
        resized();
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
    });

    it("decides nothing for a list that is not laid out", () => {
        const { room, frame } = list({ room: 0, table: 0 });
        new TableFit().attach(room, frame);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
    });

    it("stops watching when the list goes away", () => {
        const { room, frame, sizes } = list({ room: 1000, table: 900 });
        const fit = new TableFit();
        fit.attach(room, frame);
        fit.stop();

        sizes.room = 600;
        resized();
        expect(observers[0]?.disconnected).toBe(true);
        expect(room.hasAttribute(cardsAttribute)).toBe(false);
    });
});
