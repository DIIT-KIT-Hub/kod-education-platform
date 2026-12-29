import { i18n } from "@lingui/core";
import { afterEach, describe, expect, it } from "vitest";
import {
    formatAgo,
    formatClock,
    formatDate,
    formatDateTime,
    formatDay,
    formatDuration,
    formatExactMoment,
    formatFileSize,
    formatNearMoment,
    formatNumber,
    formatShortMoment,
    formattingLocale,
    kyivDay,
    kyivHour,
} from "./format";

afterEach(() => {
    i18n.activate("uk");
});

describe("formatDay", () => {
    it("writes a short date in Kyiv time, or a dash for none", () => {
        i18n.activate("uk");
        expect(formatDay("2026-10-28T23:30:00Z")).toBe("29.10.2026");
        i18n.activate("en");
        expect(formatDay("2026-10-28T23:30:00Z")).toBe("29 Oct 2026");
        expect(formatDay(null)).toBe("—");
    });
});

describe("formatDate", () => {
    it("writes a Ukrainian date in Kyiv time without the year abbreviation", () => {
        i18n.activate("uk");
        expect(formatDate("2026-10-28T23:30:00Z")).toBe("29 жовтня 2026");
        expect(formatDateTime("2026-10-28T23:30:00Z")).toBe("29.10.2026, 01:30");
    });

    it("writes an English date", () => {
        i18n.activate("en");
        expect(formatDate("2026-10-28T23:30:00Z")).toBe("29 October 2026");
    });

    it("shows a dash for no date", () => {
        expect(formatDate(null)).toBe("—");
        expect(formatDate(undefined)).toBe("—");
        expect(formatDate("")).toBe("—");
    });
});

describe("formatDuration", () => {
    it("takes the largest unit that fits", () => {
        expect(formatDuration(60)).toBe("1 хвилина");
        expect(formatDuration(7 * 3600)).toBe("7 годин");
        expect(formatDuration(2.5 * 86_400)).toBe("2,5 дня");
    });

    it("says that a length is under a minute instead of writing zero", () => {
        expect(formatDuration(0)).toBe("менше хвилини");
        expect(formatDuration(59.9)).toBe("менше хвилини");
    });
});

describe("formatDateTime", () => {
    it("writes an English date and time in Kyiv time", () => {
        i18n.activate("en");

        expect(formatDateTime("2026-10-28T23:30:00Z")).toMatch(/29 Oct 2026.*01:30/);
    });

    it("shows a dash for no moment and uses the winter and summer offsets of Kyiv", () => {
        expect(formatDateTime(null)).toBe("—");
        expect(formatDateTime("2026-01-15T10:00:00Z")).toBe("15.01.2026, 12:00");
        expect(formatDateTime("2026-07-15T10:00:00Z")).toBe("15.07.2026, 13:00");
    });
});

describe("formatExactMoment", () => {
    it("writes the seconds and their thousandths in Kyiv time", () => {
        expect(formatExactMoment("2026-12-29T11:18:31.1056978+00:00")).toBe("29.12.2026, 13:18:31,105");
    });
});

describe("formattingLocale and formatNumber", () => {
    it("follows the interface language", () => {
        expect(formattingLocale()).toBe("uk-UA");
        expect(formatNumber(1234567).replace(/\s/gu, " ")).toBe("1 234 567");

        i18n.activate("en");
        expect(formattingLocale()).toBe("en-GB");
        expect(formatNumber(1234567)).toBe("1,234,567");
    });
});

describe("formatFileSize", () => {
    it("writes bytes, kilobytes and megabytes in Ukrainian", () => {
        expect(formatFileSize(0)).toBe("0 Б");
        expect(formatFileSize(512)).toBe("512 Б");
        expect(formatFileSize(1536)).toBe("1,5 КБ");
        expect(formatFileSize(5 * 1024 * 1024)).toBe("5 МБ");
    });

    it("writes the English units and keeps megabytes for anything larger", () => {
        i18n.activate("en");

        expect(formatFileSize(1023)).toBe("1,023 B");
        expect(formatFileSize(1536)).toBe("1.5 KB");
        expect(formatFileSize(3 * 1024 ** 3)).toBe("3,072 MB");
    });
});

describe("kyivHour and kyivDay", () => {
    it("read the clock and the calendar of Kyiv, not of the viewer", () => {
        const late = new Date("2026-10-28T23:30:00Z");

        expect(kyivHour(late)).toBe(1);
        expect(kyivDay(late)).toBe("2026-10-29");
        expect(kyivHour(new Date("2026-01-15T10:00:00Z"))).toBe(12);
        expect(kyivDay(new Date("2026-10-28T21:59:00Z"))).toBe("2026-10-28");
    });
});

describe("formatAgo", () => {
    const now = new Date("2026-10-31T12:00:00Z");

    /**
     * A moment some minutes before now.
     * @param minutes The distance.
     * @returns The ISO moment.
     */
    function before(minutes: number): string {
        return new Date(now.getTime() - minutes * 60_000).toISOString();
    }

    it("says «just now» within the first minute", () => {
        const relative = new Intl.RelativeTimeFormat("uk-UA", { numeric: "auto", style: "short" });

        expect(formatAgo(before(0), now)).toBe(relative.format(0, "second"));
    });

    it("counts minutes within the hour and hours within the day", () => {
        const relative = new Intl.RelativeTimeFormat("uk-UA", { numeric: "auto", style: "short" });

        expect(formatAgo(before(5), now)).toBe(relative.format(-5, "minute"));
        expect(formatAgo(before(59), now)).toBe(relative.format(-59, "minute"));
        expect(formatAgo(before(60), now)).toBe(relative.format(-1, "hour"));
        expect(formatAgo(before(150), now)).toBe(relative.format(-2, "hour"));
    });

    it("writes a date and time from a day on", () => {
        expect(formatAgo(before(24 * 60), now)).toBe(formatDateTime(before(24 * 60)));
        expect(formatAgo("2026-01-15T10:00:00Z", now)).toBe("15.01.2026, 12:00");
    });

    it("follows the English language", () => {
        i18n.activate("en");
        const relative = new Intl.RelativeTimeFormat("en-GB", { numeric: "auto", style: "short" });

        expect(formatAgo(before(5), now)).toBe(relative.format(-5, "minute"));
    });
});

describe("formatShortMoment and formatClock", () => {
    const now = new Date("2026-10-31T12:00:00Z");

    it("shows the hour for today", () => {
        expect(formatShortMoment("2026-10-31T09:05:00Z", now)).toBe("11:05");
        expect(formatClock("2026-10-31T09:05:00Z")).toBe("11:05");
    });

    it("shows the day and month for another day of this year", () => {
        expect(formatShortMoment("2026-03-05T10:00:00Z", now)).toMatch(/^5 бер/u);

        i18n.activate("en");
        expect(formatShortMoment("2026-03-05T10:00:00Z", now)).toMatch(/^5 Mar/u);
    });

    it("shows the whole date for another year", () => {
        expect(formatShortMoment("2025-10-25T10:00:00Z", now)).toBe("25.10.2025");

        i18n.activate("en");
        expect(formatShortMoment("2025-10-25T10:00:00Z", now)).toBe("25/10/2025");
    });

    it("compares days in Kyiv time: just after midnight there is already tomorrow", () => {
        // 22:30 UTC on the 30th is 00:30 on the 31st in Kyiv.
        expect(formatShortMoment("2026-10-30T22:30:00Z", now)).toBe("00:30");
    });
});

describe("formatNearMoment", () => {
    const now = new Date("2026-12-27T10:00:00Z");

    it("names the day only when it is another one in Kyiv", () => {
        expect(formatNearMoment("2026-12-27T20:00:00Z", now)).toBe("22:00");
        expect(formatNearMoment("2026-12-27T22:30:00Z", now)).toBe("28 грудня, 00:30");

        i18n.activate("en");
        expect(formatNearMoment("2026-12-27T22:30:00Z", now)).toBe("28 December, 00:30");
    });
});
