import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BookMarked, FileInput, Settings } from "lucide-react";
import type { AwaitingRegistrationDto, RegistrationJournalDto } from "@/shared/api/schema";
import { documentFlowNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn, type ListColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { awaitingRegistrationQuery, journalsQuery } from "@/features/documents/api/registrationApi";
import styles from "./journals.module.css";

/** The parameter of the page of the waiting documents: the page has two lists, each with an order of its own. */
const awaitingPage = "waiting";

/**
 * The registration of documents: the journals whose books the person reads and, for a registrar, the documents that wait for
 * their index.
 * @returns The page.
 */
export function RegistrationJournalsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const registers = hasPermission(user, Permissions.documentsRegister);
    const journals = useQuery(journalsQuery);
    const readable = journals.data?.filter((journal) => journal.canRead);

    const columns: ListColumn<RegistrationJournalDto>[] = [
        {
            key: "name",
            title: t`Журнал`,
            primary: true,
            sortValue: (journal) => journal.name,
            render: (journal) => <GridPrimary to={`/documents/journals/${journal.id}`}>{journal.name}</GridPrimary>,
        },
        {
            key: "flow",
            title: t`Документи`,
            sortValue: (journal) => t(documentFlowNames[journal.flow]),
            render: (journal) => <Badge>{t(documentFlowNames[journal.flow])}</Badge>,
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
                subtitle={t`Вхідні, вихідні та внутрішні документи організації з їхніми індексами й датами.`}
                actions={
                    <>
                        {hasPermission(user, Permissions.documentsJournals) && (
                            <ButtonLink to="/admin/registration-journals" variant="secondary" icon={Settings}>
                                {t`Налаштувати журнали`}
                            </ButtonLink>
                        )}
                        {registers && (
                            <ButtonLink to="/documents/incoming/new" icon={FileInput}>
                                {t`Зареєструвати вхідний`}
                            </ButtonLink>
                        )}
                    </>
                }
            />
            {journals.isPending && <SkeletonTable columns={3} />}
            {readable && (
                <DataGrid
                    columns={columns}
                    rows={readable}
                    rowKey={(journal) => journal.id}
                    caption={t`Журнали реєстрації`}
                    emptyIcon={BookMarked}
                    emptyTitle={t`Журналів, які Ви можете читати, немає`}
                    emptyText={t`Журнали створює адміністратор організації.`}
                />
            )}
            {registers && <AwaitingDocuments />}
        </>
    );
}

/**
 * The documents whose routes ended and which wait for a registrar; the card of each registers it.
 * @returns The list.
 */
function AwaitingDocuments() {
    const { t } = useLingui();
    const [params] = useViewParams();
    const waiting = useQuery(awaitingRegistrationQuery(readGridView(params, awaitingPage))).data;

    const columns: GridColumn<AwaitingRegistrationDto>[] = [
        {
            key: "title",
            title: t`Документ`,
            primary: true,
            sortKey: "title",
            render: (item) => (
                <GridPrimary to={`/documents/${item.id}`} secondary={item.typeName}>
                    {item.title}
                </GridPrimary>
            ),
        },
        { key: "unit", title: t`Підрозділ`, sortKey: "unit", render: (item) => item.unitName },
        {
            key: "completed",
            title: t`Завершено`,
            sortKey: "completed",
            render: (item) => (item.completedAt ? formatDateTime(item.completedAt) : "—"),
        },
    ];

    return (
        <section className={styles.section} aria-labelledby="awaiting-registration">
            <h2 id="awaiting-registration">{t`Очікують на реєстрацію`}</h2>
            {!waiting && <SkeletonTable rows={3} columns={3} />}
            {waiting && (
                <DataGrid
                    columns={columns}
                    result={waiting}
                    rowKey={(item) => item.id}
                    caption={t`Очікують на реєстрацію`}
                    emptyIcon={BookMarked}
                    emptyTitle={t`Усі документи зареєстровано`}
                    emptyText={t`Тут з'являться документи, які завершили маршрут і ще не мають індексу.`}
                    pageParam={awaitingPage}
                />
            )}
        </section>
    );
}
