import type { Schemas } from "@/test/factories";

/**
 * The terms of a contract in force till the end of 2027.
 * @param changes What differs.
 * @returns The terms.
 */
export function makeTerms(changes: Partial<Schemas["ContractTermsDto"]> = {}): Schemas["ContractTermsDto"] {
    return {
        number: "15/П",
        signedOn: "2026-01-10",
        subject: "Постачання паперу",
        amount: 12500.5,
        currency: "UAH",
        includesVat: true,
        startsOn: "2026-01-15",
        endsOn: "2027-12-31",
        prolongation: "None",
        prolongationMonths: null,
        noticeDays: null,
        noticeOn: null,
        responsible: { id: "u-2", fullName: "Шевчук Петро", photoId: null },
        unit: { id: "unit-1", name: "Відділ постачання" },
        notes: null,
        ...changes,
    };
}

/**
 * The card of a contract its reader may only read.
 * @param changes What differs.
 * @returns The card.
 */
export function makeContract(changes: Partial<Schemas["ContractDto"]> = {}): Schemas["ContractDto"] {
    return {
        terms: makeTerms(),
        state: "Active",
        changedAt: "2026-02-01T10:00:00Z",
        closing: null,
        changes: [],
        related: [],
        supplements: [],
        canEdit: false,
        canClose: false,
        ...changes,
    };
}
