import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { eventTitle, isInForce } from "./display";

/** A key that works until the New Year. */
const key = { endedAt: null, expiresAt: "2027-01-01T00:00:00Z" } as Schemas["ApiKeyDto"];

describe("the words of the integrations", () => {
    it("names the known events and the test, and leaves a newer one by its name", () => {
        expect(eventTitle("document.signed")).toBeDefined();
        expect(eventTitle("ping")).toBeDefined();
        expect(eventTitle("document.moved")).toBeUndefined();
    });

    it("counts a key in force until it ends or its time runs out", () => {
        expect(isInForce(key, new Date("2026-12-31T00:00:00Z"))).toBe(true);
        expect(isInForce(key, new Date("2027-01-02T00:00:00Z"))).toBe(false);
        expect(isInForce({ ...key, endedAt: "2026-12-30T00:00:00Z" }, new Date("2026-12-31T00:00:00Z"))).toBe(false);
    });
});
