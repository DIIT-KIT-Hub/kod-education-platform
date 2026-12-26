import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Files, Library, PanelTop, Plus } from "lucide-react";
import type { DocumentTypeDto } from "@/shared/api/schema";
import { kyivDay } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { managedTypesQuery } from "@/features/documents/api/documentTypesApi";
import { numberOf } from "@/features/documents/lib/documentTypes";
import { letterheadsAddress } from "@/features/documents/lib/letterheads";

/**
 * The types of documents of the organization: their numbers, own fields and state. The name opens a type.
 * @returns The page.
 */
export function DocumentTypesPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const [params] = useViewParams();
    const types = useQuery(managedTypesQuery);
    const day = kyivDay(new Date());
    const unit = t({ message: "ПІДРОЗДІЛ", context: "document-number" });

    const columns: GridColumn<DocumentTypeDto>[] = [
        {
            key: "name",
            title: t`Вид документа`,
            primary: true,
            render: (type) => (
                <GridPrimary to={`/admin/document-types/${type.id}`} secondary={type.description}>
                    {type.name}
                </GridPrimary>
            ),
        },
        {
            key: "number",
            title: t`Приклад номера`,
            render: (type) => <span className={layout.mono}>{numberOf(type.numberTemplate, { code: type.code, unit, day })}</span>,
        },
        { key: "fields", title: t`Власних полів`, end: true, render: (type) => type.fields.length },
        { key: "documents", title: t`Документів`, end: true, render: (type) => type.documentsCount },
        {
            key: "state",
            title: t`Статус`,
            render: (type) => (type.isActive ? <Badge>{t`Активний`}</Badge> : <Badge tone="dashed">{t`Неактивний`}</Badge>),
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Види документів`}
                subtitle={t`Що обирає автор нового документа: власні поля, нумерація та маршрут за замовчуванням для кожного виду.`}
                breadcrumbs={[...hub, { text: t`Види документів` }]}
                actions={
                    <>
                        <ButtonLink to={letterheadsAddress} variant="secondary" icon={PanelTop}>
                            {t`Бланки`}
                        </ButtonLink>
                        <ButtonLink to="/admin/document-types/packs" variant="secondary" icon={Library}>
                            {t`Готові набори`}
                        </ButtonLink>
                        <ButtonLink to="/admin/document-types/new" icon={Plus}>
                            {t`Новий вид`}
                        </ButtonLink>
                    </>
                }
            />
            {types.isPending && <SkeletonTable columns={4} />}
            {types.data && (
                <DataGrid
                    columns={columns}
                    result={pageOf(types.data, Number(params.get("page")), pageSizeOf(params, 20))}
                    rowKey={(type) => type.id}
                    caption={t`Види документів`}
                    emptyIcon={Files}
                    emptyTitle={t`Видів документів ще немає`}
                    emptyText={t`Створіть перший вид або додайте готовий набір, щоб автори могли додавати документи.`}
                />
            )}
        </>
    );
}
