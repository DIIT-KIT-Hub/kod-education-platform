import type { AppealDto, AppealKind, AppealOutcome, AppealState, AppealWay } from "@/shared/api/schema";
import { dayAfter } from "@/shared/lib/deadlines";
import type { BadgeTone } from "@/shared/ui/Badge";

/** The longest note, reason or explanation of a step (matches Appeal.NoteMaxLength). */
export const maxNoteLength = 1000;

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
    "NotConsidered",
];

/** The outcomes a closed appeal may have. */
export const appealOutcomes: readonly AppealOutcome[] = ["Satisfied", "Explained", "Refused", "Redirected", "Other"];

/** How the state of an appeal looks. */
export const appealStateTones: Record<AppealState, BadgeTone> = {
    Registered: "outline",
    InWork: "neutral",
    Extended: "warning",
    Redirected: "dashed",
    Answered: "success",
    NotConsidered: "dashed",
    Closed: "success",
};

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
