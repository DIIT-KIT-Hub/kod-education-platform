import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";

/**
 * The time zone of the cabinet: dates are shown in Kyiv time wherever the user is.
 */
const timeZone = "Europe/Kyiv";

/**
 * The formatting locale of the interface language.
 * @returns The BCP 47 tag.
 */
export function formattingLocale(): string {
    return i18n.locale === "en" ? "en-GB" : "uk-UA";
}

/**
 * Formats a moment as a local date (e.g. «25 жовтня 2026», «25 October 2026»).
 * @param moment The ISO moment.
 * @returns The text, or «—» when empty.
 */
export function formatDate(moment: string | null | undefined): string {
    if (!moment) {
        return "—";
    }

    // Ukrainian dates end with the year abbreviation ("р."); the cabinet writes them without it.
    return new Intl.DateTimeFormat(formattingLocale(), { timeZone, day: "numeric", month: "long", year: "numeric" })
        .formatToParts(new Date(moment))
        .filter((part) => part.type !== "literal" || !part.value.includes("р."))
        .map((part) => part.value)
        .join("");
}

/**
 * Formats a moment as a short local date for a table cell (e.g. «25.10.2026», «25 Oct 2026»).
 * @param moment The ISO moment.
 * @returns The text, or «—» when empty.
 */
export function formatDay(moment: string | null | undefined): string {
    if (!moment) {
        return "—";
    }

    const options: Intl.DateTimeFormatOptions =
        i18n.locale === "en"
            ? { timeZone, day: "numeric", month: "short", year: "numeric" }
            : { timeZone, day: "2-digit", month: "2-digit", year: "numeric" };
    return new Intl.DateTimeFormat(formattingLocale(), options).format(new Date(moment));
}

/**
 * Formats a moment as a local date and time (e.g. «25.10.2026, 14:05», «25 Oct 2026, 14:05»).
 * @param moment The ISO moment.
 * @returns The text, or «—» when empty.
 */
export function formatDateTime(moment: string | null | undefined): string {
    if (!moment) {
        return "—";
    }

    const options: Intl.DateTimeFormatOptions =
        i18n.locale === "en"
            ? { timeZone, day: "numeric", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit", hourCycle: "h23" }
            : { timeZone, day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit", hourCycle: "h23" };
    return new Intl.DateTimeFormat(formattingLocale(), options).format(new Date(moment));
}

/**
 * Formats a moment to the thousandth of a second, for a record whose values may be closer than a minute (e.g.
 * «25.10.2026, 14:05:09,120»).
 * @param moment The ISO moment.
 * @returns The text.
 */
export function formatExactMoment(moment: string): string {
    return new Intl.DateTimeFormat(formattingLocale(), {
        timeZone,
        day: "2-digit",
        month: i18n.locale === "en" ? "short" : "2-digit",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
        second: "2-digit",
        fractionalSecondDigits: 3,
        hourCycle: "h23",
    }).format(new Date(moment));
}

/**
 * Formats a whole number in the interface language.
 * @param value The number.
 * @returns The text.
 */
export function formatNumber(value: number): string {
    return new Intl.NumberFormat(formattingLocale()).format(value);
}

/**
 * Formats a length of time in its largest fitting unit («2,5 дня», «7 годин», «12 хвилин»); one shorter than a minute is
 * said so, since «0 хвилин» reads as a mistake.
 * @param seconds The length in seconds.
 * @returns The text.
 */
export function formatDuration(seconds: number): string {
    if (seconds < 60) {
        return i18n._(msg`менше хвилини`);
    }

    const minutes = seconds / 60;
    const [value, unit] = minutes >= 24 * 60 ? [minutes / (24 * 60), "day"] : minutes >= 60 ? [minutes / 60, "hour"] : [minutes, "minute"];
    return new Intl.NumberFormat(formattingLocale(), {
        style: "unit",
        unit,
        unitDisplay: "long",
        maximumFractionDigits: unit === "day" ? 1 : 0,
    }).format(value);
}

/**
 * The hour of a moment in Kyiv time (greetings).
 * @param moment The moment.
 * @returns The hour, 0–23.
 */
export function kyivHour(moment: Date): number {
    return Number(new Intl.DateTimeFormat("en-GB", { timeZone, hour: "2-digit", hourCycle: "h23" }).format(moment));
}

/**
 * Formats a size in bytes («1,4 МБ», «1.4 MB»).
 * @param bytes The size.
 * @returns The text.
 */
export function formatFileSize(bytes: number): string {
    const units = i18n.locale === "en" ? ["B", "KB", "MB"] : ["Б", "КБ", "МБ"];
    let value = bytes;
    let unit = 0;
    while (value >= 1024 && unit < units.length - 1) {
        value /= 1024;
        unit++;
    }

    return `${new Intl.NumberFormat(formattingLocale(), { maximumFractionDigits: unit === 0 ? 0 : 1 }).format(value)} ${units[unit]}`;
}

/**
 * Formats a recent moment relative to now («щойно», «5 хв тому», «2 год тому»); older ones as a date and time.
 * @param moment The ISO moment.
 * @param now The current time.
 * @returns The text.
 */
export function formatAgo(moment: string, now: Date = new Date()): string {
    const minutes = Math.floor((now.getTime() - new Date(moment).getTime()) / 60_000);
    if (minutes >= 24 * 60) {
        return formatDateTime(moment);
    }

    const relative = new Intl.RelativeTimeFormat(formattingLocale(), { numeric: "auto", style: "short" });
    return minutes < 1
        ? relative.format(0, "second")
        : minutes < 60
          ? relative.format(-minutes, "minute")
          : relative.format(-Math.floor(minutes / 60), "hour");
}

/**
 * The calendar day of a moment in Kyiv time («2026-10-31»), for comparing days.
 * @param moment The moment.
 * @returns The day.
 */
export function kyivDay(moment: Date): string {
    return new Intl.DateTimeFormat("en-CA", { timeZone, year: "numeric", month: "2-digit", day: "2-digit" }).format(moment);
}

/**
 * Formats the time of a message: the hour today, the day this year, otherwise the date («14:05», «25 жовт.», «25.10.2025»).
 * @param moment The ISO moment.
 * @param now The current time.
 * @returns The text.
 */
export function formatShortMoment(moment: string, now: Date = new Date()): string {
    const date = new Date(moment);
    if (kyivDay(date) === kyivDay(now)) {
        return formatClock(moment);
    }

    const sameYear = kyivDay(date).slice(0, 4) === kyivDay(now).slice(0, 4);
    const options: Intl.DateTimeFormatOptions = sameYear
        ? { timeZone, day: "numeric", month: "short" }
        : { timeZone, day: "2-digit", month: "2-digit", year: "numeric" };
    return new Intl.DateTimeFormat(formattingLocale(), options).format(date);
}

/**
 * Formats a moment close to another one: the time alone on the same day in Kyiv, else with the day («14:05»,
 * «25 жовтня, 14:05»).
 * @param moment The ISO moment.
 * @param near The other moment (now, or the start of a period whose end is written).
 * @returns The text.
 */
export function formatNearMoment(moment: string, near: Date): string {
    const date = new Date(moment);
    const clock = formatClock(moment);
    if (kyivDay(date) === kyivDay(near)) {
        return clock;
    }

    return `${new Intl.DateTimeFormat(formattingLocale(), { timeZone, day: "numeric", month: "long" }).format(date)}, ${clock}`;
}

/**
 * Formats the hour and minute of a moment («14:05»).
 * @param moment The ISO moment.
 * @returns The text.
 */
export function formatClock(moment: string): string {
    return new Intl.DateTimeFormat(formattingLocale(), { timeZone, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(
        new Date(moment),
    );
}
