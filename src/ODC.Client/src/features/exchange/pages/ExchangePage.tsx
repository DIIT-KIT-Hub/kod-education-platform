import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowRight, FolderDown, FolderUp, Upload } from "lucide-react";
import type { JobDirection, JobDto } from "@/shared/api/schema";
import { JobStateBadge } from "@/shared/exchange/JobStateBadge";
import { subjectOf } from "@/shared/exchange/jobs";
import { jobsQuery } from "@/shared/exchange/jobsApi";
import { useJobChanges } from "@/shared/exchange/useJob";
import { formatDateTime } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";

/** Why no column sorts: the server keeps one order of the jobs. */
const newestFirst = "The jobs are few and short-lived, the server lists them the newest first.";

/**
 * The exports and imports of the person: files the cabinet made in the background and files given to it, with what each of
 * them waits for.
 * @returns The page.
 */
export function ExchangePage() {
    const { t, i18n } = useLingui();
    const [params] = useViewParams();
    const direction: JobDirection = params.get("tab") === "import" ? "Import" : "Export";
    const { page, pageSize } = readGridView(params);
    const jobs = useQuery(jobsQuery({ direction, page, pageSize }));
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
        { key: "state", title: t`Статус`, unsorted: newestFirst, render: (job) => <JobStateBadge job={job} /> },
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

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Файли та імпорт`}
                subtitle={t`Файли, які кабінет готував у фоні, і файли, які Ви передали на імпорт. Їх бачите лише Ви.`}
                actions={imports && listed && <ImportWays />}
            />
            <Tabs label={t`Файли та імпорт`}>
                <Tab to="?tab=export" active={!imports} icon={FolderDown}>
                    {t`Експорт`}
                </Tab>
                <Tab to="?tab=import" active={imports} icon={FolderUp}>
                    {t`Імпорт`}
                </Tab>
            </Tabs>
            {jobs.isPending && <SkeletonTable rows={6} columns={5} />}
            {jobs.data && (
                <DataGrid
                    columns={columns}
                    result={jobs.data}
                    rowKey={(job) => job.id}
                    caption={imports ? t`Імпорт` : t`Експорт`}
                    emptyIcon={imports ? FolderUp : FolderDown}
                    emptyTitle={imports ? t`Файлів на імпорт ще не було` : t`Великих файлів ще не було`}
                    emptyText={
                        imports
                            ? t`Тут з'явиться кожен файл, який Ви передасте на імпорт: зі звітом перевірки та результатом.`
                            : t`Невеликий файл завантажується одразу після натискання «Експорт» у потрібному переліку. Великий кабінет готує у фоні, і він з'явиться тут.`
                    }
                    emptyAction={imports ? <ImportWays /> : <ExportWay />}
                />
            )}
        </>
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
