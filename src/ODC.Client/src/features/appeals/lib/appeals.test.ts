import { describe, expect, it } from "vitest";
import { isOpen, isReportPeriod, mayHaveComeOn, timeOf } from "./appeals";

describe("appeals", () => {
    it("knows the states of work", () => {
        expect(isOpen({ state: "Registered" })).toBe(true);
        expect(isOpen({ state: "Extended" })).toBe(true);
        expect(isOpen({ state: "Answered" })).toBe(false);
        expect(isOpen({ state: "NotConsidered" })).toBe(false);
    });

    it("takes a day of receipt up to today and at most a year back", () => {
        expect(mayHaveComeOn("2026-12-25", "2026-12-25")).toBe(true);
        expect(mayHaveComeOn("2026-12-26", "2026-12-25")).toBe(false);
        expect(mayHaveComeOn("2025-12-24", "2026-12-25")).toBe(true);
        expect(mayHaveComeOn("2025-12-23", "2026-12-25")).toBe(false);
        expect(mayHaveComeOn("", "2026-12-25")).toBe(false);
    });

    it("writes a time as the server reads it", () => {
        expect(timeOf("09:30")).toBe("09:30:00");
        expect(timeOf("09:30:15")).toBe("09:30:15");
        expect(timeOf("")).toBeNull();
    });

    it("refuses a period turned around or too long", () => {
        expect(isReportPeriod("2026-01-01", "2026-12-31")).toBe(true);
        expect(isReportPeriod("2026-02-01", "2026-01-01")).toBe(false);
        expect(isReportPeriod("2020-01-01", "2026-01-01")).toBe(false);
        expect(isReportPeriod("", "2026-01-01")).toBe(false);
    });
});
