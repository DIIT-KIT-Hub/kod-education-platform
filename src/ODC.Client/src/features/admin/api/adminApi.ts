import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { isRefusal } from "@/shared/api/loadErrors";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import { downloadAnswer, downloadFile } from "@/shared/lib/download";
import type { RoleFormDto, SpreadsheetFormat, UnitFormDto, UnitTypeFormDto, UserFormDto, UserStatusFilter } from "@/shared/api/schema";
import type { ListParams } from "@/shared/lib/listParams";

/**
 * The filters of the unit list.
 */
export interface UnitFilters extends ListParams {
    readonly typeId?: string | undefined;
    readonly organizationId?: string | undefined;
}

/**
 * The filters of the user list (also used by the export).
 */
export interface UserFilters extends ListParams {
    readonly status: UserStatusFilter;
    readonly unitId?: string | undefined;
    readonly roleId?: string | undefined;
    /**
     * The exact taxpayer number, ten digits (a platform administrator's filter: review R2-V03). It travels only in the
     * body of a POST: an address is kept by the server's access log (review R2-Z01).
     */
    readonly taxNumber?: string | undefined;
}

/**
 * The filters of the audit log.
 */
export interface AuditFilters extends ListParams {
    readonly category?: string | undefined;
    readonly from?: string | undefined;
    readonly to?: string | undefined;
    /** "platform", an organization's code, or nothing for every trail. */
    readonly trail?: string | undefined;
}

/**
 * The filters the total of the audit log depends on (not the page, its size or the order).
 */
export type AuditTotalFilters = Pick<AuditFilters, "search" | "category" | "from" | "to" | "trail">;

/**
 * The keys of the administration queries (invalidated after changes).
 */
export const adminKeys = {
    all: ["admin"] as const,
    units: (filters: UnitFilters) => ["admin", "units", filters] as const,
    unitOptions: ["admin", "unit-options"] as const,
    unit: (id: string) => ["admin", "unit", id] as const,
    unitTypes: ["admin", "unit-types"] as const,
    unitType: (id: string) => ["admin", "unit-type", id] as const,
    users: (filters: UserFilters) => ["admin", "users", filters] as const,
    userUnits: (manage: boolean) => ["admin", "user-units", manage] as const,
    userRoles: ["admin", "user-roles"] as const,
    user: (id: string) => ["admin", "user", id] as const,
    taxNumberEvidence: (id: string) => ["admin", "tax-number-evidence", id] as const,
    roles: (params: ListParams) => ["admin", "roles", params] as const,
    role: (id: string) => ["admin", "role", id] as const,
    permissions: ["admin", "permissions"] as const,
    importRoles: ["admin", "import-roles"] as const,
    audit: (filters: AuditFilters) => ["admin", "audit", filters] as const,
    auditEntry: (trail: string, id: string) => ["admin", "audit-entry", trail, id] as const,
    auditTotal: (filters: AuditTotalFilters) => ["admin", "audit-total", filters] as const,
    organizations: ["admin", "organizations"] as const,
    organizationDetails: ["admin", "organization"] as const,
    organization: (code: string) => ["admin", "organization", code] as const,
};

/**
 * The query parameters of a list in the API's spelling.
 * @param params The sorting and paging.
 * @returns The parameters.
 */
function listQuery(params: ListParams) {
    return {
        Search: params.search,
        Page: params.page,
        PageSize: params.pageSize,
        SortBy: params.sortBy,
        Descending: params.descending,
    };
}

/**
 * A page of units for management.
 * @param filters The filters.
 * @returns The query.
 */
export function unitListQuery(filters: UnitFilters) {
    return queryOptions({
        queryKey: adminKeys.units(filters),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/organization-units/list", {
                    signal,
                    params: { query: { ...listQuery(filters), TypeId: filters.typeId, OrganizationId: filters.organizationId } },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * The units whose structure the user manages, in tree order.
 */
export const unitOptionsQuery = queryOptions({
    queryKey: adminKeys.unitOptions,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/organization-units/options", { signal })),
});

/**
 * A unit for the editor.
 * @param id The unit.
 * @returns The query.
 */
export function unitQuery(id: string) {
    return queryOptions({
        queryKey: adminKeys.unit(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/organization-units/{id}", { signal, params: { path: { id } } })),
        staleTime: 0,
    });
}

/**
 * Every unit type with its number of units.
 */
export const unitTypesQuery = queryOptions({
    queryKey: adminKeys.unitTypes,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/unit-types", { signal })),
});

/**
 * A unit type for the editor.
 * @param id The type.
 * @returns The query.
 */
export function unitTypeQuery(id: string) {
    return queryOptions({
        queryKey: adminKeys.unitType(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/unit-types/{id}", { signal, params: { path: { id } } })),
        staleTime: 0,
    });
}

/**
 * A page of users.
 * @param filters The filters.
 * @returns The query.
 */
export function userListQuery(filters: UserFilters) {
    return queryOptions({
        queryKey: adminKeys.users(filters),
        queryFn: ({ signal }) =>
            filters.taxNumber
                ? unwrap(
                      api.POST("/api/v1/users/searches", {
                          signal,
                          body: {
                              ...userFilterBody(filters, filters.taxNumber),
                              page: filters.page,
                              pageSize: filters.pageSize,
                              sortBy: filters.sortBy ?? null,
                              descending: filters.descending,
                          },
                      }),
                  )
                : unwrap(
                      api.GET("/api/v1/users", {
                          signal,
                          params: {
                              query: {
                                  ...listQuery(filters),
                                  Status: filters.status,
                                  UnitId: filters.unitId,
                                  RoleId: filters.roleId,
                              },
                          },
                      }),
                  ),
        placeholderData: (previous) => previous,
    });
}

/**
 * The filters of the user list as the body of a POST, with the taxpayer number.
 * @param filters The filters.
 * @param taxNumber The number.
 * @returns The fields the search and the export share.
 */
function userFilterBody(filters: UserFilters, taxNumber: string) {
    return {
        taxNumber,
        search: filters.search ?? null,
        status: filters.status,
        unitId: filters.unitId ?? null,
        roleId: filters.roleId ?? null,
    };
}

/**
 * Exports the users of the list and saves the file: by a link's address, or with a POST when the filters name a
 * taxpayer number.
 * @param filters The filters of the list, or nothing for everyone.
 * @param format The file format.
 * @param fileName The name to save under when the server gives none.
 * @returns The name the file was saved under.
 */
export function exportUsers(filters: UserFilters | undefined, format: SpreadsheetFormat, fileName: string): Promise<string> {
    if (filters?.taxNumber) {
        return downloadAnswer(
            api.POST("/api/v1/user-exports", { body: { ...userFilterBody(filters, filters.taxNumber), format }, parseAs: "blob" }),
            fileName,
        );
    }

    const query = new URLSearchParams({ format });
    for (const [name, value] of [
        ["Status", filters?.status],
        ["Search", filters?.search],
        ["UnitId", filters?.unitId],
        ["RoleId", filters?.roleId],
    ] as const) {
        if (value) {
            query.set(name, value);
        }
    }

    return downloadFile(apiUrl(`/api/v1/user-exports?${query.toString()}`), fileName);
}

/**
 * The signed statements that bound an account's taxpayer numbers (a platform administrator's, review R2-V03). Every
 * reading is audited, so it is read only when asked for and never again in the background — "static": not even when a
 * save invalidates the administration's queries — and nothing is kept once the card stops showing it, so asking again
 * reads the current state (review R6-Z08).
 * @param id The account.
 * @returns The query.
 */
export function taxNumberEvidenceQuery(id: string) {
    return queryOptions({
        queryKey: adminKeys.taxNumberEvidence(id),
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/signing/tax-number-evidence/{userId}", { signal, params: { path: { userId: id } } })),
        staleTime: "static",
        gcTime: 0,
    });
}

/**
 * The units of the user filters (`manage` false) or of the position editor (`manage` true).
 * @param manage Whether the units are for assigning positions.
 * @returns The query.
 */
export function userUnitsQuery(manage: boolean) {
    return queryOptions({
        queryKey: adminKeys.userUnits(manage),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/users/units", { signal, params: { query: { manage } } })),
    });
}

/**
 * The roles of the user filters and the position editor.
 */
export const userRolesQuery = queryOptions({
    queryKey: adminKeys.userRoles,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/users/roles", { signal })),
});

/**
 * A user account with positions, permissions and what the administrator may change.
 * @param id The user.
 * @returns The query.
 */
export function userQuery(id: string) {
    return queryOptions({
        queryKey: adminKeys.user(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/users/{id}", { signal, params: { path: { id } } })),
        staleTime: 0,
    });
}

/**
 * A page of roles.
 * @param params The search, sorting and paging.
 * @returns The query.
 */
export function roleListQuery(params: ListParams) {
    return queryOptions({
        queryKey: adminKeys.roles(params),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/roles", { signal, params: { query: listQuery(params) } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * A role for the editor.
 * @param id The role.
 * @returns The query.
 */
export function roleQuery(id: string) {
    return queryOptions({
        queryKey: adminKeys.role(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/roles/{id}", { signal, params: { path: { id } } })),
        staleTime: 0,
    });
}

/**
 * The permission catalog with titles and descriptions in the interface language.
 */
export const permissionsQuery = queryOptions({
    queryKey: adminKeys.permissions,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/permissions", { signal })),
    staleTime: Infinity,
});

/**
 * The role codes an import file may use.
 */
export const importRolesQuery = queryOptions({
    queryKey: adminKeys.importRoles,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/user-imports/roles", { signal })),
});

/**
 * One entry of the audit log. The server audits every reading, and an entry never changes: it is read once.
 * @param trail The trail that holds it: `platform` or an organization's code.
 * @param id The entry.
 * @returns The query.
 */
export function auditEntryQuery(trail: string, id: string) {
    return queryOptions({
        queryKey: adminKeys.auditEntry(trail, id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/audit-entries/{trail}/{id}", { signal, params: { path: { trail, id } } })),
        staleTime: Infinity,
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * A page of the audit log. The server counts the entries of every trail for the first page; a later page sends the
 * total kept for the same filters (`KnownTotal`), so paging on counts no trail again (review R5-12), and keeps the total
 * the server answers (which it corrects with what it read: exact again on a last page).
 * @param filters The filters.
 * @returns The query.
 */
export function auditQuery(filters: AuditFilters) {
    return queryOptions({
        queryKey: adminKeys.audit(filters),
        queryFn: async ({ signal, client }) => {
            const totalKey = adminKeys.auditTotal({
                search: filters.search,
                category: filters.category,
                from: filters.from,
                to: filters.to,
                trail: filters.trail,
            });
            const result = await unwrap(
                api.GET("/api/v1/audit-entries", {
                    signal,
                    params: {
                        query: {
                            ...listQuery(filters),
                            Action: filters.category,
                            From: filters.from,
                            To: filters.to,
                            Trail: filters.trail,
                            KnownTotal: filters.page > 1 ? client.getQueryData<number>(totalKey) : undefined,
                        },
                    },
                }),
            );
            client.setQueryData(totalKey, result.totalCount);
            return result;
        },
        placeholderData: (previous) => previous,
    });
}

/**
 * The identifier of a created item (`201 { id }`, or `202 { id }` for an organization created in the background).
 * @param result The response body.
 * @returns The identifier.
 */
function createdId(result: unknown): string {
    return (result as { id: string }).id;
}

/** How often a page asks again while an organization is being created or deleted in the background (ms). */
const organizationProgressInterval = 2000;

/** How often it asks once a deletion is late or the server did not answer: the server's own attempts grow rarer too (ms). */
const lateProgressInterval = 30_000;

/** How long after its moment a deletion counts as late (ms). */
const deletionIsLateAfter = 5 * 60_000;

/**
 * Whether the deletion of an organization is decided but not carried out yet: everything of it is still there.
 * @param organization The organization's state and the moment of its deletion.
 * @param organization.state The state.
 * @param organization.deleteAfter When the deletion is carried out, if one is decided.
 * @returns True while the deletion waits for its day.
 */
export function deletionWaits(organization: { readonly state: string; readonly deleteAfter: string | null }): boolean {
    return organization.state === "Deleting" && organization.deleteAfter !== null && Date.parse(organization.deleteAfter) > Date.now();
}

/**
 * Whether the background work is changing an organization right now (its creation, or a deletion that is due).
 * @param organization The organization.
 * @returns True while it is being created or deleted.
 */
function inProgress(organization: { readonly state: string; readonly deleteAfter: string | null } | undefined): boolean {
    return organization?.state === "Creating" || (organization?.state === "Deleting" && !deletionWaits(organization));
}

/**
 * How long to wait before asking about an organization again.
 * @param organization The organization.
 * @param failed Whether the last question got no answer.
 * @returns The pause (ms), or false when nothing of it is under way.
 */
function progressInterval(organization: Parameters<typeof inProgress>[0], failed: boolean): number | false {
    if (!inProgress(organization)) {
        return false;
    }

    const due = organization?.state === "Deleting" && organization.deleteAfter !== null ? Date.parse(organization.deleteAfter) : null;
    const late = due !== null && Date.now() - due > deletionIsLateAfter;
    return failed || late ? lateProgressInterval : organizationProgressInterval;
}

/**
 * The registry of organizations (platform administrators); asked again while one is being created or deleted, so its
 * state follows the background work.
 */
export const organizationsQuery = queryOptions({
    queryKey: adminKeys.organizations,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/organizations", { signal })),
    refetchInterval: (query) => {
        const pauses = (query.state.data ?? [])
            .map((organization) => progressInterval(organization, query.state.status === "error"))
            .filter((pause) => pause !== false);
        return pauses.length > 0 ? Math.min(...pauses) : false;
    },
});

/**
 * One organization in detail (platform administrators), by its code; an unknown one is shown as such by the page. It is
 * asked again while the organization is being created or deleted in the background.
 * @param code The code of the organization.
 * @returns The query.
 */
export function organizationQuery(code: string) {
    return queryOptions({
        queryKey: adminKeys.organization(code),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/organizations/{code}", { signal, params: { path: { code } } })),
        meta: { loadErrors: "refusal-is-content" },
        refetchInterval: (query) =>
            // A failed creation removes the organization: the 404 ends the asking (the page keeps the last answer). A server
            // that did not answer is asked again, more rarely.
            isRefusal(query.state.error) ? false : progressInterval(query.state.data, query.state.status === "error"),
    });
}

/**
 * Changes of the administration data. Creating a unit at the top level (no parent) registers a new organization, which
 * the server creates in the background (202): its page shows the progress.
 */
export const adminApi = {
    createUnit: async (command: UnitFormDto) => createdId(await unwrap(api.POST("/api/v1/organization-units", { body: command }))),
    updateUnit: (id: string, command: UnitFormDto) =>
        unwrap(api.PUT("/api/v1/organization-units/{id}", { params: { path: { id } }, body: command })),
    createUnitType: async (command: UnitTypeFormDto) => createdId(await unwrap(api.POST("/api/v1/unit-types", { body: command }))),
    updateUnitType: (id: string, command: UnitTypeFormDto) =>
        unwrap(api.PUT("/api/v1/unit-types/{id}", { params: { path: { id } }, body: command })),
    deleteUnitType: (id: string) => unwrap(api.DELETE("/api/v1/unit-types/{id}", { params: { path: { id } } })),
    createRole: async (command: RoleFormDto) => createdId(await unwrap(api.POST("/api/v1/roles", { body: command }))),
    updateRole: (id: string, command: RoleFormDto) => unwrap(api.PUT("/api/v1/roles/{id}", { params: { path: { id } }, body: command })),
    deleteRole: (id: string) => unwrap(api.DELETE("/api/v1/roles/{id}", { params: { path: { id } } })),
    createUser: async (command: UserFormDto) => createdId(await unwrap(api.POST("/api/v1/users", { body: command }))),
    updateUser: (id: string, command: UserFormDto) => unwrap(api.PUT("/api/v1/users/{id}", { params: { path: { id } }, body: command })),
    setUserActive: (id: string, isActive: boolean) =>
        unwrap(api.PUT("/api/v1/users/{id}/status", { params: { path: { id } }, body: { isActive } })),
    resetPassword: (id: string) => unwrap(api.POST("/api/v1/users/{id}/password-resets", { params: { path: { id } } })),
    sendInvitation: (id: string) => unwrap(api.POST("/api/v1/users/{id}/invitations", { params: { path: { id } } })),
    resetAuthenticator: (id: string) => unwrap(api.DELETE("/api/v1/users/{id}/authenticator", { params: { path: { id } } })),
    revokeSessions: (id: string) => unwrap(api.DELETE("/api/v1/users/{id}/sessions", { params: { path: { id } } })),
    unlockSignIn: (id: string) => unwrap(api.DELETE("/api/v1/users/{id}/lockout", { params: { path: { id } } })),
    suspendOrganization: (id: string) => unwrap(api.POST("/api/v1/organizations/{id}/suspend", { params: { path: { id } } })),
    resumeOrganization: (id: string) => unwrap(api.POST("/api/v1/organizations/{id}/resume", { params: { path: { id } } })),
    rotateOrganizationPasswords: (id: string) =>
        unwrap(api.POST("/api/v1/organizations/{id}/rotate-passwords", { params: { path: { id } } })),
    cancelOrganizationDeletion: (id: string) =>
        unwrap(api.POST("/api/v1/organizations/{id}/cancel-deletion", { params: { path: { id } } })),
    deleteOrganization: (id: string, confirmation: string, atOnce: boolean) =>
        unwrap(api.DELETE("/api/v1/organizations/{id}", { params: { path: { id }, query: { confirmation, atOnce } } })),
    importUsers: (file: File, dryRun: boolean) =>
        unwrap(api.POST("/api/v1/user-imports", { params: { query: { dryRun } }, body: { file }, bodySerializer: toFormData })),
};
