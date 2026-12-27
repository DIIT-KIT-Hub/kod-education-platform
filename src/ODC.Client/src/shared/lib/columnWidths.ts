import { useSyncExternalStore } from "react";

/**
 * The widths a person gave the columns of a grid, in rem by the key of the column. A grid has them from the first
 * column the person resizes; until then the browser lays the table out by its content.
 */
export type ColumnWidths = Readonly<Record<string, number>>;

/** The narrowest a column gets, in rem: its heading still holds the sort button and the handle, 44 px each on a touch screen. */
export const minColumnWidth = 5.5;

/** The widest a column gets, in rem. */
export const maxColumnWidth = 80;

/** How much an arrow key changes a width, in rem. */
export const widthStep = 1;

/** The attribute a table carries while a column is measured by its content: the styles lay it out freely then. */
export const fittingAttribute = "data-fitting";

/**
 * The widths by grid. They live as long as the page does — the visit — and nowhere else: the browser's storage may be
 * emptied at any time, and a width is no data worth keeping.
 */
const chosen = new Map<string, ColumnWidths>();

/** Whoever draws a grid. */
const listeners = new Set<() => void>();

/**
 * Subscribes to the widths.
 * @param listener Called after a change.
 * @returns Unsubscribes.
 */
function subscribe(listener: () => void): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
}

/**
 * The widths the person gave a grid's columns during this visit.
 * @param grid The name of the grid (`gridNameOf`).
 * @returns The widths, or nothing while the person resized no column of it.
 */
export function useColumnWidths(grid: string): ColumnWidths | undefined {
    return useSyncExternalStore(
        subscribe,
        () => chosen.get(grid),
        () => undefined,
    );
}

/**
 * Keeps the widths of a grid's columns.
 * @param grid The name of the grid.
 * @param widths The widths, in rem by the key of the column.
 */
export function setColumnWidths(grid: string, widths: ColumnWidths): void {
    chosen.set(grid, widths);
    listeners.forEach((listener) => listener());
}

/**
 * Forgets every width: the next person in the tab finds the grids as a fresh visit shows them.
 */
export function forgetColumnWidths(): void {
    if (chosen.size > 0) {
        chosen.clear();
        listeners.forEach((listener) => listener());
    }
}

/**
 * The name the widths of a grid are kept under: the same grid on another record (the signatures of another document)
 * shares them, another grid never does.
 * @param caption The caption of the grid.
 * @param pageParam Its page parameter.
 * @param keys The keys of its columns.
 * @returns The name.
 */
export function gridNameOf(caption: string, pageParam: string, keys: readonly string[]): string {
    return `${caption}|${pageParam}|${keys.join(",")}`;
}

/**
 * Keeps a width between the narrowest and the widest a column gets.
 * @param width The width, in rem.
 * @returns The width a column may have, rounded to a sixteenth.
 */
export function clampWidth(width: number): number {
    const bounded = Math.min(maxColumnWidth, Math.max(minColumnWidth, Number.isFinite(width) ? width : minColumnWidth));
    return Math.round(bounded * 16) / 16;
}

/**
 * The size of the root font: what one rem is on this screen (the cabinet scales it with the window).
 * @returns The size in pixels.
 */
export function rootFontSize(): number {
    return Number.parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
}

/**
 * The width of all columns together.
 * @param widths The widths.
 * @param keys The keys of the columns shown.
 * @returns The sum, in rem.
 */
export function totalWidth(widths: ColumnWidths, keys: readonly string[]): number {
    return keys.reduce((sum, key) => sum + (widths[key] ?? minColumnWidth), 0);
}

/**
 * The headings of a table, one per column.
 * @param table The table.
 * @returns The cells of its heading row.
 */
function headingsOf(table: HTMLTableElement): readonly HTMLElement[] {
    return [...table.querySelectorAll<HTMLElement>(":scope > thead > tr:first-child > th")];
}

/**
 * The widths the columns of a table have on the screen now: what a grid starts from when the person resizes its first
 * column, so no other column moves.
 * @param table The table.
 * @param keys The keys of its columns, in their order.
 * @returns The widths, in rem by key.
 */
export function measureColumns(table: HTMLTableElement, keys: readonly string[]): ColumnWidths {
    const headings = headingsOf(table);
    const rem = rootFontSize();
    const widths: Record<string, number> = {};
    keys.forEach((key, index) => {
        widths[key] = clampWidth((headings[index]?.getBoundingClientRect().width ?? 0) / rem);
    });
    return widths;
}

/**
 * The width a column needs to show the longest of its cells whole. The table is laid out freely for a moment — in the
 * same task, so nothing of it is painted — and the column is read.
 * @param table The table.
 * @param index The place of the column.
 * @returns The width in rem, or nothing when the table is not laid out.
 */
export function fitColumn(table: HTMLTableElement, index: number): number | undefined {
    const heading = headingsOf(table)[index];
    const column = table.querySelector(":scope > colgroup")?.children[index];
    if (!heading) {
        return undefined;
    }

    const kept = column instanceof HTMLElement ? column.style.width : "";
    if (column instanceof HTMLElement) {
        column.style.width = "";
    }

    table.setAttribute(fittingAttribute, "");
    const width = heading.getBoundingClientRect().width;
    table.removeAttribute(fittingAttribute);
    if (column instanceof HTMLElement) {
        column.style.width = kept;
    }

    return width > 0 ? clampWidth(Math.ceil(width) / rootFontSize()) : undefined;
}

/**
 * A width as assistive technology hears it: pixels at the usual size of the text.
 * @param width The width, in rem.
 * @returns The number.
 */
export function widthValue(width: number): number {
    return Math.round(width * 16);
}
