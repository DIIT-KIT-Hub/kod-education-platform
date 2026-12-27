import { describe, expect, it } from "vitest";
import { makeMaintenance } from "@/test/factories";
import { announcementOf, isNear, momentOf, untilNextChange, type MaintenanceMark } from "./phase";

/** The start of the window of these tests. */
const start = Date.parse("2026-12-27T20:00:00Z");

/** A minute in milliseconds. */
const minute = 60_000;

/** The end of the window. */
const end = start + 90 * minute;

/** The times of the window. */
const times = { startsAt: new Date(start).toISOString(), endsAt: new Date(end).toISOString() };

describe("the phase by the clock", () => {
    const status = makeMaintenance("Announced", { ...times, mode: "Full" });

    it("begins with the window and stays until somebody ends it", () => {
        expect(momentOf(status, start - 1)).toMatchObject({ phase: "Announced", minutesLeft: 1, overrun: false });
        expect(momentOf(status, start)).toMatchObject({ phase: "Full", minutesLeft: null, overrun: false });
        expect(momentOf(status, end - 1)).toMatchObject({ phase: "Full", overrun: false });
        expect(momentOf(status, end)).toMatchObject({ phase: "Full", overrun: true, window: { overrun: true } });
    });

    it("ends by itself only when the window does", () => {
        const automatic = makeMaintenance("ReadOnly", { ...times, endsAutomatically: true });

        expect(momentOf(automatic, end - 1).phase).toBe("ReadOnly");
        expect(momentOf(automatic, end)).toEqual({ phase: "None", window: null, overrun: false, minutesLeft: null });
    });

    it("is what the server said when there is no window", () => {
        expect(momentOf(makeMaintenance("None"), start).phase).toBe("None");
        expect(momentOf({ phase: "Full", window: null }, start).phase).toBe("Full");
    });
});

describe("the next change", () => {
    const status = makeMaintenance("Announced", times);

    it("is the last hour, then each minute of it, the start and the planned end", () => {
        expect(untilNextChange(status, start - 90 * minute)).toBe(30 * minute);
        expect(untilNextChange(status, start - 60 * minute)).toBe(minute);
        expect(untilNextChange(status, start - 4.5 * minute)).toBe(0.5 * minute);
        expect(untilNextChange(status, start - 1000)).toBe(1000);
        expect(untilNextChange(status, start)).toBe(90 * minute);
        expect(untilNextChange(status, end)).toBeNull();
        expect(untilNextChange(makeMaintenance("None"), start)).toBeNull();
    });

    it("calls the last hour near", () => {
        expect([isNear(61), isNear(60), isNear(1)]).toEqual([false, true, true]);
    });
});

describe("what a screen reader is told", () => {
    /**
     * An announced window some minutes before its start.
     * @param minutesLeft The minutes.
     * @returns The mark.
     */
    const before = (minutesLeft: number): MaintenanceMark => ({ known: true, phase: "Announced", minutesLeft });

    it("is only 60, 15, 5 and 2 minutes before the start", () => {
        const told = Array.from({ length: 70 }, (_, passed) => 70 - passed).filter(
            (left) => announcementOf(before(left + 1), before(left)) === "minutes",
        );

        expect(told).toEqual([60, 15, 5, 2]);
        // A tab that slept past a threshold tells it once it wakes.
        expect(announcementOf(before(20), before(9))).toBe("minutes");
    });

    it("is a new phase, but not the first answer", () => {
        const running: MaintenanceMark = { known: true, phase: "ReadOnly", minutesLeft: null };

        expect(announcementOf(before(1), running)).toBe("phase");
        expect(announcementOf(running, running)).toBeNull();
        expect(announcementOf({ known: false, phase: "None", minutesLeft: null }, running)).toBeNull();
    });
});
