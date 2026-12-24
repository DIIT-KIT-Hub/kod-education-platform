import { afterEach, describe, expect, it, vi } from "vitest";
import { scrollBehavior } from "./motion";

afterEach(() => vi.restoreAllMocks());

describe("scrollBehavior", () => {
    it.each([
        ["smoothly", false, "smooth"],
        ["at once when less motion is asked for", true, "auto"],
    ])("scrolls %s", (_, matches, behavior) => {
        const query = vi.spyOn(window, "matchMedia").mockReturnValue({ matches } as MediaQueryList);

        expect(scrollBehavior()).toBe(behavior);
        expect(query).toHaveBeenCalledWith("(prefers-reduced-motion: reduce)");
    });
});
