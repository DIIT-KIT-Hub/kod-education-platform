import type { DocumentScope, DocumentStatus } from "@/shared/api/schema";

/** The states, in the order of the filter (the archived documents have a section of their own). */
export const registerStatuses: readonly DocumentStatus[] = ["Draft", "InSigning", "Signed", "Approved", "Rejected", "Annulled"];

/** A filter that may stand in the row of the register, in sight without opening the panel. */
export type QuickFilter = "status" | "type" | "signed" | "overdue";

/**
 * The filters each section keeps in its row: with the switch of the search in the texts never more than three controls.
 * What a section does not name here is in the panel, or makes no sense there ({@link filtersByStatus}, {@link filtersOverdue}).
 */
export const quickFilters: Record<DocumentScope, readonly QuickFilter[]> = {
    AwaitingMe: ["type", "overdue"],
    Authored: ["status", "type"],
    Involved: ["status", "type"],
    SignedByMe: ["type", "signed"],
    Accessible: ["status", "type"],
    Archive: ["type"],
};

/**
 * Whether the documents of a section differ by their state: every document waiting for somebody is on a route now, and the
 * archived ones have the archive's state.
 * @param scope The section.
 * @returns The answer.
 */
export function filtersByStatus(scope: DocumentScope): boolean {
    return scope !== "Archive" && scope !== "AwaitingMe";
}

/**
 * Whether a section may hold documents somebody is late with: nothing in the archive waits for anybody.
 * @param scope The section.
 * @returns The answer.
 */
export function filtersOverdue(scope: DocumentScope): boolean {
    return scope !== "Archive";
}
