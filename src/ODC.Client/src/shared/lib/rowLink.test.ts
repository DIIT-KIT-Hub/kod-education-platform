import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { followRow, isRowWheelPress, rowLinkAt, type RowPress } from "./rowLink";

/** The body of the table under test. */
let body: HTMLElement;

/** The addresses the rows' links were followed to. */
let followed: string[];

/**
 * A press as a browser reports it.
 * @param target What was pressed.
 * @param changes What differs from a plain press of the main button.
 * @returns The press.
 */
function press(target: Element | null, changes: Partial<RowPress> = {}): RowPress {
    return { target, button: 0, ctrlKey: false, metaKey: false, shiftKey: false, altKey: false, defaultPrevented: false, ...changes };
}

/**
 * An element of the table.
 * @param id Its identifier.
 * @returns The element.
 */
function part(id: string): HTMLElement {
    return document.getElementById(id) as HTMLElement;
}

describe("a row that opens", () => {
    beforeEach(() => {
        document.body.innerHTML = `
            <table><tbody id="body">
                <tr id="row">
                    <td><label id="label"><input id="check" type="checkbox"></label></td>
                    <td id="title"><div><a id="link" data-row-link href="/documents/7"><span id="name">Наказ</span></a></div></td>
                    <td id="plain"><span id="text">Іваненко</span></td>
                    <td><button id="button" type="button"><svg id="icon"></svg></button><a id="download" href="/file">Файл</a>
                        <span id="custom" data-row-stop>Свій</span><span id="menu" role="menuitem">Меню</span></td>
                    <td><dialog id="dialog"><p id="inside">У вікні</p></dialog>
                        <table><tbody><tr><td id="nested">Вкладена</td></tr></tbody></table></td>
                </tr>
                <tr id="still"><td id="nothing">Нікуди</td><td><a id="other" href="/elsewhere">Інше</a></td></tr>
            </tbody></table>
            <p id="outside">Поза таблицею</p>`;
        body = part("body");
        followed = [];
        part("link").addEventListener("click", (event) => {
            event.preventDefault();
            followed.push((event.currentTarget as HTMLAnchorElement).getAttribute("href") ?? "");
        });
    });

    afterEach(() => {
        document.body.replaceChildren();
        vi.restoreAllMocks();
    });

    it("finds the link of the row a press landed in, wherever in the row", () => {
        expect(rowLinkAt(body, part("text"))).toBe(part("link"));
        expect(rowLinkAt(body, part("plain"))).toBe(part("link"));
        expect(rowLinkAt(body, part("title"))).toBe(part("link"));
    });

    it.each(["link", "name", "label", "check", "button", "icon", "download", "custom", "menu", "dialog", "inside", "nested"])(
        "leaves a press on «%s» to what was pressed",
        (id) => {
            expect(rowLinkAt(body, part(id))).toBeNull();
            expect(followRow(body, press(part(id)))).toBe(false);
            expect(followed).toEqual([]);
        },
    );

    it("opens nothing for a row without a link of its own, nor for a press outside the table", () => {
        expect(rowLinkAt(body, part("nothing"))).toBeNull();
        expect(rowLinkAt(body, part("outside"))).toBeNull();
        expect(rowLinkAt(body, null)).toBeNull();
        expect(followRow(body, press(part("nothing")))).toBe(false);
    });

    it("follows the link itself for a plain press", () => {
        expect(followRow(body, press(part("text")))).toBe(true);
        expect(followed).toEqual(["/documents/7"]);
    });

    it.each([{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { button: 1 }] as Partial<RowPress>[])(
        "opens a new tab for %o and leaves the page where it is",
        (changes) => {
            const open = vi.spyOn(window, "open").mockReturnValue(null);
            expect(followRow(body, press(part("text"), changes))).toBe(true);
            expect(open).toHaveBeenCalledWith((part("link") as HTMLAnchorElement).href, "_blank", "noopener");
            expect(followed).toEqual([]);
        },
    );

    it.each([{ altKey: true }, { defaultPrevented: true }, { button: 2 }] as Partial<RowPress>[])("opens nothing for %o", (changes) => {
        const open = vi.spyOn(window, "open").mockReturnValue(null);
        expect(followRow(body, press(part("text"), changes))).toBe(false);
        expect(open).not.toHaveBeenCalled();
        expect(followed).toEqual([]);
    });

    it("opens nothing for the press that ends a selection of the row's text", () => {
        const selection = { isCollapsed: false, anchorNode: part("text").firstChild, toString: () => "Іван" };
        const spy = vi.spyOn(document, "getSelection").mockReturnValue(selection as unknown as Selection);
        expect(followRow(body, press(part("text")))).toBe(false);

        // A selection elsewhere in the page, or an empty one, is no reason to stay.
        spy.mockReturnValue({ ...selection, anchorNode: part("outside").firstChild } as unknown as Selection);
        expect(followRow(body, press(part("text")))).toBe(true);
        spy.mockReturnValue({ ...selection, toString: () => "  " } as unknown as Selection);
        expect(followRow(body, press(part("text")))).toBe(true);
        expect(followed).toHaveLength(2);
    });

    it("holds the wheel's own scrolling back only on a row that opens", () => {
        expect(isRowWheelPress(body, { target: part("text"), button: 1 })).toBe(true);
        expect(isRowWheelPress(body, { target: part("text"), button: 0 })).toBe(false);
        expect(isRowWheelPress(body, { target: part("button"), button: 1 })).toBe(false);
        expect(isRowWheelPress(body, { target: part("nothing"), button: 1 })).toBe(false);
    });
});
