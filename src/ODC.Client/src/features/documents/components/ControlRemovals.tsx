import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Eye } from "lucide-react";
import type { ControlRemovalDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { controlRemovalsQuery, type ControlPeriod } from "@/features/documents/api/resolutionsApi";

/**
 * What was taken off control in a period: by whom, when and why.
 * @param props The period.
 * @returns The card.
 */
export function ControlRemovals({ days }: { readonly days: ControlPeriod }) {
    const { t } = useLingui();
    const [params] = useViewParams();
    const removals = useQuery(controlRemovalsQuery(days, readGridView(params)));
    const columns: GridColumn<ControlRemovalDto>[] = [
        {
            key: "text",
            title: t`Доручення`,
            sortKey: "text",
            primary: true,
            render: ({ resolution }) => {
                const { registrationNumber, documentTitle } = resolution;
                return (
                    <GridPrimary
                        to={`/documents/${resolution.documentId}#resolution-${resolution.id}`}
                        secondary={registrationNumber ? t`№ ${registrationNumber} · ${documentTitle}` : documentTitle}
                    >
                        {resolution.text}
                    </GridPrimary>
                );
            },
        },
        { key: "by", title: t`Хто зняв`, sortKey: "by", render: ({ by }) => <PersonName name={by.fullName} photoId={by.photoId} /> },
        { key: "removedAt", title: t`Коли`, sortKey: "removedAt", render: (item) => formatDateTime(item.removedAt) },
        { key: "reason", title: t`Причина`, sortKey: "reason", width: 32, render: (item) => item.reason },
    ];

    return (
        <Card title={t`Знято з контролю`} subtitle={t`Хто, коли й чому зняв доручення з контролю за обраний період.`}>
            {removals.isPending && <SkeletonTable rows={3} columns={4} />}
            {removals.data && (
                <DataGrid
                    columns={columns}
                    result={removals.data}
                    rowKey={(item) => item.id}
                    caption={t`Доручення, зняті з контролю`}
                    emptyIcon={Eye}
                    emptyTitle={t`З контролю нічого не знімали`}
                    emptyText={t`Тут з'являться доручення, які зняли з контролю, і причини.`}
                />
            )}
        </Card>
    );
}
