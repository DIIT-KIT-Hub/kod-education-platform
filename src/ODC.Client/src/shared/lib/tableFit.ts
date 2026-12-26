import { useEffect, useLayoutEffect, useState, type RefObject } from "react";

/** The room below which a table is never tried, in rem: every row is a card there. */
export const narrowRoom = 48;

/** The attribute the room carries while its rows are cards. */
export const cardsAttribute = "data-cards";

/** The attribute the room carries while its table has the denser cells. */
export const denseAttribute = "data-dense";

/**
 * The attribute the room carries while its layouts are tried: nothing in it moves from one style to the next then. Under
 * "less motion" every change of a style takes a moment (the rule at the end of the global styles shortens transitions,
 * it does not remove them), and a table measured in that moment still has the cells of the layout before: the choice
 * then changed with every frame, for ever.
 */
export const measuringAttribute = "data-measuring";

/** How the rows of a list may stand, from the roomiest to the one that always fits. */
type Layout = "table" | "dense" | "cards";

/**
 * Decides how the rows of a list stand: in a table, in the same table with denser cells where that makes it fit, or as
 * cards — in a narrow room, and wherever the table with its columns as they are now fits neither way. A fixed width
 * cannot tell: how much a table needs depends on its columns, the language and the data, and one that does not fit hides
 * its last columns under the actions that stay in sight. The choice is an attribute of the room, set outside React:
 * nothing is drawn again for it.
 */
export class TableFit {
    /** The room of the list. */
    private room: HTMLElement | null = null;

    /** The frame that holds the table and scrolls it sideways when it does not fit. */
    private frame: HTMLElement | null = null;

    /** Watches the room and the table. */
    private observer: ResizeObserver | null = null;

    /** The width the table asked for when it last did not fit, with its usual cells and with the denser ones, in rem; 0 while unknown. */
    private readonly asked = { table: 0, dense: 0 };

    /** The width of the room at the last choice. */
    private width = 0;

    /** How many times in a row the table changed its size and the choice with it, the room staying as wide. */
    private restless = 0;

    /**
     * Follows a list: its room and the frame of its table. Called after every drawing of the list: the same elements
     * are measured again (their columns or rows may have changed), other ones are watched from now on.
     * @param room The room, or null when the list shows no rows.
     * @param frame The frame of the table.
     */
    attach(room: HTMLElement | null, frame: HTMLElement | null): void {
        if (room !== this.room || frame !== this.frame) {
            this.stop();
            this.room = room;
            this.frame = frame;
            const table = frame?.firstElementChild;
            if (room && frame && table && typeof ResizeObserver === "function") {
                this.observer = new ResizeObserver(() => this.resized());
                this.observer.observe(room);
                this.observer.observe(table);
            }
        }

        this.restless = 0;
        this.forget();
        this.fit();
    }

    /** Stops following the list. */
    stop(): void {
        this.observer?.disconnect();
        this.observer = null;
        this.room = null;
        this.frame = null;
        this.width = 0;
        this.restless = 0;
        this.forget();
    }

    /**
     * The room or the table changed its size. A room of another width is judged by what the table asked for; in a room
     * of the same width it is the table that changed (a font arrived, a value grew), so it is measured anew.
     */
    private resized(): void {
        const { room } = this;
        if (!room) {
            return;
        }

        if (room.clientWidth !== this.width) {
            this.restless = 0;
            this.fit();
            return;
        }

        // A choice that changes the table's size, which changes the choice, must end: the cards always fit.
        if (this.restless >= TableFit.patience) {
            TableFit.show(room, "cards");
            return;
        }

        const before = TableFit.shown(room);
        this.forget();
        this.fit();
        this.restless = TableFit.shown(room) === before ? 0 : this.restless + 1;
    }

    /** Forgets what the table asked for: its columns or rows may be other ones. */
    private forget(): void {
        this.asked.table = 0;
        this.asked.dense = 0;
    }

    /** How many changes of the choice in a row, in a room that stays as wide, are taken for a table that settles. */
    private static readonly patience = 4;

    /**
     * Reads the layout a room shows.
     * @param room The room.
     * @returns The layout.
     */
    private static shown(room: HTMLElement): Layout {
        if (room.hasAttribute(cardsAttribute)) {
            return "cards";
        }

        return room.hasAttribute(denseAttribute) ? "dense" : "table";
    }

    /**
     * Marks the room with a layout.
     * @param room The room.
     * @param layout The layout.
     */
    private static show(room: HTMLElement, layout: Layout): void {
        room.toggleAttribute(cardsAttribute, layout === "cards");
        room.toggleAttribute(denseAttribute, layout === "dense");
    }

    /** Chooses the table or the cards for the room as it is now. */
    private fit(): void {
        const { room, frame } = this;
        if (!room || !frame) {
            return;
        }

        const width = room.clientWidth;
        // Not laid out (hidden, or a test without a layout): nothing to decide by.
        if (width === 0) {
            return;
        }

        this.width = width;
        const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
        if (width < narrowRoom * rem) {
            TableFit.show(room, "cards");
            return;
        }

        room.setAttribute(measuringAttribute, "");
        try {
            TableFit.show(room, this.widest(room, frame, width, rem));
        } finally {
            room.removeAttribute(measuringAttribute);
        }
    }

    /**
     * Tries the layouts of a room wide enough for a table, the roomiest first.
     * @param room The room.
     * @param frame The frame of the table.
     * @param width The width of the room in pixels.
     * @param rem The root font size in pixels.
     * @returns The first layout the table fits the room in; the room is left showing it.
     */
    private widest(room: HTMLElement, frame: HTMLElement, width: number, rem: number): Layout {
        for (const layout of ["table", "dense"] as const) {
            // It did not fit a room this wide, and nothing about it changed since.
            if (this.asked[layout] > 0 && width < this.asked[layout] * rem) {
                continue;
            }

            TableFit.show(room, layout);
            if (frame.scrollWidth <= frame.clientWidth + 1) {
                this.asked[layout] = 0;
                return layout;
            }

            this.asked[layout] = frame.scrollWidth / rem;
        }

        return "cards";
    }
}

/**
 * Keeps the rows of a list in a table where it fits its room, with denser cells if need be, and as cards where it does
 * not ({@link TableFit}).
 * @param room The room of the list.
 * @param frame The frame of its table.
 */
export function useTableFit(room: RefObject<HTMLElement | null>, frame: RefObject<HTMLElement | null>): void {
    const [fit] = useState(() => new TableFit());
    // After every drawing, before the browser paints: the columns and the rows may be other ones.
    useLayoutEffect(() => {
        fit.attach(room.current, frame.current);
    });
    useEffect(() => () => fit.stop(), [fit]);
}
