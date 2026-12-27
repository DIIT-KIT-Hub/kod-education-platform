import { describe, expect, it } from "vitest";
import { canBeDestroyed, retentionLength } from "./caseFiles";

describe("retentionLength", () => {
    it("goes from no term through the years to keeping for ever", () => {
        const lengths = [
            retentionLength("UntilNoLongerNeeded", null),
            retentionLength("Years", 3),
            retentionLength("Years", 75),
            retentionLength("Permanent", null),
        ];

        expect(lengths).toEqual([...lengths].sort((left, right) => left - right));
        expect(new Set(lengths).size).toBe(4);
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
