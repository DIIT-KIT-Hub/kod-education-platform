import { describe, expect, it } from "vitest";
import { makeAwaitingRow } from "@/features/documents/testing/helpers";
import { askedOf, commonRole, maxSelected, stillChosen, withItems, withoutItems } from "./selection";

describe("the chosen documents", () => {
    it("takes only documents the person may act on, once, up to the most allowed", () => {
        const many = Array.from({ length: maxSelected + 5 }, (_, index) => makeAwaitingRow(`d${index}`));

        expect(withItems([], many)).toHaveLength(maxSelected);
        expect(withItems(many.slice(0, 1), many.slice(0, 2))).toHaveLength(2);
        expect(withItems([], [makeAwaitingRow("a", { canAct: false }), makeAwaitingRow("b", { awaitedRole: null })])).toEqual([]);
        expect(withoutItems(many.slice(0, 2), ["d0"])).toEqual([many[1]]);
    });

    it("offers an action only when every document asks for it", () => {
        const sign = makeAwaitingRow("a");
        const approve = makeAwaitingRow("b", { awaitedRole: "Approve" });

        expect(askedOf(makeAwaitingRow("c", { awaitedRole: "Inform" }))).toBeNull();
        expect(commonRole([sign, makeAwaitingRow("c")])).toBe("Sign");
        expect(commonRole([sign, approve])).toBeNull();
        expect(commonRole([])).toBeNull();
    });

    it("drops a document that was sent again or asks for nothing now, and keeps one of another page", () => {
        const chosen = [makeAwaitingRow("a"), makeAwaitingRow("b"), makeAwaitingRow("c")];
        const rows = [makeAwaitingRow("a", { submittedAt: "2026-11-05T08:00:00Z" }), makeAwaitingRow("b", { canAct: false, awaitedRole: null })];

        expect(stillChosen(chosen, rows).map((item) => item.id)).toEqual(["c"]);
    });
});
