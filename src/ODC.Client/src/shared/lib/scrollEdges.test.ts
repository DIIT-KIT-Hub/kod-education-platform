import { afterEach, describe, expect, it } from "vitest";
import { moreAfterAttribute, moreBeforeAttribute, watchScrollEdges } from "./scrollEdges";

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

    it("stops following and takes the edges away", () => {
        const { frame, scroller } = makeArea(900, 300);
        const stop = watchScrollEdges(scroller, "caption");
        stop();

        expect(frame.hasAttribute(moreAfterAttribute)).toBe(false);
        scrollTo(scroller, 200);
        expect(frame.hasAttribute(moreBeforeAttribute)).toBe(false);
    });
});
