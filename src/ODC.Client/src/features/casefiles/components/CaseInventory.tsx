import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileText } from "lucide-react";
import type { CaseInventoryItemDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { caseInventoryQuery } from "@/features/casefiles/api/caseFilesApi";

/**
 * Props of {@link CaseInventory}.
 */
export interface CaseInventoryProps {
    /** The case. */
    readonly id: string;
}

/**
 * The inventory of a case: every document in the order of registration until sorted; the number of a line stays its own. A
 * destroyed one keeps its line with the act; one the person may not see shows its number alone.
 * @param props The props.
 * @returns The card.
 */
export function CaseInventory({ id }: CaseInventoryProps) {
    const { t } = useLingui();
    const [params] = useViewParams();
    const result = useQuery(caseInventoryQuery(id, readGridView(params)));

    /**
     * The title of a line, or what stands in its place.
     * @param item The line.
     * @returns The cell.
     */
    function titleOf(item: CaseInventoryItemDto) {
        const act = item.actName;
        const destroyed = act && t`Знищено за актом ${act}`;
        if (item.documentId) {
            return <GridPrimary to={`/documents/${item.documentId}`}>{item.title}</GridPrimary>;
        }

        return (
            <>
                <div className={[layout.truncate, !item.title && layout.muted].filter(Boolean).join(" ")}>
                    {item.title ?? t`Ви не маєте доступу до цього документа`}
                </div>
                {destroyed && <div className={[layout.truncate, layout.textSm, layout.muted].join(" ")}>{destroyed}</div>}
            </>
        );
    }

    const columns: GridColumn<CaseInventoryItemDto>[] = [
        { key: "title", title: t`Документ`, sortKey: "title", primary: true, render: titleOf },
        { key: "position", title: t`№ з/п`, sortKey: "position", numeric: true, render: (item) => item.position },
        { key: "number", title: t`Номер`, sortKey: "number", numeric: true, render: (item) => item.registrationNumber },
        { key: "registered", title: t`Зареєстровано`, sortKey: "registered", render: (item) => formatDay(item.registeredAt) },
    ];

    return (
        <Card title={t`Внутрішній опис справи`}>
            {result.isPending && <SkeletonTable rows={5} columns={3} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => String(item.position)}
                    caption={t`Внутрішній опис справи`}
                    emptyIcon={FileText}
                    emptyTitle={t`У справі ще немає документів`}
                    emptyText={t`Покладіть до неї завершений документ із його картки або кілька одразу з реєстру.`}
                />
            )}
        </Card>
    );
}
