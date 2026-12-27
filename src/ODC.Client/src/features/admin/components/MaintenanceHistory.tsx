import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Construction } from "lucide-react";
import { maintenanceWindowsQuery, type MaintenanceWindowDto } from "@/features/admin/api/maintenanceApi";
import { hasBegun, plannedTime, stageOf } from "@/features/admin/lib/maintenance";
import { maintenanceModeNames, maintenanceOutcomeNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { useListParams } from "@/shared/lib/listParams";
import { Badge } from "@/shared/ui/Badge";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { SkeletonTable } from "@/shared/ui/Skeleton";

/**
 * Props of {@link MaintenanceHistory}.
 */
export interface MaintenanceHistoryProps {
    /** The server's time. */
    readonly now: Date;
}

/**
 * Every maintenance of the cabinet, the open one first, then the newest, unless the person orders the list by a column. Its
 * rows lead nowhere: what a window holds is all in its row.
 * @param props The props.
 * @returns The list.
 */
export function MaintenanceHistory({ now }: MaintenanceHistoryProps) {
    const { t } = useLingui();
    const { list } = useListParams();
    const windows = useQuery(maintenanceWindowsQuery(list));

    /**
     * Who ended a window.
     * @param item The window.
     * @returns The name; the clock and the operator have none of their own.
     */
    function endedBy(item: MaintenanceWindowDto): string {
        if (stageOf(item, now) !== null) {
            return "—";
        }

        if (item.endedBy) {
            return item.endedBy;
        }

        // The clock writes down the planned end itself.
        const isByClock = item.endsAutomatically && (item.endedAt === null || Date.parse(item.endedAt) === Date.parse(item.endsAt));
        return isByClock ? t({ message: "автоматично", context: "maintenance" }) : t`оператор сервера`;
    }

    const columns: GridColumn<MaintenanceWindowDto>[] = [
        {
            key: "planned",
            title: t`Плановий час`,
            sortKey: "planned",
            primary: true,
            render: (item) => <strong>{plannedTime(item)}</strong>,
        },
        { key: "mode", title: t`Режим`, sortKey: "mode", render: (item) => t(maintenanceModeNames[item.mode]) },
        {
            key: "ended",
            title: t`Фактичний кінець`,
            sortKey: "ended",
            render: (item) => formatDateTime(item.endedAt ?? (stageOf(item, now) === null ? item.endsAt : null)),
        },
        {
            key: "outcome",
            title: t`Результат`,
            sortKey: "outcome",
            render: (item) =>
                stageOf(item, now) === null ? (
                    <Badge tone="outline">{t(maintenanceOutcomeNames[item.outcome ?? "Completed"])}</Badge>
                ) : (
                    <Badge tone="dashed">
                        {hasBegun(item, now)
                            ? t({ message: "Триває", context: "maintenance" })
                            : t({ message: "Заплановано", context: "maintenance" })}
                    </Badge>
                ),
        },
        { key: "createdBy", title: t`Хто запланував`, sortKey: "createdBy", render: (item) => item.createdBy ?? t`оператор сервера` },
        { key: "endedBy", title: t`Хто завершив`, sortKey: "endedBy", render: endedBy },
    ];

    return (
        <Card title={t`Історія обслуговування`}>
            {windows.isPending && <SkeletonTable columns={6} />}
            {windows.data && (
                <DataGrid
                    columns={columns}
                    result={windows.data}
                    rowKey={(item) => item.id}
                    caption={t`Історія обслуговування`}
                    emptyIcon={Construction}
                    emptyTitle={t`Обслуговування ще не було`}
                    emptyText={t`Тут з'являться заплановані, завершені й скасовані обслуговування.`}
                />
            )}
        </Card>
    );
}
