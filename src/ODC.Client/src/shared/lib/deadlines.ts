import { kyivDay } from "@/shared/i18n/format";

/** The milliseconds of a calendar day (the days are compared as dates, so no daylight saving time gets in between). */
const dayLength = 86_400_000;

/**
 * How many calendar days of Kyiv lie between two moments.
 * @param from The earlier moment.
 * @param to The later one.
 * @returns The days; a negative number when the moments stand the other way round.
 */
export function daysBetween(from: Date, to: Date): number {
    return Math.round((Date.parse(kyivDay(to)) - Date.parse(kyivDay(from))) / dayLength);
}

/**
 * How many days are left until a deadline (the end of its day).
 * @param dueAt The deadline.
 * @param now The current time.
 * @returns The days: 0 on the last day, a negative number once it has passed.
 */
export function daysLeft(dueAt: string, now: Date = new Date()): number {
    return daysBetween(now, new Date(dueAt));
}

/**
 * How many days something has been waiting.
 * @param since When it began.
 * @param now The current time.
 * @returns The days; 0 when it began today.
 */
export function daysWaiting(since: string, now: Date = new Date()): number {
    return Math.max(0, daysBetween(new Date(since), now));
}

/**
 * A day of the calendar some days away from another one.
 * @param day The day (`yyyy-MM-dd`).
 * @param days How many days later.
 * @returns The day (`yyyy-MM-dd`).
 */
export function dayAfter(day: string, days: number): string {
    return new Date(Date.parse(day) + days * dayLength).toISOString().slice(0, 10);
}
