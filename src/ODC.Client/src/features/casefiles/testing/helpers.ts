import type { Schemas } from "@/test/factories";

/**
 * A case of the list.
 * @param changes Changed fields.
 * @returns The row.
 */
export function makeCaseRow(changes: Partial<Schemas["CaseFileListItemDto"]> = {}): Schemas["CaseFileListItemDto"] {
    return {
        id: "case-1",
        year: 2026,
        index: "01-05",
        title: "Накази з кадрових питань",
        unitName: "Відділ кадрів",
        retentionKind: "Years",
        retentionYears: 5,
        state: "Open",
        documentCount: 3,
        retainUntil: null,
        isHeld: false,
        isInAct: false,
        canKeep: true,
        ...changes,
    };
}

/**
 * A case as its keeper, who may forbid its destruction too, sees it.
 * @param changes Changed fields.
 * @returns The card.
 */
export function makeCase(changes: Partial<Schemas["CaseFileDetailsDto"]> = {}): Schemas["CaseFileDetailsDto"] {
    return {
        id: "case-1",
        year: 2026,
        index: "01-05",
        title: "Накази з кадрових питань",
        organizationUnitId: "unit-1",
        unitName: "Відділ кадрів",
        retentionKind: "Years",
        retentionYears: 5,
        scheduleReference: "ст. 16",
        notes: null,
        state: "Open",
        documentCount: 3,
        closedAt: null,
        closedByName: null,
        retainUntil: null,
        hasExpired: false,
        transferredAt: null,
        transferredByName: null,
        actId: null,
        actName: null,
        destroyedAt: null,
        isHeld: false,
        holds: [],
        canKeep: true,
        canHold: true,
        revision: "1",
        ...changes,
    };
}

/**
 * An act that waits for both approvals.
 * @param changes Changed fields.
 * @returns The act.
 */
export function makeAct(changes: Partial<Schemas["DestructionActDto"]> = {}): Schemas["DestructionActDto"] {
    return {
        id: "act-1",
        name: "2026/3",
        state: "Pending",
        note: null,
        preparedByName: "Діловод Дарина",
        preparedAt: "2026-12-01T09:00:00Z",
        expertName: null,
        expertApprovedAt: null,
        headName: null,
        headApprovedAt: null,
        expiresAt: null,
        endedByName: null,
        endedAt: null,
        refusalReason: null,
        executedByName: null,
        executionStartedAt: null,
        executedAt: null,
        cases: [
            {
                caseFileId: "case-1",
                year: 2019,
                index: "01-05",
                title: "Накази з кадрових питань",
                retentionKind: "Years",
                retentionYears: 5,
                scheduleReference: "ст. 16",
                retainUntil: "2024-12-31",
                documentCount: 3,
                remainingCount: 3,
                isHeld: false,
                destroyedAt: null,
            },
        ],
        canApproveAsExpert: false,
        canApproveAsHead: false,
        canCancel: true,
        canExecute: false,
        ...changes,
    };
}
