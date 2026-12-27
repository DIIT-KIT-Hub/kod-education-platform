import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BookMarked, Plus } from "lucide-react";
import type { RegistrationJournalDto } from "@/shared/api/schema";
import { documentFlowNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type ListColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { journalsQuery } from "@/features/documents/api/registrationApi";
import { indexOf } from "@/features/documents/lib/registration";

/**
 * The registration journals of the organization: what each registers, how its indexes look and whether it is in use. The
 * name opens its settings.
 * @returns The page.
 */
export function JournalsAdminPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const journals = useQuery(journalsQuery);
    const day = kyivDay(new Date());
    const unit = t({ message: "ПІДРОЗДІЛ", context: "document-number" });
    const code = t({ message: "КОД", context: "document-number" });

    /**
     * The index a document would get in a journal today.
     * @param journal The journal.
     * @returns The example.
     */
    function exampleOf(journal: RegistrationJournalDto): string {
        return indexOf(journal.indexTemplate, journal.code, { code, unit, day });
    }

    const columns: ListColumn<RegistrationJournalDto>[] = [
        {
            key: "name",
            title: t`Журнал`,
            primary: true,
            sortValue: (journal) => journal.name,
            render: (journal) => <GridPrimary to={`/admin/registration-journals/${journal.id}`}>{journal.name}</GridPrimary>,
        },
        {
            key: "flow",
            title: t`Документи`,
            sortValue: (journal) => t(documentFlowNames[journal.flow]),
            render: (journal) => <Badge>{t(documentFlowNames[journal.flow])}</Badge>,
        },
        {
            key: "index",
            title: t`Приклад індексу`,
            sortValue: exampleOf,
            render: (journal) => <span className={layout.mono}>{exampleOf(journal)}</span>,
        },
        {
            key: "units",
            title: t`Підрозділи`,
            // A journal of every unit has more of them than one that names some.
            sortValue: (journal) => journal.unitIds.length || Number.MAX_SAFE_INTEGER,
            render: (journal) => (journal.unitIds.length === 0 ? t`Усі` : journal.unitIds.length),
        },
        { key: "count", title: t`Записів`, end: true, sortValue: (journal) => journal.entryCount, render: (journal) => journal.entryCount },
        {
            key: "state",
            title: t`Статус`,
            sortValue: (journal) => (journal.isActive ? t`Активний` : t`Неактивний`),
            render: (journal) => (journal.isActive ? <Badge>{t`Активний`}</Badge> : <Badge tone="dashed">{t`Неактивний`}</Badge>),
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Журнали реєстрації`}
                subtitle={t`У яких журналах організація реєструє документи та який індекс вони отримують.`}
                breadcrumbs={[...hub, { text: t`Журнали реєстрації` }]}
                actions={
                    <ButtonLink to="/admin/registration-journals/new" icon={Plus}>
                        {t`Новий журнал`}
                    </ButtonLink>
                }
            />
            {journals.isPending && <SkeletonTable columns={5} />}
            {journals.data && (
                <DataGrid
                    columns={columns}
                    rows={journals.data}
                    rowKey={(journal) => journal.id}
                    caption={t`Журнали реєстрації`}
                    emptyIcon={BookMarked}
                    emptyTitle={t`Журналів ще немає`}
                    emptyText={t`Створіть журнал, щоб реєструвати документи.`}
                />
            )}
        </>
    );
}
