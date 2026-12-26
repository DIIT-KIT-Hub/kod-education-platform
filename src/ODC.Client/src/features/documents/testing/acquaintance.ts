import { makeUserRef, type Schemas } from "@/test/factories";

/** The registered SHA-256 of the file in these tests. */
export const fileSha256 = "ab".repeat(32);

/**
 * A completed document without anything the person may do by its route.
 * @param changes What differs.
 * @returns The document.
 */
export function makeCompletedDocument(changes: Partial<Schemas["DocumentDetailsDto"]> = {}): Schemas["DocumentDetailsDto"] {
    return {
        id: "doc-1",
        registrationNumber: "2026/0001",
        title: "Правила внутрішнього розпорядку",
        description: null,
        type: { id: "type-order", name: "Наказ" },
        fields: [],
        tags: [],
        counterparties: [],
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
        status: "Signed",
        archivedFrom: null,
        author: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
        unit: { id: "unit-1", name: "Відділ кадрів" },
        file: {
            fileName: "rules.pdf",
            contentType: "application/pdf",
            size: 2048,
            sha256: fileSha256,
            isPdf: true,
            textStatus: "Indexed",
            isTextTruncated: false,
        },
        createdAt: "2026-11-01T09:30:00Z",
        submittedAt: "2026-11-02T09:30:00Z",
        completedAt: "2026-11-03T10:00:00Z",
        stages: [],
        skippedStages: [],
        revision: null,
        annulmentParties: [],
        annexRevisions: [],
        signatures: [],
        actions: {
            canEdit: false,
            canSubmit: false,
            canWithdraw: false,
            canSign: false,
            canReject: false,
            canApprove: false,
            canAcknowledge: false,
            canArchive: false,
            canRestore: false,
            canDelete: false,
            canMoveDeadline: false,
            canSeal: false,
            canAnnul: false,
        },
        combinedSignatureId: null,
        annulledSignatures: [],
        refusals: [],
        isContract: false,
        annexCount: 0,
        mainDocument: null,
        actingFor: null,
        annulment: null,
        annuls: null,
        origin: "Created",
        registeredOn: null,
        ...changes,
    };
}

/**
 * A round of acquaintance: 187 of 204 people have acknowledged the document.
 * @param changes What differs.
 * @returns The round.
 */
export function makeRound(changes: Partial<Schemas["AcquaintanceRoundDto"]> = {}): Schemas["AcquaintanceRoundDto"] {
    return {
        id: "round-1",
        state: "Open",
        startedBy: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
        startedAt: "2026-11-04T08:00:00Z",
        dueAt: null,
        note: null,
        requiresSignature: false,
        closedAt: null,
        completedAt: null,
        recipients: 204,
        acknowledged: 187,
        ...changes,
    };
}

/**
 * What a round asks of the person.
 * @param changes What differs.
 * @returns The request.
 */
export function makeAsked(changes: Partial<Schemas["MyAcquaintanceDto"]> = {}): Schemas["MyAcquaintanceDto"] {
    return {
        roundId: "round-1",
        state: "Open",
        startedBy: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
        startedAt: "2026-11-04T08:00:00Z",
        dueAt: null,
        note: null,
        requiresSignature: false,
        acknowledgedAt: null,
        ...changes,
    };
}
