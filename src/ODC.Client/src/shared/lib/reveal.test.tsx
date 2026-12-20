import { render } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { revealTop, useReveal } from "./reveal";

/** The calls that scroll an element into view. */
const scroll = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);

beforeEach(() => {
    scroll.mockClear();
    Object.defineProperty(document.documentElement, "clientHeight", { configurable: true, value: 900 });
});

/**
 * An element at a place of the window.
 * @param top Its top edge.
 * @param height Its height.
 * @returns The element.
 */
function at(top: number, height: number): HTMLElement {
    const element = document.createElement("div");
    element.getBoundingClientRect = () => new DOMRect(0, top, 100, height);
    document.body.append(element);
    return element;
}

describe("revealTop", () => {
    it.each([
        ["starts above the window", -300, 500, true],
        ["starts below the window", 1200, 200, true],
        ["starts low and does not fit", 700, 600, true],
        ["is seen whole", 500, 300, false],
        ["starts in the upper part, however long", 100, 4000, false],
    ])("decides for an element that %s", (_, top, height, moves) => {
        revealTop(at(top, height));

        expect(scroll).toHaveBeenCalledTimes(moves ? 1 : 0);
    });

    it("measures by the dialog that holds the element", () => {
        const dialog = document.createElement("dialog");
        dialog.getBoundingClientRect = () => new DOMRect(0, 200, 600, 400);
        const element = at(100, 50);
        document.body.append(dialog);
        dialog.append(element);

        revealTop(element);

        expect(scroll).toHaveBeenCalledWith({ block: "start", behavior: "smooth" });
    });

    it("does nothing without an element", () => {
        revealTop(null);

        expect(scroll).not.toHaveBeenCalled();
    });
});

describe("useReveal", () => {
    /**
     * A block that shows a result far above the window.
     * @param props The result.
     * @param props.shown What is shown.
     * @returns The block.
     */
    function Result({ shown }: { readonly shown: string | null }) {
        const root = useReveal(shown);
        return (
            <div
                ref={(element) => {
                    root.current = element;
                    if (element) {
                        element.getBoundingClientRect = () => new DOMRect(0, -500, 100, 100);
                    }
                }}
            >
                {shown}
            </div>
        );
    }

    it("shows each new result, but neither the first rendering nor an emptied one", () => {
        const { rerender } = render(<Result shown="a" />);
        expect(scroll).not.toHaveBeenCalled();

        rerender(<Result shown="b" />);
        expect(scroll).toHaveBeenCalledTimes(1);

        rerender(<Result shown={null} />);
        expect(scroll).toHaveBeenCalledTimes(1);

        rerender(<Result shown="b" />);
        expect(scroll).toHaveBeenCalledTimes(2);
    });
});
