import type { Schemas } from "@/test/factories";

/** The moment the tests of the maintenance stand at: 27 December 2026, 22:00 in Kyiv. */
export const testNow = new Date("2026-12-27T20:00:00Z");

/**
 * A window announced for the evening of the next day.
 * @param overrides The fields to change.
 * @returns The window.
 */
export function makeWindow(overrides: Partial<Schemas["MaintenanceWindowDto"]> = {}): Schemas["MaintenanceWindowDto"] {
    return {
        id: "w-1",
        mode: "ReadOnly",
        startsAt: "2026-12-28T20:00:00Z",
        endsAt: "2026-12-28T21:30:00Z",
        announcedFrom: "2026-12-27T10:00:00Z",
        endsAutomatically: false,
        messageUk: "Оновлюємо кабінет.",
        messageEn: null,
        createdAt: "2026-12-27T10:00:00Z",
        createdBy: "Шевченко Тарас Григорович",
        endedAt: null,
        endedBy: null,
        outcome: null,
        isOpen: true,
        phase: "Announced",
        overrun: false,
        revision: 3,
        ...overrides,
    };
}

/**
 * A window under way since an hour ago, planned for two hours.
 * @param overrides The fields to change.
 * @returns The window.
 */
export function makeRunning(overrides: Partial<Schemas["MaintenanceWindowDto"]> = {}): Schemas["MaintenanceWindowDto"] {
    return makeWindow({ startsAt: "2026-12-27T19:00:00Z", endsAt: "2026-12-27T21:00:00Z", phase: "ReadOnly", ...overrides });
}
