import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
    clampWidth,
    fitColumn,
    fittingAttribute,
    forgetColumnWidths,
    gridNameOf,
    maxColumnWidth,
    measureColumns,
    minColumnWidth,
    setColumnWidths,
    totalWidth,
    useColumnWidths,
    widthValue,
} from "./columnWidths";

/**
 * A table of two columns whose headings are as wide as told.
 * @param widths The widths of the headings, in pixels.
 * @returns The table, in the page.
 */
function tableOf(widths: readonly number[]): HTMLTableElement {
    const table = document.createElement("table");
    table.innerHTML = `<colgroup>${widths.map(() => "<col>").join("")}</colgroup><thead><tr>${widths
        .map(() => "<th></th>")
        .join(
            "",
        )}</tr></thead><tbody><tr>${widths.map(() => "<td><table><thead><tr><th></th></tr></thead></table></td>").join("")}</tr></tbody>`;
    document.body.append(table);
    [...table.querySelectorAll<HTMLElement>(":scope > thead th")].forEach((heading, index) => {
        heading.getBoundingClientRect = () => ({ width: widths[index] ?? 0 }) as DOMRect;
    });
    return table;
}

describe("the widths of a grid's columns", () => {
    afterEach(() => {
        forgetColumnWidths();
        document.body.replaceChildren();
        vi.restoreAllMocks();
    });

    it("keeps a width between the narrowest and the widest, to a sixteenth of a rem", () => {
        expect(clampWidth(1)).toBe(minColumnWidth);
        expect(clampWidth(500)).toBe(maxColumnWidth);
        expect(clampWidth(Number.NaN)).toBe(minColumnWidth);
        expect(clampWidth(10.03)).toBe(10);
        expect(clampWidth(10.04)).toBe(10.0625);
    });

    it("names a grid by its caption, its page parameter and its columns", () => {
        expect(gridNameOf("Документи", "page", ["title", "date"])).toBe("Документи|page|title,date");
        expect(gridNameOf("Документи", "page", ["title"])).not.toBe(gridNameOf("Документи", "waiting", ["title"]));
    });

    it("adds the columns up, a column without a width at the narrowest", () => {
        expect(totalWidth({ a: 10, b: 7.5 }, ["a", "b", "c"])).toBe(23);
    });

    it("tells assistive technology a width in pixels of the usual text size", () => {
        expect(widthValue(5.5)).toBe(88);
        expect(widthValue(10.0625)).toBe(161);
    });

    it("measures the columns of a table as they stand, never those of a table inside a cell", () => {
        expect(measureColumns(tableOf([320, 40]), ["title", "date"])).toEqual({ title: 20, date: minColumnWidth });
    });

    it("counts a rem as the root's font size", () => {
        vi.spyOn(window, "getComputedStyle").mockReturnValue({ fontSize: "20px" } as CSSStyleDeclaration);
        expect(measureColumns(tableOf([320]), ["title"])).toEqual({ title: 16 });
    });

    it("fits a column to its content: laid out freely for the reading, then as it was", () => {
        const table = tableOf([200, 90]);
        const column = table.querySelector("col") as HTMLElement;
        column.style.width = "30rem";
        let fitting = false;
        (table.querySelector("th") as HTMLElement).getBoundingClientRect = () => {
            fitting = table.hasAttribute(fittingAttribute) && column.style.width === "";
            return { width: 200.2 } as DOMRect;
        };

        expect(fitColumn(table, 0)).toBe(12.5625);
        expect(fitting).toBe(true);
        expect(table).not.toHaveAttribute(fittingAttribute);
        expect(column.style.width).toBe("30rem");
    });

    it("fits nothing in a table that is not laid out, nor a column that is not there", () => {
        expect(fitColumn(tableOf([0]), 0)).toBeUndefined();
        expect(fitColumn(tableOf([100]), 4)).toBeUndefined();
    });

    it("keeps the widths of a grid for the visit, tells whoever draws it and forgets them all at once", () => {
        const first = renderHook(() => useColumnWidths("first"));
        const second = renderHook(() => useColumnWidths("second"));
        expect(first.result.current).toBeUndefined();

        act(() => setColumnWidths("first", { title: 12 }));
        expect(first.result.current).toEqual({ title: 12 });
        expect(second.result.current).toBeUndefined();
        // A grid drawn later in the visit finds them.
        expect(renderHook(() => useColumnWidths("first")).result.current).toEqual({ title: 12 });

        act(() => forgetColumnWidths());
        expect(first.result.current).toBeUndefined();
    });
});
