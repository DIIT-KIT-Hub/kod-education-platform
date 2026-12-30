import type { Schemas } from "@/test/factories";

/**
 * A counterparty of the list.
 * @param changes Changed fields.
 * @returns The row.
 */
export function makeCounterpartyRow(changes: Partial<Schemas["CounterpartyListItemDto"]> = {}): Schemas["CounterpartyListItemDto"] {
    return {
        id: "cp-1",
        kind: "LegalEntity",
        name: "ТОВ «Приклад»",
        shortName: "Приклад",
        code: "12345678",
        isActive: true,
        contactCount: 1,
        ...changes,
    };
}

/**
 * A counterparty with one contact, as its keeper sees it.
 * @param changes Changed fields.
 * @returns The card.
 */
export function makeCounterparty(changes: Partial<Schemas["CounterpartyDetailsDto"]> = {}): Schemas["CounterpartyDetailsDto"] {
    return {
        id: "cp-1",
        kind: "LegalEntity",
        name: "ТОВ «Приклад»",
        shortName: "Приклад",
        code: "12345678",
        address: "м. Київ, вул. Прикладна, 1",
        note: null,
        isActive: true,
        createdAt: "2026-11-01T09:30:00Z",
        updatedAt: null,
        contacts: [
            {
                id: "contact-1",
                fullName: "Коваль Ірина",
                position: "Бухгалтер",
                email: "iryna@example.com",
                phone: "+380 (44) 000-00-00",
                note: null,
            },
        ],
        canManage: true,
        canDelete: true,
        revision: "1",
        ...changes,
    };
}
