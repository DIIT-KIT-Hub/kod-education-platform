import type { MessageDescriptor } from "@lingui/core";
import { msg, plural } from "@lingui/core/macro";
import type { MaintenanceLimitsDto, MaintenanceRequestDto, MaintenanceWindowDto } from "@/features/admin/api/maintenanceApi";
import { formatClock, formatDate, formatDateTime, formattingLocale, kyivDay } from "@/shared/i18n/format";

/** The longest message to the people (matches MaintenanceWindow.MessageMaxLength). */
export const messageLimit = 500;

/** The milliseconds of a minute. */
const minute = 60_000;

/** The milliseconds of an hour. */
const hour = 60 * minute;

/** The milliseconds of a day. */
const day = 24 * hour;

/**
 * The values of the form of a window: days as `yyyy-MM-dd` and times as `HH:mm`, both of Kyiv.
 */
export type PlanForm = {
    /** What is closed. */
    mode: "ReadOnly" | "Full";
    /** Whether it begins at once or at the given moment. */
    start: "now" | "later";
    /** The day of the start. */
    startDay: string;
    /** The time of the start. */
    startTime: string;
    /** The day of the planned end. */
    endDay: string;
    /** The time of the planned end. */
    endTime: string;
    /** Whether it is announced at once or from the given moment. */
    announce: "now" | "later";
    /** The day the announcement appears. */
    announceDay: string;
    /** The time the announcement appears. */
    announceTime: string;
    /** Whether it ends by itself. */
    endsAutomatically: boolean;
    /** The message in Ukrainian. */
    messageUk: string;
    /** The message in English. */
    messageEn: string;
};

/**
 * Where an open window stands: nobody is told of a planned one yet, an announced one is on every page.
 */
export type WindowStage = "Planned" | "Announced" | "ReadOnly" | "Full";

/**
 * The moments a form names; null where it names none yet or one that does not exist.
 */
export interface PlanMoments {
    /** Whether the window has begun already: its start and its announcement stand. */
    readonly begun: boolean;
    /** The start. */
    readonly start: Date | null;
    /** The planned end. */
    readonly end: Date | null;
    /** Since when people are told. */
    readonly announced: Date | null;
}

/**
 * What is wrong with a field of the form.
 */
export interface PlanProblem {
    /** The field. */
    readonly field: keyof PlanForm;
    /** What to do about it. */
    readonly message: MessageDescriptor;
}

/**
 * The question before a plan that stops the work of everybody.
 */
export interface PlanQuestion {
    /** The question. */
    readonly title: MessageDescriptor;
    /** Whom it touches and how. */
    readonly text: MessageDescriptor;
    /** The confirming button. */
    readonly confirmText: MessageDescriptor;
}

/**
 * How far the clock of Kyiv is ahead of UTC at a moment.
 * @param moment The moment, in milliseconds.
 * @returns The difference in milliseconds.
 */
function offsetAt(moment: number): number {
    const whole = Math.floor(moment / minute) * minute;
    const date = new Date(whole);
    return Date.parse(`${kyivDay(date)}T${formatClock(date.toISOString())}:00Z`) - whole;
}

/**
 * The moment of a day and a time of Kyiv.
 * @param dayText The day (`yyyy-MM-dd`).
 * @param timeText The time (`HH:mm`).
 * @returns The moment; the first of the two in the night the clocks go back; null when something is missing or the clocks
 * skip that time in spring.
 */
export function kyivMoment(dayText: string, timeText: string): Date | null {
    const clock = timeText.slice(0, 5);
    const local = Date.parse(`${dayText}T${clock}:00Z`);
    if (dayText === "" || clock === "" || Number.isNaN(local)) {
        return null;
    }

    // The offset of the day before and of the day after: they differ only around a change of the clocks.
    const moments = [offsetAt(local - day), offsetAt(local + day)]
        .map((offset) => local - offset)
        .filter((moment) => moment + offsetAt(moment) === local);
    return moments.length === 0 ? null : new Date(Math.min(...moments));
}

/**
 * The moment the fields name; a moment that was not changed keeps its seconds.
 * @param dayText The day.
 * @param timeText The time.
 * @param saved The moment the fields were filled from, if any.
 * @returns The moment, or null.
 */
function momentOf(dayText: string, timeText: string, saved: string | undefined): Date | null {
    if (saved !== undefined && kyivDay(new Date(saved)) === dayText && formatClock(saved) === timeText.slice(0, 5)) {
        return new Date(saved);
    }

    return kyivMoment(dayText, timeText);
}

/**
 * Whether a window has begun.
 * @param window The window.
 * @param now The server's time.
 * @returns True from its start on.
 */
export function hasBegun(window: MaintenanceWindowDto, now: Date): boolean {
    return Date.parse(window.startsAt) <= now.getTime();
}

/**
 * Whether the planned end has passed.
 * @param window The window.
 * @param now The server's time.
 * @returns True from the planned end on.
 */
export function isPastEnd(window: MaintenanceWindowDto, now: Date): boolean {
    return Date.parse(window.endsAt) <= now.getTime();
}

/**
 * Where an open window stands by the clock.
 * @param window The window.
 * @param now The server's time.
 * @returns Its stage, or null when it is over (one that ends by itself is over at its planned end, before anything is
 * written about it).
 */
export function stageOf(window: MaintenanceWindowDto, now: Date): WindowStage | null {
    if (!window.isOpen || (window.endsAutomatically && isPastEnd(window, now))) {
        return null;
    }

    if (hasBegun(window, now)) {
        return window.mode;
    }

    return Date.parse(window.announcedFrom) <= now.getTime() ? "Announced" : "Planned";
}

/**
 * The first values of the form.
 * @param window The window to change; null for a new one, whose days and times a person always names.
 * @param now The server's time.
 * @returns The values.
 */
export function formOf(window: MaintenanceWindowDto | null, now: Date): PlanForm {
    if (window === null) {
        return {
            mode: "ReadOnly",
            start: "later",
            startDay: "",
            startTime: "",
            endDay: "",
            endTime: "",
            announce: "now",
            announceDay: "",
            announceTime: "",
            endsAutomatically: false,
            messageUk: "",
            messageEn: "",
        };
    }

    const isAnnounced = Date.parse(window.announcedFrom) <= now.getTime();
    const start = dayAndTime(window.startsAt);
    const end = dayAndTime(window.endsAt);
    const announced = isAnnounced ? { day: "", time: "" } : dayAndTime(window.announcedFrom);
    return {
        mode: window.mode,
        start: "later",
        startDay: start.day,
        startTime: start.time,
        endDay: end.day,
        endTime: end.time,
        announce: isAnnounced ? "now" : "later",
        announceDay: announced.day,
        announceTime: announced.time,
        endsAutomatically: window.endsAutomatically,
        messageUk: window.messageUk ?? "",
        messageEn: window.messageEn ?? "",
    };
}

/**
 * The day and the time of a moment, as the fields hold them.
 * @param moment The ISO moment.
 * @returns The day and the time of Kyiv.
 */
function dayAndTime(moment: string): { readonly day: string; readonly time: string } {
    return { day: kyivDay(new Date(moment)), time: formatClock(moment) };
}

/**
 * The moments a form names.
 * @param form The values.
 * @param window The window being changed, or null.
 * @param now The server's time.
 * @returns The moments.
 */
export function momentsOf(form: PlanForm, window: MaintenanceWindowDto | null, now: Date): PlanMoments {
    const end = momentOf(form.endDay, form.endTime, window?.endsAt);
    if (window !== null && hasBegun(window, now)) {
        return { begun: true, start: new Date(window.startsAt), end, announced: new Date(window.announcedFrom) };
    }

    if (form.start === "now") {
        return { begun: false, start: now, end, announced: now };
    }

    const start = momentOf(form.startDay, form.startTime, window?.startsAt);
    if (form.announce === "later") {
        return { begun: false, start, end, announced: momentOf(form.announceDay, form.announceTime, window?.announcedFrom) };
    }

    // "At once" of a window people already know of changes nothing about when they were told.
    const isAnnounced = window !== null && Date.parse(window.announcedFrom) <= now.getTime();
    return { begun: false, start, end, announced: isAnnounced ? new Date(window.announcedFrom) : now };
}

/**
 * What the server is asked for.
 * @param form The checked values.
 * @param window The window being changed, or null.
 * @param now The server's time.
 * @returns The body; a null start or announcement means "now".
 */
export function requestOf(form: PlanForm, window: MaintenanceWindowDto | null, now: Date): MaintenanceRequestDto {
    const { begun, start, end, announced } = momentsOf(form, window, now);
    const isNow = !begun && form.start === "now";
    const isAnnouncedNow = announced === null || announced.getTime() === now.getTime();
    return {
        mode: form.mode,
        startsAt: isNow ? null : (start?.toISOString() ?? null),
        endsAt: end?.toISOString() ?? "",
        announcedFrom: isNow || isAnnouncedNow ? null : announced.toISOString(),
        endsAutomatically: form.endsAutomatically,
        messageUk: form.messageUk.trim() || null,
        messageEn: form.messageEn.trim() || null,
    };
}

/**
 * What a pair of fields lacks to name a moment.
 * @param name The first part of the names of the fields.
 * @param dayText The day.
 * @param timeText The time.
 * @returns The problems.
 */
function missing(name: "start" | "end" | "announce", dayText: string, timeText: string): readonly PlanProblem[] {
    const problems: PlanProblem[] = [];
    if (dayText === "") {
        problems.push({ field: `${name}Day`, message: msg`Вкажіть день.` });
    }

    if (timeText === "") {
        problems.push({ field: `${name}Time`, message: msg`Вкажіть час.` });
    }

    return problems.length > 0
        ? problems
        : [{ field: `${name}Time`, message: msg`Такого часу цього дня немає: годинники переводять уперед. Вкажіть інший.` }];
}

/**
 * Checks a plan by the server's rules, so a person learns of a mistake beside its field.
 * @param form The values.
 * @param window The window being changed, or null.
 * @param limits What the server allows; unknown until it is read (the server then checks alone).
 * @param now The server's time.
 * @returns The problems; none when the plan may be sent.
 */
export function planProblems(
    form: PlanForm,
    window: MaintenanceWindowDto | null,
    limits: MaintenanceLimitsDto | undefined,
    now: Date,
): readonly PlanProblem[] {
    const { begun, start, end, announced } = momentsOf(form, window, now);
    const isLater = !begun && form.start === "later";
    const problems: PlanProblem[] = [];

    if (start === null) {
        problems.push(...missing("start", form.startDay, form.startTime));
    } else if (isLater && start <= now) {
        problems.push({ field: "startDay", message: msg`Цей час уже минув. Вкажіть пізніший або оберіть «Зараз».` });
    } else if (isLater && limits && start.getTime() - now.getTime() > limits.longestNoticeDays * day) {
        const days = limits.longestNoticeDays;
        problems.push({
            field: "startDay",
            message: msg`Обслуговування можна запланувати не більше ніж на ${plural(days, { one: "# день", few: "# дні", many: "# днів", other: "# дня" })} наперед.`,
        });
    }

    if (end === null) {
        problems.push(...missing("end", form.endDay, form.endTime));
    } else if (end <= now) {
        problems.push({ field: "endDay", message: msg`Плановий кінець уже минув. Вкажіть пізніший час.` });
    } else if (start !== null && end <= start) {
        problems.push({ field: "endDay", message: msg`Кінець має бути пізнішим за початок.` });
    } else if (start !== null && limits && end.getTime() - start.getTime() > limits.longestWindowHours * hour) {
        const hours = limits.longestWindowHours;
        problems.push({
            field: "endDay",
            message: msg`Обслуговування може тривати не довше ніж ${plural(hours, { one: "# годину", few: "# години", many: "# годин", other: "# години" })}.`,
        });
    }

    if (isLater && form.announce === "later") {
        if (announced === null) {
            problems.push(...missing("announce", form.announceDay, form.announceTime));
        } else if (start !== null && announced >= start) {
            problems.push({ field: "announceDay", message: msg`Попередження має з'явитися до початку.` });
        }
    }

    return problems;
}

/**
 * The question to ask before a plan is sent: about one that begins at once, and about a full closure nobody confirmed yet.
 * @param form The checked values.
 * @param window The window being changed, or null.
 * @param now The server's time.
 * @returns The question, or null when the plan needs none.
 */
export function questionOf(form: PlanForm, window: MaintenanceWindowDto | null, now: Date): PlanQuestion | null {
    const { begun, start } = momentsOf(form, window, now);
    const isClosing = form.mode === "Full" && window?.mode !== "Full";
    if (begun ? isClosing : form.start === "now") {
        return form.mode === "Full"
            ? {
                  title: msg`Закрити кабінет зараз?`,
                  text: msg`Кабінет одразу закриється для всіх користувачів усіх організацій. Працювати зможуть лише адміністратори платформи, які ввімкнуть обхід.`,
                  confirmText: msg`Закрити зараз`,
              }
            : {
                  title: msg`Почати обслуговування зараз?`,
                  text: msg`Усі користувачі всіх організацій одразу зможуть лише читати. Те, що вони саме редагують, не збережеться до кінця обслуговування.`,
                  confirmText: msg`Почати зараз`,
              };
    }

    if (!isClosing || start === null) {
        return null;
    }

    const from = momentText(start, now);
    return {
        title: msg`Запланувати повне закриття?`,
        text: msg`Із ${from} кабінет буде закрито для всіх користувачів усіх організацій, доки обслуговування не завершиться.`,
        confirmText: msg`Запланувати закриття`,
    };
}

/**
 * A moment in a sentence («28 грудня, 22:00»), with the year when it is another one.
 * @param moment The moment.
 * @param now The server's time.
 * @returns The text.
 */
export function momentText(moment: Date, now: Date): string {
    const iso = moment.toISOString();
    const isThisYear = kyivDay(moment).slice(0, 4) === kyivDay(now).slice(0, 4);
    const date = isThisYear
        ? new Intl.DateTimeFormat(formattingLocale(), { timeZone: "Europe/Kyiv", day: "numeric", month: "long" }).format(moment)
        : formatDate(iso);
    return `${date}, ${formatClock(iso)}`;
}

/**
 * A moment after another one in a sentence: the time alone on the same day.
 * @param moment The later moment.
 * @param after The earlier one.
 * @param now The server's time.
 * @returns The text.
 */
export function untilText(moment: Date, after: Date, now: Date): string {
    return kyivDay(moment) === kyivDay(after) ? formatClock(moment.toISOString()) : momentText(moment, now);
}

/**
 * The planned time of a window in a table («28.12.2026, 22:00 – 23:30»).
 * @param window The window.
 * @returns The text.
 */
export function plannedTime(window: MaintenanceWindowDto): string {
    const isOneDay = kyivDay(new Date(window.startsAt)) === kyivDay(new Date(window.endsAt));
    return `${formatDateTime(window.startsAt)} – ${isOneDay ? formatClock(window.endsAt) : formatDateTime(window.endsAt)}`;
}

/**
 * The distance to a moment in words («через 5 годин», «12 хвилин тому»).
 * @param moment The moment.
 * @param now The server's time.
 * @returns The text.
 */
export function distanceText(moment: Date, now: Date): string {
    const left = moment.getTime() - now.getTime();
    const size = Math.abs(left);
    const [unit, name]: [number, Intl.RelativeTimeFormatUnit] =
        size >= 2 * day ? [day, "day"] : size >= 2 * hour ? [hour, "hour"] : [minute, "minute"];

    // Never «через 0 хвилин»: the last minute counts as one.
    const count = Math.max(1, Math.round(size / unit));
    return new Intl.RelativeTimeFormat(formattingLocale(), { numeric: "always" }).format(left < 0 ? -count : count, name);
}
