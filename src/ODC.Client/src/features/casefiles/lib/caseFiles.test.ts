import { describe, expect, it } from "vitest";
import { canBeDestroyed, pageNumber } from "./caseFiles";

describe("pageNumber", () => {
    it.each([
        [null, 1],
        ["", 1],
        ["3", 3],
        ["0", 1],
        ["-2", 1],
        ["x", 1],
    ])("reads %s as %i", (text, page) => {
        expect(pageNumber(text)).toBe(page);
    });
});

describe("canBeDestroyed", () => {
    it("refuses a case under a hold, in an act or kept by somebody else", () => {
        const free = { isHeld: false, isInAct: false, canKeep: true };

        expect(canBeDestroyed(free)).toBe(true);
        expect(canBeDestroyed({ ...free, isHeld: true })).toBe(false);
        expect(canBeDestroyed({ ...free, isInAct: true })).toBe(false);
        expect(canBeDestroyed({ ...free, canKeep: false })).toBe(false);
    });
});
