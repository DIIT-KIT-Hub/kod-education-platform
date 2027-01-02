import type { components } from "@/shared/api/schema";
import { Permissions } from "@/shared/session/session";

/**
 * The schemas of the API.
 */
export type Schemas = components["schemas"];

/**
 * Every permission of the cabinet (a system administrator).
 */
export const allPermissions: readonly string[] = Object.values(Permissions);

/**
 * A signed-in user.
 * @param overrides Changed fields (e.g. fewer permissions).
 * @returns The user of the auth context.
 */
export function makeUser(overrides: Partial<Schemas["CurrentUserResponseDto"]> = {}): Schemas["CurrentUserResponseDto"] {
    return {
        id: "00000000-0000-7000-8000-000000000001",
        email: "admin@odc.local",
        fullName: "Шевченко Тарас Григорович",
        shortName: "Тарас",
        photoId: "00000000-0000-7000-8000-0000000000aa",
        permissions: [...allPermissions],
        colors: { light: null, dark: null },
        ...overrides,
    };
}

/**
 * The auth context of a signed-in user or of a visitor.
 * @param user The user, or null for a visitor.
 * @param language The interface language.
 * @returns The context.
 */
export function makeAuthContext(
    user: Schemas["CurrentUserResponseDto"] | null = makeUser(),
    language = "uk",
): Schemas["AuthContextResponseDto"] {
    const organization = makeOrganization();
    return {
        language,
        antiforgeryToken: "csrf-test-token",
        user,
        organization: user ? organization : null,
        organizations: user ? [organization] : [],
        duties: [],
    };
}

/**
 * The state of the cabinet's maintenance: a window that closes changes, two hours long, from now on.
 * @param phase Where the cabinet stands.
 * @param window Changed fields of the window.
 * @param overrides Changed fields of the state (who asks, the server's clock).
 * @returns The answer of the server.
 */
export function makeMaintenance(
    phase: Schemas["MaintenancePhase"],
    window: Partial<Schemas["MaintenanceWindowNoticeDto"]> = {},
    overrides: Partial<Schemas["MaintenanceStatusDto"]> = {},
): Schemas["MaintenanceStatusDto"] {
    const now = overrides.now ?? new Date().toISOString();
    return {
        now,
        phase,
        window:
            phase === "None"
                ? null
                : {
                      id: "00000000-0000-7000-8000-0000000000bb",
                      mode: phase === "Full" ? "Full" : "ReadOnly",
                      startsAt: now,
                      endsAt: new Date(Date.parse(now) + 2 * 60 * 60_000).toISOString(),
                      endsAutomatically: false,
                      overrun: false,
                      message: null,
                      ...window,
                  },
        canManage: false,
        bypass: false,
        ...overrides,
    };
}

/**
 * The profile of the signed-in user: no positions, a proven address and no taxpayer number.
 * @param overrides Changed fields.
 * @returns The profile.
 */
export function makeProfile(overrides: Partial<Schemas["ProfileDto"]> = {}): Schemas["ProfileDto"] {
    return {
        id: "user-1",
        fullName: "Шевченко Тарас Григорович",
        lastName: "Шевченко",
        firstName: "Тарас",
        middleName: "Григорович",
        email: "taras@example.com",
        phoneNumber: null,
        positions: [],
        modules: [],
        permissions: [],
        twoFactorEnabled: true,
        recoveryCodesLeft: 8,
        createdAt: "2026-01-10T08:00:00Z",
        lastSignInAt: null,
        language: "uk",
        photoId: null,
        canEditPersonalData: false,
        taxNumber: null,
        taxNumberConfirmed: false,
        canEditTaxNumber: false,
        emailConfirmed: true,
        ...overrides,
    };
}

/**
 * An organization of the user (the page's one by default: code `ORG`).
 * @param overrides Changed fields.
 * @returns The organization.
 */
export function makeOrganization(overrides: Partial<Schemas["OrganizationSummaryDto"]> = {}): Schemas["OrganizationSummaryDto"] {
    return {
        id: "00000000-0000-7000-8000-0000000000f1",
        code: "ORG",
        name: "Моя організація",
        shortName: "МО",
        access: "Member",
        ...overrides,
    };
}

/**
 * A reference to a person.
 * @param overrides Changed fields.
 * @returns The reference.
 */
export function makeUserRef(overrides: Partial<Schemas["UserRefDto"]> = {}): Schemas["UserRefDto"] {
    return { id: "00000000-0000-7000-8000-000000000002", fullName: "Коваленко Марія Андріївна", photoId: null, ...overrides };
}

/**
 * A page of a list.
 * @param items The items.
 * @param overrides Changed paging fields.
 * @returns The page as the API returns it.
 */
export function makePage<T>(items: readonly T[], overrides: { page?: number; pageSize?: number; totalCount?: number } = {}) {
    const pageSize = overrides.pageSize ?? 20;
    const page = overrides.page ?? 1;
    const totalCount = overrides.totalCount ?? items.length;
    const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
    return { items: [...items], page, pageSize, totalCount, totalPages, hasPrevious: page > 1, hasNext: page < totalPages };
}

/**
 * An own field of a type: an optional line of text.
 * @param changes What differs.
 * @returns The field.
 */
export function makeField(changes: Partial<Schemas["DocumentFieldDefinitionDto"]> = {}): Schemas["DocumentFieldDefinitionDto"] {
    return {
        key: "partner",
        label: "Контрагент",
        kind: "Text",
        isRequired: false,
        maxLength: null,
        options: [],
        meaning: null,
        ...changes,
    };
}
