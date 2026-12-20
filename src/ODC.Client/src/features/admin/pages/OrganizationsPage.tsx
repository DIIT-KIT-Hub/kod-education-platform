import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Building2, CirclePause, CirclePlay, Info, Plus, Users } from "lucide-react";
import type { OrganizationListItemDto } from "@/shared/api/schema";
import { formatDate, formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import styles from "./admin.module.css";
import { Alert } from "@/shared/ui/Alert";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import { organizationsQuery } from "@/features/admin/api/adminApi";
import { OrganizationActionButtons, useOrganizationActions } from "@/features/admin/components/OrganizationActions";
import { OrganizationStateBadge } from "@/features/admin/components/OrganizationStateBadge";
import { useListParams } from "@/features/admin/hooks/useListParams";

/**
 * The registry of organizations for a platform administrator: the totals, every organization with its state,
 * database, people and creation date, and the actions (suspend, resume, new database passwords, deletion). A row
 * opens the organization's page. A new organization is a new top-level unit of the structure.
 * @returns The page.
 */
export function OrganizationsPage() {
    const { t } = useLingui();
    const organizations = useQuery(organizationsQuery);
    const actions = useOrganizationActions();
    const items = organizations.data ?? [];
    const { list } = useListParams();

    const columns: GridColumn<OrganizationListItemDto>[] = [
        {
            key: "name",
            title: t`Організація`,
            primary: true,
            render: (organization) => (
                <GridPrimary
                    to={`/admin/organizations/${organization.code}`}
                    secondary={[organization.shortName, organization.code].filter(Boolean).join(" · ")}
                >
                    {organization.name}
                </GridPrimary>
            ),
        },
        {
            key: "state",
            title: t`Статус`,
            render: (organization) => (
                <OrganizationStateBadge state={organization.state} isCurrent={organization.isCurrent} step={organization.creationStep} />
            ),
        },
        {
            key: "database",
            title: t`База даних`,
            render: (organization) => organization.databaseName,
        },
        { key: "members", title: t`Працівники`, end: true, render: (organization) => formatNumber(organization.memberCount) },
        { key: "created", title: t`Створено`, nowrap: true, render: (organization) => formatDate(organization.createdAt) },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (organization) => (
                <span className={styles.rowActions}>
                    <OrganizationActionButtons organization={organization} actions={actions} />
                </span>
            ),
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Організації`}
                subtitle={t`Кожна організація має власну базу даних, ролі PostgreSQL і ключ шифрування файлів. Відкрийте організацію, щоб побачити її людей, адміністраторів, дані й останні події.`}
                breadcrumbs={[{ text: t`Адміністрування`, to: "/admin" }, { text: t`Організації` }]}
                actions={
                    <ButtonLink to="/admin/units/new?top=true" icon={Plus}>
                        {t`Нова організація`}
                    </ButtonLink>
                }
            />

            <div className={layout.stackLg}>
                {organizations.data && (
                    <div className={[layout.colsStats, styles.totals].join(" ")}>
                        <StatCard icon={Building2} label={t`Організації`} value={formatNumber(items.length)} inverse />
                        <StatCard
                            icon={CirclePlay}
                            label={t`Працюють`}
                            value={formatNumber(items.filter((o) => o.state === "Active").length)}
                        />
                        <StatCard
                            icon={CirclePause}
                            label={t`Призупинено`}
                            value={formatNumber(items.filter((o) => o.state === "Suspended").length)}
                        />
                        <StatCard
                            icon={Users}
                            label={t`Усього працівників`}
                            value={formatNumber(items.reduce((sum, o) => sum + o.memberCount, 0))}
                        />
                    </div>
                )}
                {organizations.isPending && <SkeletonTable columns={6} />}
                {organizations.data && (
                    <DataGrid
                        columns={columns}
                        result={{
                            items: items.slice((list.page - 1) * list.pageSize, list.page * list.pageSize),
                            page: list.page,
                            pageSize: list.pageSize,
                            totalCount: items.length,
                        }}
                        rowKey={(organization) => organization.id}
                        caption={t`Організації`}
                        emptyIcon={Building2}
                        emptyTitle={t`Організацій ще немає`}
                        emptyText={t`Створіть підрозділ верхнього рівня з типом «організація».`}
                    />
                )}
                <Alert tone="outline" icon={Info}>
                    {t`Нова організація — це новий підрозділ верхнього рівня з типом «організація» у структурі. Видалити можна лише призупинену організацію: разом з нею назавжди зникнуть її база, файли та ключ. Резервні копії робить оператор сервера.`}
                </Alert>
            </div>

            {actions.dialog}
        </>
    );
}
