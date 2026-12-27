import { describe, expect, it } from "vitest";
import { makeAppeal, noAppealRights } from "@/features/appeals/testing/helpers";
import {
    appealOutcomes,
    appealStates,
    isAfterTerm,
    isDayOff,
    isOpen,
    isReportPeriod,
    lastNoticeDay,
    lateDeparture,
    mayHaveComeOn,
    offeredActions,
    phoneLinkOf,
    returnTermOf,
    setAsideReasonsOf,
    timeOf,
    weekdayOf,
} from "./appeals";

describe("appeals", () => {
    it("knows the states of work", () => {
        expect(isOpen({ state: "Registered" })).toBe(true);
        expect(isOpen({ state: "Extended" })).toBe(true);
        expect(isOpen({ state: "Answered" })).toBe(false);
        expect(isOpen({ state: "NotConsidered" })).toBe(false);
        expect(isOpen({ state: "Returned" })).toBe(false);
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

    it("filters by the returned ones and never closes an appeal as returned", () => {
        expect(appealStates).toContain("Returned");
        expect(appealOutcomes).not.toContain("Returned");
    });

    it("offers a return and a refusal to consider of an appeal, never of a request", () => {
        const appeal = makeAppeal();
        expect(offeredActions(appeal)).toEqual(["assign", "close", "extend", "shorten", "redirect", "planReturn", "return", "setAside"]);
        expect(offeredActions({ ...appeal, kind: "InformationRequest" })).toEqual(["assign", "close", "extend", "redirect"]);
    });

    it("offers the mark of a return once, and nothing without rights", () => {
        const planned = makeAppeal({ return: { reason: "Improper", returnBy: "2026-12-19", returnedOn: null } });
        expect(offeredActions(planned)).toContain("return");
        expect(offeredActions(planned)).not.toContain("planReturn");
        expect(offeredActions(makeAppeal({ rights: noAppealRights }))).toEqual([]);
        expect(offeredActions(makeAppeal({ rights: { ...noAppealRights, canReopen: true } }))).toEqual(["reopen"]);
    });

    it("leaves only a complaint aside as a late one", () => {
        expect(setAsideReasonsOf("Complaint")).toEqual(["Repeated", "LateComplaint"]);
        expect(setAsideReasonsOf("Statement")).toEqual(["Repeated"]);
    });

    it("knows the term of a return and what is after it", () => {
        const { rights } = makeAppeal();
        expect(returnTermOf(rights, "Improper")).toBe("2026-12-19");
        expect(returnTermOf(rights, "MissingData")).toBe("2026-12-14");
        expect(returnTermOf(rights, "")).toBeNull();
        expect(isAfterTerm("2026-12-19", "2026-12-19")).toBe(false);
        expect(isAfterTerm("2026-12-20", "2026-12-19")).toBe(true);
        expect(isAfterTerm("", "2026-12-19")).toBe(false);
        expect(isAfterTerm("2026-12-20", null)).toBe(false);
    });

    it("takes the notice of an extension up to its term and never a day to come", () => {
        const appeal = makeAppeal();
        const request = { ...appeal, rights: { ...appeal.rights, extensionNoticeBy: "2026-12-16" } };
        expect(lastNoticeDay(appeal, "2026-12-20")).toBe("2026-12-20");
        expect(lastNoticeDay(appeal, "2027-01-15")).toBe("2027-01-10");
        expect(lastNoticeDay(request, "2026-12-20")).toBe("2026-12-16");
        expect(lastNoticeDay(request, "2026-12-15")).toBe("2026-12-15");
    });

    it("tells a late return from a late forwarding", () => {
        expect(lateDeparture({ state: "Returned", isInTime: false })).toBe("returned");
        expect(lateDeparture({ state: "Redirected", isInTime: false })).toBe("redirected");
        expect(lateDeparture({ state: "Returned", isInTime: true })).toBeNull();
        expect(lateDeparture({ state: "Closed", isInTime: false })).toBeNull();
        expect(lateDeparture({ state: "Registered", isInTime: null })).toBeNull();
    });

    it("names the day of the week and knows the days off", () => {
        expect(weekdayOf("2027-01-30")).toBe("субота");
        expect(isDayOff("2027-01-30", [])).toBe(true);
        expect(isDayOff("2027-01-29", [])).toBe(false);
        expect(isDayOff("2027-01-29", [{ day: "2027-01-29" }])).toBe(true);
        expect(isDayOff("", [])).toBe(false);
    });

    it("refuses a period turned around or too long", () => {
        expect(isReportPeriod("2026-01-01", "2026-12-31")).toBe(true);
        expect(isReportPeriod("2026-02-01", "2026-01-01")).toBe(false);
        expect(isReportPeriod("2020-01-01", "2026-01-01")).toBe(false);
        expect(isReportPeriod("", "2026-01-01")).toBe(false);
    });

    it("calls only a text that is one phone number", () => {
        expect(phoneLinkOf("+380 (44) 000-91-88")).toBe("tel:+380440009188");
        expect(phoneLinkOf("044 000 91 88")).toBe("tel:0440009188");
        expect(phoneLinkOf("044 000-91-88, 050 000-91-88")).toBeNull();
        expect(phoneLinkOf("044 000-91-88 дод. 12")).toBeNull();
        expect(phoneLinkOf("немає")).toBeNull();
    });
});
