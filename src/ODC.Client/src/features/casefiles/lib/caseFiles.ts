import type { BadgeTone } from "@/shared/ui/Badge";
import type { CaseFileState, CaseRetentionKind, DestructionActState } from "@/shared/api/schema";

/** The first and the last year of a nomenclature (match CaseFile.EarliestYear and LatestYear). */
export const caseYears = { first: 1990, last: 2100 } as const;

/** The longest retention period in years (matches CaseRetention.MaxYears). */
export const maxRetentionYears = 75;

/** The most cases of one act (matches DestructionAct.MaxCases). */
export const maxCasesOfAct = 100;

/** The longest reason of a hold or of a refusal, and the longest note of an act (match the server). */
export const maxReasonLength = 1000;

/** The states of a case in the order of its life. */
export const caseFileStates: readonly CaseFileState[] = ["Open", "Closed", "Transferred", "Destroying", "Destroyed"];

/** The kinds of retention in the order the form offers them. */
export const caseRetentionKinds: readonly CaseRetentionKind[] = ["Years", "Permanent", "UntilNoLongerNeeded"];

/** How the state of a case looks. */
export const caseFileStateTones: Record<CaseFileState, BadgeTone> = {
    Open: "outline",
    Closed: "neutral",
    Transferred: "success",
    Destroying: "danger",
    Destroyed: "dashed",
};

/** How the state of an act looks. */
export const destructionActStateTones: Record<DestructionActState, BadgeTone> = {
    Pending: "outline",
    Approved: "warning",
    Refused: "dashed",
    Cancelled: "dashed",
    Executing: "danger",
    Executed: "neutral",
};

/**
 * What a retention period is sorted by, from the shortest to the longest: until the need is over, the years, for ever.
 * @param kind How the period is set.
 * @param years The years, if it is counted in them.
 * @returns The number to compare.
 */
export function retentionLength(kind: CaseRetentionKind, years: number | null): number {
    return kind === "Permanent" ? Number.MAX_SAFE_INTEGER : (years ?? 0);
}

/**
 * Whether a case may go into an act of destruction: a held one may not.
 * @param item The case.
 * @returns Whether it may be chosen.
 */
export function canBeDestroyed(item: { readonly isHeld: boolean; readonly isInAct: boolean; readonly canKeep: boolean }): boolean {
    return item.canKeep && !item.isHeld && !item.isInAct;
}
