import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Plus, Shield } from "lucide-react";
import type { RoleListItemDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import styles from "./admin.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { roleListQuery } from "@/features/admin/api/adminApi";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import { useListParams } from "@/shared/lib/listParams";

/**
 * The roles: sets of permissions for positions.
 * @returns The page.
 */
export function RolesPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const { list, setFilter, filtered, reset } = useListParams();
    const roles = useQuery(roleListQuery(list));

    const columns: GridColumn<RoleListItemDto>[] = [
        {
            key: "name",
            title: t`Роль`,
            sortKey: "name",
            primary: true,
            render: (role) => (
                <GridPrimary to={`/admin/roles/${role.id}`} secondary={role.description}>
                    {role.name}
                </GridPrimary>
            ),
        },
        { key: "code", title: t`Код`, sortKey: "code", render: (role) => <span className={layout.mono}>{role.code}</span> },
        {
            key: "kind",
            title: t`Тип`,
            sortKey: "kind",
            render: (role) => (
                <span className={styles.badges}>
                    {role.isSystem ? <Badge tone="outline">{t`Системна`}</Badge> : <Badge tone="dashed">{t`Власна`}</Badge>}{" "}
                    {role.isLeadership && <Badge>{t`Керівна`}</Badge>}
                </span>
            ),
        },
        { key: "permissions", title: t`Дозволи`, sortKey: "permissions", end: true, render: (role) => role.permissionCount },
        { key: "users", title: t`Користувачі`, sortKey: "users", end: true, render: (role) => role.userCount },
    ];

    return (
        <>
            <PageHeader
                title={t`Ролі та дозволи`}
                subtitle={t`Роль — набір дозволів для посади. Користувач отримує дозволи всіх своїх посад.`}
                breadcrumbs={[...hub, { text: t`Ролі та дозволи` }]}
                width="wide"
                actions={
                    <ButtonLink to="/admin/roles/new" icon={Plus}>
                        {t`Нова роль`}
                    </ButtonLink>
                }
            />

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={list.search ?? ""}
                        placeholder={t`Назва або код ролі`}
                        onSearch={(value) => setFilter("search", value)}
                    />
                }
                filtered={filtered}
                found={roles.data?.totalCount}
                onReset={reset}
            />

            {roles.isPending && <SkeletonTable columns={2} />}
            {roles.data && (
                <DataGrid
                    columns={columns}
                    result={roles.data}
                    rowKey={(role) => role.id}
                    caption={t`Ролі`}
                    emptyIcon={Shield}
                    emptyTitle={t`Ролей не знайдено`}
                    emptyAction={filtered && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
