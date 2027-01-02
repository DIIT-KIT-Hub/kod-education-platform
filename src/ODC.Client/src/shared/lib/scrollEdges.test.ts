import { afterEach, describe, expect, it, vi } from "vitest";
import { moreAfterAttribute, moreBeforeAttribute, staysAfterProperty, staysBeforeProperty, watchScrollEdges } from "./scrollEdges";

/**
 * A frame with an area that scrolls sideways, laid out by hand: happy-dom lays nothing out.
 * @param content The width of the content.
 * @param room The width of the area.
 * @returns The frame and the area.
 */
function makeArea(content: number, room: number): { frame: HTMLElement; scroller: HTMLElement } {
    const frame = document.createElement("div");
    const scroller = document.createElement("div");
    frame.append(scroller);
    document.body.append(frame);
    Object.defineProperty(scroller, "scrollWidth", { configurable: true, value: content });
    Object.defineProperty(scroller, "clientWidth", { configurable: true, value: room });
    Object.defineProperty(scroller, "scrollLeft", { configurable: true, writable: true, value: 0 });
    return { frame, scroller };
}

/**
 * Scrolls the area and tells its listeners.
 * @param scroller The area.
 * @param left How far it is scrolled.
 */
function scrollTo(scroller: HTMLElement, left: number): void {
    scroller.scrollLeft = left;
    scroller.dispatchEvent(new Event("scroll"));
}

describe("watchScrollEdges", () => {
    afterEach(() => {
        document.body.replaceChildren();
    });

    it("leaves an area that fits alone: no edge, no stop of the Tab key", () => {
        const { frame, scroller } = makeArea(300, 300);
        watchScrollEdges(scroller, "caption");

        expect(frame.hasAttribute(moreBeforeAttribute)).toBe(false);
        expect(frame.hasAttribute(moreAfterAttribute)).toBe(false);
        expect(scroller.hasAttribute("tabindex")).toBe(false);
        expect(scroller.hasAttribute("role")).toBe(false);
    });

    it("makes an area that overflows a named region the keyboard reaches, with more after it", () => {
        const { frame, scroller } = makeArea(900, 300);
        watchScrollEdges(scroller, "caption");

        expect(scroller.getAttribute("tabindex")).toBe("0");
        expect(scroller.getAttribute("role")).toBe("region");
        expect(scroller.getAttribute("aria-labelledby")).toBe("caption");
        expect(frame.hasAttribute(moreBeforeAttribute)).toBe(false);
        expect(frame.hasAttribute(moreAfterAttribute)).toBe(true);
    });

    it("follows the scrolling: more on both sides in the middle, only before at the end", () => {
        const { frame, scroller } = makeArea(900, 300);
        watchScrollEdges(scroller, "caption");

        scrollTo(scroller, 200);
        expect(frame.hasAttribute(moreBeforeAttribute)).toBe(true);
        expect(frame.hasAttribute(moreAfterAttribute)).toBe(true);

        scrollTo(scroller, 600);
        expect(frame.hasAttribute(moreBeforeAttribute)).toBe(true);
        expect(frame.hasAttribute(moreAfterAttribute)).toBe(false);
    });

    it("says how much of each side the columns that stay in place take", () => {
        const { scroller } = makeArea(900, 300);
        const table = document.createElement("table");
        table.innerHTML = "<thead><tr><th>Назва</th><th>Код</th><th>Дії</th></tr></thead>";
        scroller.append(table);
        const cells = [...table.querySelectorAll("th")];
        const [first, second, last] = [cells[0] as HTMLElement, cells[1] as HTMLElement, cells[2] as HTMLElement];
        first.style.cssText = "position: sticky; left: 0px";
        last.style.cssText = "position: sticky; right: 0px";
        first.getBoundingClientRect = () => DOMRect.fromRect({ width: 180, height: 40 });
        second.getBoundingClientRect = () => DOMRect.fromRect({ width: 400, height: 40 });
        last.getBoundingClientRect = () => DOMRect.fromRect({ width: 96.5, height: 40 });

        const stop = watchScrollEdges(scroller, "caption");
        expect(scroller.style.getPropertyValue(staysBeforeProperty)).toBe("180px");
        expect(scroller.style.getPropertyValue(staysAfterProperty)).toBe("96.5px");

        stop();
        expect(scroller.style.getPropertyValue(staysBeforeProperty)).toBe("");
        expect(scroller.style.getPropertyValue(staysAfterProperty)).toBe("");
    });

    it("brings what the keyboard focused out from under a column that stays, and leaves a pressed thing where it is", () => {
        const { scroller } = makeArea(900, 300);
        scroller.innerHTML = "<table><thead><tr><th><button>Назва</button></th><th><button>Дії</button></th></tr></thead></table>";
        const [name, actions] = [...scroller.querySelectorAll("th")];
        (actions as HTMLElement).style.cssText = "position: sticky; right: 0px";
        (actions as HTMLElement).getBoundingClientRect = () => DOMRect.fromRect({ width: 96, height: 40 });
        const button = name?.querySelector("button") as HTMLElement;
        const scrolled = vi.fn();
        button.scrollIntoView = scrolled;
        const byKeyboard = vi.spyOn(button, "matches");
        const stop = watchScrollEdges(scroller, "caption");

        byKeyboard.mockReturnValue(false);
        button.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
        expect(scrolled).not.toHaveBeenCalled();

        byKeyboard.mockReturnValue(true);
        button.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
        expect(scrolled).toHaveBeenCalledExactlyOnceWith({ block: "nearest", inline: "nearest", behavior: "smooth" });
        expect(byKeyboard).toHaveBeenLastCalledWith(":focus-visible");

        // The area itself took the focus: it is scrolled by the arrows, nothing is brought anywhere.
        scroller.scrollIntoView = scrolled;
        vi.spyOn(scroller, "matches").mockReturnValue(true);
        scroller.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
        expect(scrolled).toHaveBeenCalledTimes(1);

        stop();
        button.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
        expect(scrolled).toHaveBeenCalledTimes(1);
    });

    it("scrolls nothing in an area none of whose columns stays", () => {
        const { scroller } = makeArea(900, 300);
        scroller.innerHTML = "<table><thead><tr><th><button>Назва</button></th></tr></thead></table>";
        const button = scroller.querySelector("button") as HTMLElement;
        const scrolled = vi.fn();
        button.scrollIntoView = scrolled;
        vi.spyOn(button, "matches").mockReturnValue(true);

        watchScrollEdges(scroller, "caption");
        button.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
        expect(scrolled).not.toHaveBeenCalled();
    });

    it("leaves the whole width to an area none of whose columns stays", () => {
        const { scroller } = makeArea(900, 300);
        scroller.innerHTML = "<table><thead><tr><th>Назва</th><th>Код</th></tr></thead></table>";

        watchScrollEdges(scroller, "caption");
        expect(scroller.style.getPropertyValue(staysBeforeProperty)).toBe("0px");
        expect(scroller.style.getPropertyValue(staysAfterProperty)).toBe("0px");
    });

    it("stops following and takes the edges away", () => {
        const { frame, scroller } = makeArea(900, 300);
        const stop = watchScrollEdges(scroller, "caption");
        stop();

        expect(frame.hasAttribute(moreAfterAttribute)).toBe(false);
        scrollTo(scroller, 200);
        expect(frame.hasAttribute(moreBeforeAttribute)).toBe(false);
    });
});
