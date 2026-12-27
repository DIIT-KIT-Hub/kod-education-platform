import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { PanelTop, Plus } from "lucide-react";
import type { LetterheadDto } from "@/shared/api/schema";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type ListColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { letterheadsQuery } from "@/features/documents/api/letterheadsApi";
import { letterheadKindNames, letterheadLayoutNames, letterheadsAddress } from "@/features/documents/lib/letterheads";

/**
 * The letterheads of the organization: what each is for, where its details stand and which types of documents use it. The
 * name opens one.
 * @returns The page.
 */
export function LetterheadsPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const letterheads = useQuery(letterheadsQuery);

    const columns: ListColumn<LetterheadDto>[] = [
        {
            key: "name",
            title: t`Бланк`,
            primary: true,
            sortValue: (letterhead) => letterhead.name,
            render: (letterhead) => <GridPrimary to={`${letterheadsAddress}/${letterhead.id}`}>{letterhead.name}</GridPrimary>,
        },
        {
            key: "kind",
            title: t`Призначення`,
            sortValue: (letterhead) => t(letterheadKindNames[letterhead.kind]),
            render: (letterhead) => t(letterheadKindNames[letterhead.kind]),
        },
        {
            key: "layout",
            title: t`Розміщення реквізитів`,
            sortValue: (letterhead) => t(letterheadLayoutNames[letterhead.layout]),
            render: (letterhead) => t(letterheadLayoutNames[letterhead.layout]),
        },
        {
            key: "types",
            title: t`Види документів`,
            sortValue: (letterhead) => letterhead.typeNames.join(", "),
            render: (letterhead) => (letterhead.typeNames.length === 0 ? "—" : letterhead.typeNames.join(", ")),
        },
        {
            key: "state",
            title: t`Статус`,
            sortValue: (letterhead) => (letterhead.isActive ? t`Активний` : t`Неактивний`),
            render: (letterhead) => (letterhead.isActive ? <Badge>{t`Активний`}</Badge> : <Badge tone="dashed">{t`Неактивний`}</Badge>),
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Бланки`}
                subtitle={t`На них кабінет друкує документи, текст яких написано в редакторі. Бланк обирають у налаштуваннях виду документа.`}
                breadcrumbs={[...hub, { text: t`Види документів`, to: "/admin/document-types" }, { text: t`Бланки` }]}
                actions={
                    <ButtonLink to={`${letterheadsAddress}/new`} icon={Plus}>
                        {t`Новий бланк`}
                    </ButtonLink>
                }
            />
            {letterheads.isPending && <SkeletonTable columns={5} />}
            {letterheads.data && (
                <DataGrid
                    columns={columns}
                    rows={letterheads.data}
                    rowKey={(letterhead) => letterhead.id}
                    caption={t`Бланки`}
                    emptyIcon={PanelTop}
                    emptyTitle={t`Бланків ще немає`}
                    emptyText={t`Створіть бланк, щоб документи з редактора мали назву й дані організації.`}
                />
            )}
        </>
    );
}
