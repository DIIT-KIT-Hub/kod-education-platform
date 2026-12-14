import { useLingui } from "@lingui/react/macro";
import { apiUrl } from "@/shared/api/organization";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { ArrowRight, Ban, MailQuestion, Timer, Upload, UserPlus, Users } from "lucide-react";
import { Link } from "react-router";
import type { SpreadsheetFormat, UserListItemDto, UserStatusFilter } from "@/shared/api/schema";
import { userStatusNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { userListQuery, userRolesQuery, userUnitsQuery, type UserFilters } from "@/features/admin/api/adminApi";
import { useListParams } from "@/features/admin/hooks/useListParams";
import { UserExportButtons } from "@/features/admin/components/UserExportButtons";
import styles from "./admin.module.css";

/** The account states, in the order of the filter. */
const statuses = Object.keys(userStatusNames) as UserStatusFilter[];

/**
 * The address of the user export with the current filters.
 * @param filters The filters.
 * @param format The file format.
 * @returns The address.
 */
function exportHref(filters: UserFilters, format: SpreadsheetFormat): string {
    const query = new URLSearchParams({ format, Status: filters.status });
    for (const [name, value] of [
        ["Search", filters.search],
        ["UnitId", filters.unitId],
        ["RoleId", filters.roleId],
        ["TaxNumber", filters.taxNumber],
    ] as const) {
        if (value) {
            query.set(name, value);
        }
    }

    return apiUrl(`/api/v1/user-exports?${query.toString()}`);
}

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
 * the address bar, so it is kept in no browser history.
 * @returns The page.
 */
export function UsersPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const { list, get, setFilter } = useListParams();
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

    const columns: GridColumn<UserListItemDto>[] = [
        {
            key: "name",
            title: t`Користувач`,
            sortKey: "name",
            primary: true,
            render: (item) => (
                <span className={layout.row}>
                    <Avatar name={item.fullName} photoId={item.photoId} size="sm" decorative />
                    <span className={layout.stackSm}>
                        <Link className={layout.strong} to={`/admin/users/${item.id}`}>
                            {item.fullName}
                        </Link>
                        <span className={[layout.textSm, layout.muted].join(" ")}>{item.email}</span>
                    </span>
                </span>
            ),
        },
        {
            key: "position",
            title: t`Посада`,
            render: (item) => (
                <span className={layout.stackSm}>
                    <span>{item.position ?? "—"}</span>
                    {item.unit && <span className={[layout.textSm, layout.muted].join(" ")}>{item.unit}</span>}
                </span>
            ),
        },
        {
            key: "status",
            title: t`Статус`,
            render: (item) => (
                <span className={layout.cluster}>
                    {!item.isActive ? (
                        <Badge tone="danger" icon={Ban}>
                            {t`Заблоковано`}
                        </Badge>
                    ) : item.isLockedOut ? (
                        <Badge tone="outline" icon={Timer}>
                            {t`Тимчасово заблоковано`}
                        </Badge>
                    ) : item.awaitsActivation ? (
                        <span title={t`Користувач ще не підтвердив пошту й не задав пароль`}>
                            <Badge tone="dashed" icon={MailQuestion}>
                                {t`Очікує активації`}
                            </Badge>
                        </span>
                    ) : (
                        <Badge tone="inverse">{t`Активний`}</Badge>
                    )}
                    {!item.awaitsActivation && !item.twoFactorEnabled && (
                        <span title={t`Автентифікатор ще не прив'язано`}>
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
            nowrap: true,
            render: (item) => formatDateTime(item.lastSignInAt),
        },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (item) => (
                <ButtonLink to={`/admin/users/${item.id}`} variant="ghost" size="sm" iconEnd={ArrowRight}>
                    {t`Відкрити`}
                </ButtonLink>
            ),
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Користувачі`}
                subtitle={
                    hasPermission(user, Permissions.administrationAll)
                        ? t`Облікові записи працівників і зовнішніх користувачів усіх організацій кабінету. Самостійна реєстрація вимкнена.`
                        : t`Облікові записи працівників і зовнішніх користувачів Ваших організацій. Самостійна реєстрація вимкнена.`
                }
                breadcrumbs={[{ text: t`Адміністрування`, to: "/admin" }, { text: t`Користувачі` }]}
                actions={
                    <>
                        {hasPermission(user, Permissions.usersExport) && (
                            <UserExportButtons href={(format) => exportHref(filters, format)} />
                        )}
                        {hasPermission(user, Permissions.usersImport) && (
                            <ButtonLink to="/admin/users/import" variant="secondary" icon={Upload}>
                                {t`Імпорт`}
                            </ButtonLink>
                        )}
                        {hasPermission(user, Permissions.usersManage) && (
                            <ButtonLink to="/admin/users/new" icon={UserPlus}>
                                {t`Додати`}
                            </ButtonLink>
                        )}
                    </>
                }
            />

            <div className={styles.toolbar}>
                <SearchInput value={list.search ?? ""} placeholder={t`ПІБ або e-mail`} onSearch={(value) => setFilter("search", value)} />
                {platform && (
                    <div className={styles.filter}>
                        <SearchInput value={taxNumber} placeholder={t`РНОКПП (10 цифр)`} onSearch={setTaxNumber} />
                    </div>
                )}
                <div className={styles.filter}>
                    <Select
                        compact
                        aria-label={t`Статус`}
                        value={filters.status}
                        onChange={(value) => setFilter("status", value === "All" ? undefined : value)}
                        options={statuses.map((status) => ({ value: status, label: t(userStatusNames[status]) }))}
                    />
                </div>
                <div className={styles.filter}>
                    <Select
                        compact
                        aria-label={t`Підрозділ`}
                        value={filters.unitId ?? ""}
                        onChange={(value) => setFilter("unit", value)}
                        options={[
                            { value: "", label: t`Усі підрозділи` },
                            ...(units.data ?? []).map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                        ]}
                    />
                </div>
                <div className={styles.filter}>
                    <Select
                        compact
                        aria-label={t`Роль`}
                        value={filters.roleId ?? ""}
                        onChange={(value) => setFilter("role", value)}
                        options={[
                            { value: "", label: t`Усі ролі` },
                            ...(roles.data ?? []).map((role) => ({ value: role.id, label: role.name })),
                        ]}
                    />
                </div>
            </div>

            {users.isPending && <SkeletonTable rows={8} columns={3} avatar />}
            {users.data && (
                <DataGrid
                    columns={columns}
                    result={users.data}
                    rowKey={(item) => item.id}
                    caption={t`Користувачі`}
                    emptyIcon={Users}
                    emptyTitle={t`Користувачів не знайдено`}
                />
            )}
        </>
    );
}
