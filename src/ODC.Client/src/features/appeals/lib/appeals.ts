import type {
    AppealDto,
    AppealKind,
    AppealOutcome,
    AppealReturnReason,
    AppealRightsDto,
    AppealSetAsideReason,
    AppealState,
    AppealWay,
    RequestExtensionGround,
} from "@/shared/api/schema";
import { formattingLocale } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import type { BadgeTone } from "@/shared/ui/Badge";

/** The longest note, reason or explanation of a step (matches Appeal.NoteMaxLength). */
export const maxNoteLength = 1000;

/** The longest name and position of whoever decided (matches Appeal.DecidedByMaxLength). */
export const maxDecidedByLength = 200;

/** The most documents added to an appeal (matches Appeal.MaxFiles). */
export const maxFiles = 20;

/** How long ago an appeal being registered may have come, in days (matches AppealTerms.MaxDaysBefore). */
export const maxDaysBefore = 366;

/** The longest period of a report, in days (matches AppealReport.MaxDays). */
export const maxReportDays = 1830;

/** The kinds in the order the form offers them. */
export const appealKinds: readonly AppealKind[] = ["Statement", "Complaint", "Proposal", "InformationRequest"];

/** The ways an appeal comes, in the order the form offers them. */
export const appealWays: readonly AppealWay[] = ["InPerson", "Post", "Email", "Phone", "Electronic", "Forwarded"];

/** The states in the order of an appeal's life. */
export const appealStates: readonly AppealState[] = [
    "Registered",
    "InWork",
    "Extended",
    "Answered",
    "Closed",
    "Redirected",
    "Returned",
    "NotConsidered",
];

/** The outcomes an appeal may be closed with. "Returned" is not among them: only the return to the applicant gives it. */
export const appealOutcomes: readonly AppealOutcome[] = ["Satisfied", "Explained", "Refused", "Redirected", "Other"];

/** How the state of an appeal looks. */
export const appealStateTones: Record<AppealState, BadgeTone> = {
    Registered: "outline",
    InWork: "neutral",
    Extended: "warning",
    Redirected: "dashed",
    Answered: "success",
    NotConsidered: "dashed",
    Returned: "dashed",
    Closed: "success",
};

/** Why an appeal is returned to the applicant, in the order the forms offer it. */
export const returnReasons: readonly AppealReturnReason[] = ["Improper", "MissingData"];

/** Why the answer to a request may be put off, in the order the form offers it. */
export const extensionGrounds: readonly RequestExtensionGround[] = ["LargeVolume", "SearchInManyData"];

/** What the check of an appeal's form may find missing. */
export type FormGap = "name" | "address" | "matter" | "signature" | "contact";

/** What an appeal must have, in the order the check asks about it. */
export const formGaps: readonly FormGap[] = ["name", "address", "matter", "signature", "contact"];

/** The actions that open a dialog. */
export type AppealDialog =
    "assign" | "close" | "extend" | "shorten" | "redirect" | "planReturn" | "return" | "setAside" | "reopen" | "answer" | "file";

/**
 * The actions the card offers now, in its order. The documents have cards of their own.
 * @param appeal The appeal.
 * @returns The dialogs of the actions.
 */
export function offeredActions({ kind, rights, ...appeal }: Pick<AppealDto, "kind" | "rights" | "return">): readonly AppealDialog[] {
    // A request for information is never returned nor set aside, whatever the server says of an appeal.
    const isPetition = kind !== "InformationRequest";
    const mayReturn = isPetition && rights.returnImproperBy !== null;
    const offers: readonly (readonly [AppealDialog, boolean])[] = [
        ["assign", rights.canAssign],
        ["close", rights.canClose],
        ["extend", rights.extendUntil !== null],
        ["shorten", isPetition && rights.shortenUntil !== null],
        ["redirect", rights.redirectBy !== null],
        ["planReturn", mayReturn && appeal.return === null],
        ["return", mayReturn],
        ["setAside", isPetition && rights.canSetAside],
        ["reopen", rights.canReopen],
    ];
    return offers.filter(([, isOffered]) => isOffered).map(([dialog]) => dialog);
}

/**
 * Why an appeal of a kind may be left without consideration. An unsigned one is marked only when it is registered.
 * @param kind The kind.
 * @returns The reasons.
 */
export function setAsideReasonsOf(kind: AppealKind): readonly AppealSetAsideReason[] {
    return kind === "Complaint" ? ["Repeated", "LateComplaint"] : ["Repeated"];
}

/**
 * The last day an appeal is returned in time.
 * @param rights What the reader may do with it.
 * @param reason Why it is returned; an empty text while nothing is chosen.
 * @returns The day (`yyyy-MM-dd`), or null when there is none.
 */
export function returnTermOf(
    rights: Pick<AppealRightsDto, "returnImproperBy" | "returnIncompleteBy">,
    reason: AppealReturnReason | "",
): string | null {
    if (reason === "") {
        return null;
    }

    return reason === "Improper" ? rights.returnImproperBy : rights.returnIncompleteBy;
}

/**
 * Whether a day is after the last one allowed.
 * @param day The day (`yyyy-MM-dd`), or an empty text.
 * @param last The last day; null when nothing limits it.
 * @returns Whether it is late.
 */
export function isAfterTerm(day: string, last: string | null): boolean {
    return day !== "" && last !== null && day > last;
}

/**
 * The last day the applicant may have been told of an extension: of a request the day of the written notice, of an appeal
 * its deadline, and never a day to come.
 * @param appeal The appeal.
 * @param today Today in Kyiv.
 * @returns The day (`yyyy-MM-dd`).
 */
export function lastNoticeDay({ dueOn, rights }: Pick<AppealDto, "dueOn" | "rights">, today: string): string {
    const last = rights.extensionNoticeBy ?? dueOn;
    return last < today ? last : today;
}

/**
 * How the appeal left the organization after its term, when it did.
 * @param appeal The appeal.
 * @returns Which of the two was late, or null.
 */
export function lateDeparture({ state, isInTime }: Pick<AppealDto, "state" | "isInTime">): "returned" | "redirected" | null {
    if (isInTime !== false) {
        return null;
    }

    if (state === "Returned") {
        return "returned";
    }

    return state === "Redirected" ? "redirected" : null;
}

/**
 * The name of a day of the week in the interface language.
 * @param day The day (`yyyy-MM-dd`).
 * @returns The name («субота»).
 */
export function weekdayOf(day: string): string {
    return new Intl.DateTimeFormat(formattingLocale(), { timeZone: "UTC", weekday: "long" }).format(new Date(day));
}

/**
 * Whether nobody works on a day: a weekend or a day of the calendar.
 * @param day The day (`yyyy-MM-dd`), or an empty text.
 * @param daysOff The non-working days beside the weekends.
 * @returns Whether it is a day off.
 */
export function isDayOff(day: string, daysOff: readonly { readonly day: string }[]): boolean {
    if (day === "") {
        return false;
    }

    const weekday = new Date(day).getUTCDay();
    return weekday === 0 || weekday === 6 || daysOff.some((item) => item.day === day);
}

/**
 * The address that calls a phone. The field takes any text, so several numbers or a remark beside one give none: the digits
 * put together would call somebody else.
 * @param phone The phone as it was written down.
 * @returns The `tel:` address, or null when the text is not one number.
 */
export function phoneLinkOf(phone: string): string | null {
    const digits = phone.replaceAll(/\D/g, "");
    const isNumber = /^\s*\+?[\d\s().-]+$/u.test(phone) && digits.length >= 3 && digits.length <= 15;
    return isNumber ? `tel:${phone.includes("+") ? "+" : ""}${digits}` : null;
}

/**
 * Whether an appeal is still being worked on.
 * @param appeal The appeal.
 * @returns Whether it is.
 */
export function isOpen(appeal: Pick<AppealDto, "state">): boolean {
    return appeal.state === "Registered" || appeal.state === "InWork" || appeal.state === "Extended";
}

/**
 * Whether a day is one an appeal being registered may have come on.
 * @param day The day (`yyyy-MM-dd`).
 * @param today Today in Kyiv.
 * @returns Whether it is.
 */
export function mayHaveComeOn(day: string, today: string): boolean {
    return day !== "" && day <= today && day >= dayAfter(today, -maxDaysBefore);
}

/**
 * The time as the server reads it.
 * @param time The time of the field (`HH:mm`), or an empty text.
 * @returns The time (`HH:mm:ss`), or null without one.
 */
export function timeOf(time: string): string | null {
    if (time === "") {
        return null;
    }

    return time.length === 5 ? `${time}:00` : time;
}

/**
 * Whether a period may be asked for in a report.
 * @param from The first day (`yyyy-MM-dd`).
 * @param to The last day.
 * @returns Whether it may.
 */
export function isReportPeriod(from: string, to: string): boolean {
    return from !== "" && to !== "" && from <= to && to <= dayAfter(from, maxReportDays);
}
