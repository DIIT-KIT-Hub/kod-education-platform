import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Network, Plus } from "lucide-react";
import type { UnitListItemDto } from "@/shared/api/schema";
import { unitTypeIcon } from "@/shared/lib/unitTypeIcons";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { unitListQuery, unitOptionsQuery, unitTypesQuery } from "@/features/admin/api/adminApi";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import { useListParams } from "@/shared/lib/listParams";

/**
 * The units the user manages: search, organization and type filters, sorting and pages.
 * @returns The page.
 */
export function UnitsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const cabinetWide = hasPermission(user, Permissions.administrationAll);
    const hub = useAdminCrumbs();
    const { list, get, setFilter, filtered, reset } = useListParams();
    const typeId = get("type");
    const organizationId = get("organization");
    const units = useQuery(unitListQuery({ ...list, typeId, organizationId }));
    const types = useQuery(unitTypesQuery);
    const options = useQuery(unitOptionsQuery);
    const organizations = (options.data ?? []).filter((unit) => unit.depth === 0);

    const columns: GridColumn<UnitListItemDto>[] = [
        {
            key: "name",
            title: t`Назва`,
            sortKey: "name",
            primary: true,
            render: (unit) => (
                <GridPrimary to={`/admin/units/${unit.id}`} secondary={unit.parentName ?? t`Організація верхнього рівня`}>
                    {unit.name}
                </GridPrimary>
            ),
        },
        { key: "code", title: t`Код`, sortKey: "code", render: (unit) => <span className={layout.mono}>{unit.code}</span> },
        {
            key: "type",
            title: t`Тип`,
            sortKey: "type",
            render: (unit) => (
                <span className={layout.row}>
                    <Icon icon={unitTypeIcon(unit.type.icon)} size="sm" />
                    <span className={layout.truncate}>{unit.type.name}</span>
                </span>
            ),
        },
        { key: "staff", title: t`Працівники`, sortKey: "staff", end: true, render: (unit) => unit.staffCount },
        {
            key: "status",
            title: t`Статус`,
            sortKey: "status",
            render: (unit) => (unit.isActive ? <Badge tone="outline">{t`Активний`}</Badge> : <Badge tone="dashed">{t`Неактивний`}</Badge>),
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Організації та підрозділи`}
                subtitle={
                    cabinetWide
                        ? t`Усі організації кабінету та їхні підрозділи.`
                        : t`Організації, структурою яких Ви керуєте, та їхні підрозділи.`
                }
                breadcrumbs={[...hub, { text: t`Організації та підрозділи` }]}
                width="wide"
                actions={
                    <ButtonLink to="/admin/units/new" icon={Plus}>
                        {t`Новий підрозділ`}
                    </ButtonLink>
                }
            />

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={list.search ?? ""}
                        placeholder={t`Назва або код`}
                        onSearch={(value) => setFilter("search", value)}
                    />
                }
                quick={
                    <>
                        {organizations.length > 1 && (
                            <Select
                                compact
                                aria-label={t`Організація`}
                                value={organizationId ?? ""}
                                onChange={(value) => setFilter("organization", value)}
                                options={[
                                    { value: "", label: t`Усі організації` },
                                    ...organizations.map((unit) => ({ value: unit.id, label: unit.name })),
                                ]}
                            />
                        )}
                        <Select
                            compact
                            aria-label={t`Тип`}
                            value={typeId ?? ""}
                            onChange={(value) => setFilter("type", value)}
                            options={[
                                { value: "", label: t`Усі типи` },
                                ...(types.data ?? []).map((type) => ({ value: type.id, label: type.name })),
                            ]}
                        />
                    </>
                }
                filtered={filtered}
                found={units.data?.totalCount}
                onReset={reset}
            />

            {units.isPending && <SkeletonTable rows={8} columns={3} />}
            {units.data && (
                <DataGrid
                    columns={columns}
                    result={units.data}
                    rowKey={(unit) => unit.id}
                    caption={t`Підрозділи`}
                    emptyIcon={Network}
                    emptyTitle={t`Підрозділів не знайдено`}
                    emptyAction={filtered && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
