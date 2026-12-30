import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowRight, FolderDown, FolderUp, Upload } from "lucide-react";
import type { JobDirection, JobDto } from "@/shared/api/schema";
import { JobStateBadge } from "@/shared/exchange/JobStateBadge";
import { subjectOf } from "@/shared/exchange/jobs";
import { jobsQuery, unseenJobsQuery } from "@/shared/exchange/jobsApi";
import { useJobChanges } from "@/shared/exchange/useJob";
import { useSeenJobs } from "@/shared/exchange/useSeenJobs";
import { formatDateTime } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { DownloadJob } from "@/features/exchange/components/DownloadJob";

/** Why no column sorts: the server keeps one order of the jobs. */
const newestFirst = "The jobs are few and short-lived, the server lists them the newest first.";

/**
 * The exports and imports of the person: every file the cabinet made for them, taken here alone, and the files given to it,
 * with what each of them waits for. What ended since the last visit is marked as new.
 * @returns The page.
 */
export function ExchangePage() {
    const { t, i18n } = useLingui();
    const [params] = useViewParams();
    const direction: JobDirection = params.get("tab") === "import" ? "Import" : "Export";
    const { page, pageSize } = readGridView(params);
    const jobs = useQuery(jobsQuery({ direction, page, pageSize }));
    const unseen = useQuery(unseenJobsQuery);
    const fresh = useSeenJobs(jobs.data?.items ?? []);
    useJobChanges();
    const imports = direction === "Import";
    const listed = (jobs.data?.totalCount ?? 0) > 0;

    const columns: GridColumn<JobDto>[] = [
        {
            key: "file",
            title: t`Файл`,
            unsorted: newestFirst,
            primary: true,
            render: (job) => <GridPrimary to={`/exchange/${job.id}`}>{job.fileName ?? i18n._(subjectOf(job.kind).name)}</GridPrimary>,
        },
        {
            key: "subject",
            title: t({ message: "Дані", context: "job" }),
            unsorted: newestFirst,
            render: (job) => i18n._(subjectOf(job.kind).name),
        },
        {
            key: "state",
            title: t`Статус`,
            unsorted: newestFirst,
            // A new file is ready by itself, so one mark says both; any other end keeps its state beside the mark.
            render: (job) => (
                <>
                    {!(fresh.has(job.id) && job.canDownload) && <JobStateBadge job={job} />}{" "}
                    {fresh.has(job.id) && <Badge tone="inverse">{t({ message: "Новий", context: "job" })}</Badge>}
                </>
            ),
        },
        {
            key: "created",
            title: imports ? t({ message: "Передано", context: "job" }) : t({ message: "Замовлено", context: "job" }),
            unsorted: newestFirst,
            render: (job) => formatDateTime(job.createdAt),
        },
        {
            key: "expires",
            title: t({ message: "Доступний до", context: "job" }),
            unsorted: newestFirst,
            render: (job) => (job.expiresAt && job.state !== "Expired" ? formatDateTime(job.expiresAt) : "—"),
        },
    ];
    if (!imports) {
        columns.push({ key: "file-actions", title: t`Дії`, actions: true, render: (job) => job.canDownload && <DownloadJob job={job} /> });
    }

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Файли та імпорт`}
                subtitle={t`Файли, які кабінет готує на Ваш запит, і файли, які Ви передали на імпорт. Їх бачите лише Ви.`}
                actions={imports && listed && <ImportWays />}
            />
            <Tabs label={t`Файли та імпорт`}>
                <Tab to="?tab=export" active={!imports} icon={FolderDown}>
                    {t`Експорт`}
                    <NewCount count={unseen.data?.exports ?? 0} />
                </Tab>
                <Tab to="?tab=import" active={imports} icon={FolderUp}>
                    {t`Імпорт`}
                    <NewCount count={unseen.data?.imports ?? 0} />
                </Tab>
            </Tabs>
            {jobs.isPending && <SkeletonTable rows={6} columns={imports ? 5 : 6} />}
            {jobs.data && (
                <DataGrid
                    columns={columns}
                    result={jobs.data}
                    rowKey={(job) => job.id}
                    caption={imports ? t`Імпорт` : t`Експорт`}
                    emptyIcon={imports ? FolderUp : FolderDown}
                    emptyTitle={imports ? t`Файлів на імпорт ще не було` : t`Експортів ще не було`}
                    emptyText={
                        imports
                            ? t`Тут з'явиться кожен файл, який Ви передасте на імпорт: зі звітом перевірки та результатом.`
                            : t`Натисніть «Експорт» у потрібному переліку. Кабінет підготує файл, і Ви завантажите його звідси.`
                    }
                    emptyAction={imports ? <ImportWays /> : <ExportWay />}
                />
            )}
        </>
    );
}

/**
 * How many files of a tab ended and were not seen yet.
 * @param props The number.
 * @returns The number, or nothing for none.
 */
function NewCount({ count }: { readonly count: number }) {
    const { t } = useLingui();
    return (
        count > 0 && (
            <Badge tone="inverse">
                <span aria-label={t`Нових: ${count}`}>{count}</span>
            </Badge>
        )
    );
}

/**
 * The ways to the imports the person may run.
 * @returns The links; nothing for somebody who imports nothing.
 */
function ImportWays() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const users = hasPermission(user, Permissions.usersImport);
    const counterparties = hasPermission(user, Permissions.counterpartiesManage);
    return (
        (users || counterparties) && (
            <div className={layout.cluster}>
                {users && (
                    <ButtonLink to="/admin/users/import" variant="secondary" icon={Upload}>
                        {t`Імпорт користувачів`}
                    </ButtonLink>
                )}
                {counterparties && (
                    <ButtonLink to="/counterparties/import" variant="secondary" icon={Upload}>
                        {t`Імпорт контрагентів`}
                    </ButtonLink>
                )}
            </div>
        )
    );
}

/**
 * The way to the list most people export.
 * @returns The link; nothing for somebody who sees no documents.
 */
function ExportWay() {
    const { t } = useLingui();
    return (
        hasPermission(useCurrentUser(), Permissions.documentsView) && (
            <ButtonLink to="/documents" variant="secondary" iconEnd={ArrowRight}>
                {t`До документів`}
            </ButtonLink>
        )
    );
}
