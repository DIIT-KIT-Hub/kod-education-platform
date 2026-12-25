import { makeUserRef, type Schemas } from "@/test/factories";

/** The user of the tests (see `makeUser`). */
export const userId = "00000000-0000-7000-8000-000000000001";

/**
 * A person of a resolution: responsible, not reported yet.
 * @param overrides What differs.
 * @returns The person's part.
 */
export function makeAssignee(overrides: Partial<Schemas["ResolutionAssigneeDto"]> = {}): Schemas["ResolutionAssigneeDto"] {
    return {
        person: makeUserRef({ id: "user-2", fullName: "Бондар Олег" }),
        position: "Інженер · Відділ розробки",
        part: "Responsible",
        state: "Pending",
        reportText: null,
        reportedAt: null,
        reportedBy: null,
        decidedBy: null,
        decidedAt: null,
        returnReason: null,
        answers: [],
        canReport: false,
        ...overrides,
    };
}

/**
 * An open resolution the reader may only see.
 * @param overrides What differs.
 * @returns The resolution.
 */
export function makeResolution(overrides: Partial<Schemas["ResolutionDto"]> = {}): Schemas["ResolutionDto"] {
    return {
        id: "res-1",
        parentId: null,
        level: 0,
        author: makeUserRef({ id: "user-1", fullName: "Коваленко Марія" }),
        text: "Підготувати кошторис",
        dueOn: null,
        dueAt: null,
        isControlled: false,
        state: "Active",
        isOverdue: false,
        isLate: false,
        createdAt: "2027-01-08T09:00:00Z",
        closedAt: null,
        cancelReason: null,
        revision: 3,
        assignees: [makeAssignee()],
        dueChanges: [],
        canDelegate: false,
        canDecide: false,
        canChange: false,
        workingDays: null,
        requiresSignature: false,
        signatures: [],
        controlChanges: [],
        canSign: false,
        ...overrides,
    };
}

/**
 * A resolution of a list.
 * @param overrides What differs.
 * @returns The row.
 */
export function makeResolutionRow(overrides: Partial<Schemas["ResolutionListItemDto"]> = {}): Schemas["ResolutionListItemDto"] {
    return {
        id: "res-1",
        documentId: "doc-1",
        registrationNumber: "2027/0001",
        documentTitle: "Наказ про ремонт",
        text: "Підготувати кошторис",
        author: makeUserRef({ id: "user-1", fullName: "Коваленко Марія" }),
        responsible: makeUserRef({ id: "user-2", fullName: "Бондар Олег" }),
        state: "Active",
        hasReports: false,
        isControlled: true,
        dueOn: null,
        dueAt: null,
        isOverdue: false,
        isLate: false,
        executedOn: null,
        createdAt: "2027-01-08T09:00:00Z",
        workingDays: null,
        isSigned: false,
        isChangedAfterSigning: false,
        ...overrides,
    };
}
