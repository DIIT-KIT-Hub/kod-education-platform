import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Building2, CircleAlert, CirclePause, CirclePlay, Info, Plus, Users } from "lucide-react";
import type { OrganizationListItemDto } from "@/shared/api/schema";
import { organizationStateNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay, formatNumber } from "@/shared/i18n/format";
import { momentOf } from "@/shared/lib/sorting";
import layout from "@/shared/styles/layout.module.css";
import styles from "./admin.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type ListColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import { deletionWaits, organizationsQuery } from "@/features/admin/api/adminApi";
import { OrganizationStateBadge } from "@/features/admin/components/OrganizationStateBadge";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";

/**
 * The registry of organizations for a platform administrator: the totals and every organization with its state, people
 * and creation date. A row opens the organization's page, which holds its database and the actions on it (suspend,
 * resume, new database passwords, deletion). A new organization is a new top-level unit of the structure.
 * @returns The page.
 */
export function OrganizationsPage() {
    const { t, i18n } = useLingui();
    const organizations = useQuery(organizationsQuery);
    const hub = useAdminCrumbs();
    const items = organizations.data ?? [];

    const columns: ListColumn<OrganizationListItemDto>[] = [
        {
            key: "name",
            title: t`Організація`,
            sortValue: (organization) => organization.name,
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
            // The word of the badge.
            sortValue: (organization) =>
                deletionWaits(organization) ? t`Видалення призначено` : i18n._(organizationStateNames[organization.state]),
            render: (organization) => (
                <span className={styles.badges}>
                    <OrganizationStateBadge
                        state={organization.state}
                        isCurrent={organization.isCurrent}
                        step={organization.creationStep}
                        deleteAfter={organization.deleteAfter}
                    />{" "}
                    {organization.state === "Deleting" && organization.deletionFailedAt && (
                        <span
                            title={t`Остання спроба видалення не вдалася ${formatDateTime(organization.deletionFailedAt)}. Причина — на сторінці організації.`}
                        >
                            <Badge tone="danger" icon={CircleAlert}>
                                {t`Видалення не вдається`}
                            </Badge>
                        </span>
                    )}
                </span>
            ),
        },
        {
            key: "members",
            title: t`Працівники`,
            sortValue: (organization) => organization.memberCount,
            end: true,
            render: (organization) => formatNumber(organization.memberCount),
        },
        {
            key: "created",
            title: t`Створено`,
            sortValue: (organization) => momentOf(organization.createdAt),
            render: (organization) => <span title={formatDateTime(organization.createdAt)}>{formatDay(organization.createdAt)}</span>,
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Організації`}
                subtitle={t`Кожна організація має власну базу даних, ролі PostgreSQL і ключ шифрування файлів. Відкрийте організацію, щоб побачити її людей, адміністраторів, дані й останні події.`}
                breadcrumbs={[...hub, { text: t`Організації` }]}
                width="wide"
                actions={
                    <ButtonLink to="/admin/units/new?top=true" icon={Plus}>
                        {t`Нова організація`}
                    </ButtonLink>
                }
            />

            <div className={layout.stackLg}>
                {organizations.data && (
                    <div className={[layout.colsStats, styles.totals].join(" ")}>
                        <StatCard icon={Building2} label={t`Організації`} value={formatNumber(items.length)} />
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
                {organizations.isPending && <SkeletonTable columns={4} />}
                {organizations.data && (
                    <DataGrid
                        columns={columns}
                        rows={items}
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
        </>
    );
}
