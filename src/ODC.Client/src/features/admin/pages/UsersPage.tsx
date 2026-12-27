import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Ban, MailQuestion, Timer, Upload, UserPlus, Users } from "lucide-react";
import type { UserListItemDto, UserStatusFilter } from "@/shared/api/schema";
import { userStatusNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import styles from "./admin.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { Field } from "@/shared/ui/Field";
import { FilterBar, FilterGroup, type AppliedFilter } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { userListQuery, userRolesQuery, userUnitsQuery, type UserFilters } from "@/features/admin/api/adminApi";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { UserExportButtons } from "@/features/admin/components/UserExportButtons";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import { useListParams } from "@/shared/lib/listParams";

/** The account states, in the order of the filter. */
const statuses = Object.keys(userStatusNames) as UserStatusFilter[];

/**
 * Whether a typed text is a whole taxpayer number (ten digits): only then is the list filtered by it.
 * @param text The text.
 * @returns Whether it is.
 */
function isTaxNumber(text: string): boolean {
    return /^\d{10}$/.test(text);
}

/**
 * The user accounts: search, status, unit and role filters, export; a platform administrator also finds the accounts
 * holding a taxpayer number (review R2-V03: two accounts with one number are resolved there). The number stays out of
 * the address bar, so it is kept in no browser history, and out of the requests' addresses (review R2-Z01).
 * @returns The page.
 */
export function UsersPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const hub = useAdminCrumbs();
    const { list, get, setFilter, filtered, reset } = useListParams();
    const platform = hasPermission(user, Permissions.administrationAll);
    const [taxNumber, setTaxNumber] = useState("");
    const filters: UserFilters = {
        ...list,
        status: statuses.find((status) => status === get("status")) ?? "All",
        unitId: get("unit"),
        roleId: get("role"),
        taxNumber: platform && isTaxNumber(taxNumber) ? taxNumber : undefined,
    };
    const users = useQuery(userListQuery(filters));
    const units = useQuery(userUnitsQuery(false));
    const roles = useQuery(userRolesQuery);

    /**
     * Keeps the typed taxpayer number; a list it filters anew (or no longer) starts from its first page, like one of any
     * other filter (review R6-Z02).
     * @param text The typed text.
     */
    function searchTaxNumber(text: string): void {
        setTaxNumber(text);
        if ((isTaxNumber(text) ? text : undefined) !== filters.taxNumber) {
            setFilter("page", undefined);
        }
    }

    /**
     * Clears the search and every filter, the taxpayer number, which the view does not keep, too.
     */
    function resetAll(): void {
        setTaxNumber("");
        reset();
    }

    const canExport = hasPermission(user, Permissions.usersExport);
    const narrowed = filtered || taxNumber !== "";

    // The filters of the panel that are on.
    const applied: AppliedFilter[] = [];
    if (filters.unitId) {
        const unitName = units.data?.find((unit) => unit.id === filters.unitId)?.name ?? "…";
        applied.push({ key: "unit", label: t`Підрозділ: ${unitName}`, onRemove: () => setFilter("unit", undefined) });
    }

    if (filters.roleId) {
        const roleName = roles.data?.find((role) => role.id === filters.roleId)?.name ?? "…";
        applied.push({ key: "role", label: t`Роль: ${roleName}`, onRemove: () => setFilter("role", undefined) });
    }

    if (filters.taxNumber) {
        applied.push({ key: "taxNumber", label: t`РНОКПП: ${taxNumber}`, onRemove: () => searchTaxNumber("") });
    }

    const columns: GridColumn<UserListItemDto>[] = [
        {
            key: "name",
            title: t`Користувач`,
            sortKey: "name",
            primary: true,
            render: (item) => (
                <span className={layout.row}>
                    <Avatar name={item.fullName} photoId={item.photoId} size="sm" decorative />
                    <span className={layout.truncate}>
                        <GridPrimary to={`/admin/users/${item.id}`} secondary={item.email}>
                            {item.fullName}
                        </GridPrimary>
                    </span>
                </span>
            ),
        },
        {
            key: "position",
            title: t`Посада`,
            sortKey: "position",
            render: (item) => (
                <span className={layout.stackSm}>
                    <span className={layout.truncate}>{item.position ?? "—"}</span>
                    {item.unit && <span className={[layout.truncate, layout.textSm, layout.muted].join(" ")}>{item.unit}</span>}
                </span>
            ),
        },
        {
            key: "status",
            title: t`Статус`,
            sortKey: "status",
            render: (item) => (
                <span className={styles.badges}>
                    {!item.isActive ? (
                        <Badge tone="danger" icon={Ban}>
                            {t`Заблоковано`}
                        </Badge>
                    ) : item.isLockedOut ? (
                        <Badge tone="outline" icon={Timer}>
                            {t`Тимчасово заблоковано`}
                        </Badge>
                    ) : item.awaitsActivation ? (
                        <span title={t`Користувач ще не підтвердив електронну пошту й не задав пароль`}>
                            <Badge tone="dashed" icon={MailQuestion}>
                                {t`Очікує активації`}
                            </Badge>
                        </span>
                    ) : (
                        <Badge tone="outline">{t`Активний`}</Badge>
                    )}{" "}
                    {!item.awaitsActivation && !item.twoFactorEnabled && (
                        <span title={t`Автентифікатор ще не підключено`}>
                            <Badge tone="dashed">{t`Без 2FA`}</Badge>
                        </span>
                    )}
                </span>
            ),
        },
        {
            key: "lastSignIn",
            title: t`Останній вхід`,
            sortKey: "lastSignIn",
            render: (item) => (item.lastSignInAt ? formatDateTime(item.lastSignInAt) : t`Входів не було`),
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Користувачі`}
                subtitle={
                    platform
                        ? t`Облікові записи працівників і зовнішніх користувачів усіх організацій кабінету.`
                        : t`Облікові записи працівників і зовнішніх користувачів Вашої організації.`
                }
                breadcrumbs={[...hub, { text: t`Користувачі` }]}
                width="wide"
                actions={
                    <>
                        {hasPermission(user, Permissions.usersImport) && (
                            <ButtonLink to="/admin/users/import" variant="secondary" icon={Upload}>
                                {t`Імпорт`}
                            </ButtonLink>
                        )}
                        {hasPermission(user, Permissions.usersManage) && (
                            <ButtonLink to="/admin/users/new" icon={UserPlus}>
                                {t`Новий користувач`}
                            </ButtonLink>
                        )}
                    </>
                }
            />

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={list.search ?? ""}
                        placeholder={t`Прізвище або пошта`}
                        onSearch={(value) => setFilter("search", value)}
                    />
                }
                quick={
                    <Select
                        compact
                        aria-label={t`Статус`}
                        value={filters.status}
                        onChange={(value) => setFilter("status", value === "All" ? undefined : value)}
                        options={statuses.map((status) => ({ value: status, label: t(userStatusNames[status]) }))}
                    />
                }
                actions={canExport ? <UserExportButtons filters={filters} named size="sm" /> : undefined}
                applied={applied}
                filtered={narrowed}
                found={users.data?.totalCount}
                onReset={resetAll}
            >
                <FilterGroup title={t`Посада`}>
                    <Field label={t`Підрозділ`}>
                        {(ids) => (
                            <Select
                                {...ids}
                                value={filters.unitId ?? ""}
                                onChange={(value) => setFilter("unit", value)}
                                options={[
                                    { value: "", label: t`Усі підрозділи` },
                                    ...(units.data ?? []).map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                                ]}
                            />
                        )}
                    </Field>
                    <Field label={t`Роль`}>
                        {(ids) => (
                            <Select
                                {...ids}
                                value={filters.roleId ?? ""}
                                onChange={(value) => setFilter("role", value)}
                                options={[
                                    { value: "", label: t`Усі ролі` },
                                    ...(roles.data ?? []).map((role) => ({ value: role.id, label: role.name })),
                                ]}
                            />
                        )}
                    </Field>
                </FilterGroup>
                {platform && (
                    <FilterGroup title={t`Обліковий запис`}>
                        <Field label={t`РНОКПП`} hint={t`Введіть номер повністю.`}>
                            {(ids) => (
                                <SearchInput {...ids} labelled value={taxNumber} placeholder={t`10 цифр`} onSearch={searchTaxNumber} />
                            )}
                        </Field>
                    </FilterGroup>
                )}
            </FilterBar>

            {users.isPending && <SkeletonTable rows={8} columns={3} avatar />}
            {users.data && (
                <DataGrid
                    columns={columns}
                    result={users.data}
                    rowKey={(item) => item.id}
                    caption={t`Користувачі`}
                    emptyIcon={Users}
                    emptyTitle={t`Користувачів не знайдено`}
                    emptyAction={narrowed && <ResetFilters onReset={resetAll} />}
                />
            )}
        </>
    );
}
