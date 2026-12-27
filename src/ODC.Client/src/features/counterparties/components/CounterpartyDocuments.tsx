import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Archive, FileText } from "lucide-react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { documentStatusNames, numberName } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { counterpartyDocumentsQuery } from "@/features/counterparties/api/counterpartiesApi";

/**
 * Props of {@link CounterpartyDocuments}.
 */
export interface CounterpartyDocumentsProps {
    /** The counterparty. */
    readonly id: string;
}

/**
 * The documents that name a counterparty, the newest first until sorted: only those the user sees in the register too.
 * @param props The props.
 * @returns The list.
 */
export function CounterpartyDocuments({ id }: CounterpartyDocumentsProps) {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const archive = params.get("archive") === "true";
    const result = useQuery(counterpartyDocumentsQuery(id, archive, readGridView(params)));

    /**
     * Shows the archived documents, or the others again, from the first page.
     */
    function toggleArchive(): void {
        const next = new URLSearchParams(params);
        next.delete("page");
        if (archive) {
            next.delete("archive");
        } else {
            next.set("archive", "true");
        }

        setParams(next, { replace: true });
    }

    const columns: GridColumn<DocumentListItemDto>[] = [
        {
            key: "title",
            title: t`Документ`,
            sortKey: "title",
            primary: true,
            render: (item) => (
                <GridPrimary to={`/documents/${item.id}`} secondary={`${item.type.name} · ${item.unitName}`}>
                    {item.title}
                </GridPrimary>
            ),
        },
        { key: "number", title: t`Номер`, sortKey: "number", numeric: true, render: (item) => numberName(item.registrationNumber, t) },
        {
            key: "status",
            title: archive ? t`Статус до архіву` : t`Статус`,
            sortKey: "status",
            render: (item) => <Badge tone="outline">{t(documentStatusNames[item.archivedFrom ?? item.status])}</Badge>,
        },
        {
            key: "signatures",
            title: t`Виконано`,
            sortKey: "signatures",
            render: (item) => `${item.signedCount} / ${item.signersCount}`,
        },
        {
            key: "author",
            title: t`Автор`,
            sortKey: "author",
            render: (item) => <PersonName name={item.authorName} photoId={item.authorPhotoId} />,
        },
        {
            key: "created",
            title: t`Створено`,
            sortKey: "created",
            render: (item) => <span title={formatDateTime(item.createdAt)}>{formatDay(item.createdAt)}</span>,
        },
    ];

    return (
        <div className={layout.stack}>
            <div className={layout.cluster}>
                <Button variant="secondary" size="sm" icon={Archive} pressed={archive} onClick={toggleArchive}>
                    {t`Архівні`}
                </Button>
            </div>
            {result.isPending && <SkeletonTable rows={5} columns={3} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t`Документи контрагента`}
                    emptyIcon={FileText}
                    emptyTitle={archive ? t`В архіві немає документів цього контрагента` : t`Документів із цим контрагентом немає`}
                    emptyText={t`Тут видно лише ті документи, які Ви можете переглядати.`}
                />
            )}
        </div>
    );
}
