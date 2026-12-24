import { describe, expect, it } from "vitest";
import { dayAfter, daysLeft, daysWaiting } from "./deadlines";

describe("the days of a deadline", () => {
    // The end of 12 January in Kyiv.
    const dueAt = "2027-01-12T21:59:59Z";

    it("counts the calendar days of Kyiv, not the hours", () => {
        expect(daysLeft(dueAt, new Date("2027-01-10T08:00:00Z"))).toBe(2);
        // Already the 11th in Kyiv.
        expect(daysLeft(dueAt, new Date("2027-01-10T22:30:00Z"))).toBe(1);
        expect(daysLeft(dueAt, new Date("2027-01-12T21:00:00Z"))).toBe(0);
        expect(daysLeft(dueAt, new Date("2027-01-12T22:00:00Z"))).toBe(-1);
    });

    it("is not misled by the change of the clocks", () => {
        // Clocks go forward on 28 March 2027.
        expect(daysLeft("2027-03-30T20:59:59Z", new Date("2027-03-27T10:00:00Z"))).toBe(3);
    });

    it("counts how long something waits", () => {
        expect(daysWaiting("2027-01-08T15:00:00Z", new Date("2027-01-12T06:00:00Z"))).toBe(4);
        expect(daysWaiting("2027-01-12T05:00:00Z", new Date("2027-01-12T06:00:00Z"))).toBe(0);
        // A clock of the computer that is behind.
        expect(daysWaiting("2027-01-13T05:00:00Z", new Date("2027-01-12T06:00:00Z"))).toBe(0);
    });

    it("finds a day of the calendar", () => {
        expect(dayAfter("2026-12-24", 365)).toBe("2027-12-24");
        expect(dayAfter("2026-12-31", 1)).toBe("2027-01-01");
    });
});
