import { i18n } from "@lingui/core";
import { describe, expect, it } from "vitest";
import { makeRunning, makeWindow, testNow } from "@/features/admin/testing/maintenance";
import { distanceText, formOf, kyivMoment, momentText, planProblems, questionOf, requestOf, stageOf, type PlanForm } from "./maintenance";

/** What the server allows. */
const limits = { longestWindowHours: 72, longestNoticeDays: 90 };

/**
 * A filled form of a new window: 28 December, 22:00 to 23:30, announced at once.
 * @param overrides The values to change.
 * @returns The values.
 */
function makeForm(overrides: Partial<PlanForm> = {}): PlanForm {
    return {
        ...formOf(null, testNow),
        startDay: "2026-12-28",
        startTime: "22:00",
        endDay: "2026-12-28",
        endTime: "23:30",
        ...overrides,
    };
}

/**
 * The problems of a new plan as a person reads them.
 * @param overrides The values to change.
 * @returns The fields with their messages.
 */
function problemsOf(overrides: Partial<PlanForm>): [string, string][] {
    return planProblems(makeForm(overrides), null, limits, testNow).map(({ field, message }) => [field, i18n._(message)]);
}

describe("kyivMoment", () => {
    it("reads winter and summer time", () => {
        expect(kyivMoment("2026-12-28", "22:00")?.toISOString()).toBe("2026-12-28T20:00:00.000Z");
        expect(kyivMoment("2026-07-01", "22:00")?.toISOString()).toBe("2026-07-01T19:00:00.000Z");
    });

    it("knows no moment the clocks skip and takes the first of two", () => {
        expect(kyivMoment("2026-03-29", "03:30")).toBeNull();
        expect(kyivMoment("2026-03-29", "04:00")?.toISOString()).toBe("2026-03-29T01:00:00.000Z");
        expect(kyivMoment("2026-10-25", "03:30")?.toISOString()).toBe("2026-10-25T00:30:00.000Z");
    });

    it("needs both the day and the time", () => {
        expect(kyivMoment("", "22:00")).toBeNull();
        expect(kyivMoment("2026-12-28", "")).toBeNull();
    });
});

describe("planProblems", () => {
    it("accepts a plan within the limits", () => {
        expect(problemsOf({})).toEqual([]);
    });

    it("asks for what is missing", () => {
        expect(problemsOf({ startDay: "", endTime: "" })).toEqual([
            ["startDay", "Вкажіть день."],
            ["endTime", "Вкажіть час."],
        ]);
    });

    it("refuses an end that is not after the start, a start in the past and a late announcement", () => {
        expect(problemsOf({ endTime: "22:00" })).toEqual([["endDay", "Кінець має бути пізнішим за початок."]]);
        expect(problemsOf({ startDay: "2026-12-27", startTime: "21:00" })[0]?.[0]).toBe("startDay");
        expect(problemsOf({ announce: "later", announceDay: "2026-12-28", announceTime: "22:00" })).toEqual([
            ["announceDay", "Попередження має з'явитися до початку."],
        ]);
    });

    it("holds the plan to the limits of the server", () => {
        expect(problemsOf({ endDay: "2027-01-01" })).toEqual([["endDay", "Обслуговування може тривати не довше ніж 72 години."]]);
        expect(problemsOf({ startDay: "2027-05-01", endDay: "2027-05-01" })).toEqual([
            ["startDay", "Обслуговування можна запланувати не більше ніж на 90 днів наперед."],
        ]);
    });
});

describe("requestOf", () => {
    it("sends nothing for the moments that mean now", () => {
        expect(requestOf(makeForm({ start: "now" }), null, testNow)).toEqual({
            mode: "ReadOnly",
            startsAt: null,
            endsAt: "2026-12-28T21:30:00.000Z",
            announcedFrom: null,
            endsAutomatically: false,
            messageUk: null,
            messageEn: null,
        });
    });

    it("keeps the start and the announcement of a window that has begun, to the second", () => {
        const window = makeRunning({ startsAt: "2026-12-27T19:00:42Z" });
        const request = requestOf({ ...formOf(window, testNow), endTime: "23:45" }, window, testNow);

        expect(request).toMatchObject({
            startsAt: "2026-12-27T19:00:42.000Z",
            announcedFrom: "2026-12-27T10:00:00.000Z",
            endsAt: "2026-12-27T21:45:00.000Z",
        });
    });

    it("keeps since when people have been told", () => {
        const window = makeWindow();

        expect(requestOf(formOf(window, testNow), window, testNow).announcedFrom).toBe("2026-12-27T10:00:00.000Z");
    });
});

describe("questionOf", () => {
    it("asks about a start now and about a full closure, once", () => {
        const closed = makeWindow({ mode: "Full" });

        expect(questionOf(makeForm(), null, testNow)).toBeNull();
        expect(questionOf(makeForm({ start: "now" }), null, testNow)).not.toBeNull();
        expect(questionOf(makeForm({ mode: "Full" }), null, testNow)).not.toBeNull();
        expect(questionOf(formOf(closed, testNow), closed, testNow)).toBeNull();
    });
});

describe("stageOf", () => {
    it("follows the clock", () => {
        expect(stageOf(makeWindow({ announcedFrom: "2026-12-28T10:00:00Z" }), testNow)).toBe("Planned");
        expect(stageOf(makeWindow(), testNow)).toBe("Announced");
        expect(stageOf(makeRunning({ mode: "Full" }), testNow)).toBe("Full");
        expect(stageOf(makeRunning({ endsAt: "2026-12-27T19:30:00Z" }), testNow)).toBe("ReadOnly");
        expect(stageOf(makeRunning({ endsAt: "2026-12-27T19:30:00Z", endsAutomatically: true }), testNow)).toBeNull();
        expect(stageOf(makeWindow({ isOpen: false }), testNow)).toBeNull();
    });
});

describe("the texts", () => {
    it("tell a moment and how far it is", () => {
        expect(momentText(new Date("2026-12-28T20:00:00Z"), testNow)).toBe("28 грудня, 22:00");
        expect(distanceText(new Date("2026-12-28T01:00:00Z"), testNow)).toBe("через 5 годин");
        expect(distanceText(new Date("2026-12-27T19:48:00Z"), testNow)).toBe("12 хвилин тому");
        expect(distanceText(new Date("2026-12-27T20:00:05Z"), testNow)).toBe("через 1 хвилину");
    });
});
