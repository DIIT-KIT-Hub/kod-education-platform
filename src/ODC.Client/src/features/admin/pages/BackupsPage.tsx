import type { MessageDescriptor } from "@lingui/core";
import { msg, plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { DatabaseBackup, Info } from "lucide-react";
import type { BackupRunDto, BackupStatusDto, BackupTargetDto, BackupTrigger } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { momentOf } from "@/shared/lib/sorting";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn, type ListColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import { backupsQuery, backupStatusQuery, isUnderWay, platformTarget } from "@/features/admin/api/backupsApi";
import { BackupOutcomeBadge, BackupTargetBadge } from "@/features/admin/components/BackupState";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { useBackupRequest } from "@/features/admin/hooks/useBackupRequest";
import { useListParams } from "@/shared/lib/listParams";

/** The view parameter of the page of the summary. */
const summaryPage = "targets";

/**
 * Where the state of a target stands among the others, in the words of its badge: from what is in order to what failed.
 * @param target The platform or an organization with its newest backups.
 * @returns The place.
 */
function stateRank(target: BackupTargetDto): number {
    if (isUnderWay(target.newest)) {
        return 1;
    }

    if (target.newest?.outcome === "Failed") {
        return 5;
    }

    if (!target.newestGood) {
        return 4;
    }

    if (target.needsAttention) {
        return target.newestGood.problem ? 3 : 2;
    }

    return 0;
}

/** Who begins backups. */
const triggerNames: Record<BackupTrigger, MessageDescriptor> = {
    Scheduled: msg({ message: "За розкладом", context: "backup" }),
    Operator: msg({ message: "Команда оператора", context: "backup" }),
    Administrator: msg({ message: "Запит адміністратора", context: "backup" }),
};

/**
 * The backups for a platform administrator: whether the platform and every organization have a fresh one, and the list of
 * them all. There is no restoring here: it replaces everything written since, so it is the operator's command on the server.
 * @returns The page.
 */
export function BackupsPage() {
    const { t } = useLingui();
    const crumbs = useAdminCrumbs();
    const status = useQuery(backupStatusQuery);
    return (
        <>
            <PageHeader
                title={t`Резервні копії`}
                subtitle={t`Копії платформи (головна база, облікові записи, ключі) та кожної організації: коли їх створено й чи вони читаються.`}
                breadcrumbs={[...crumbs, { text: t`Резервні копії` }]}
                width="wide"
            />
            <div className={layout.stackLg}>
                {status.isPending && <SkeletonTable columns={4} />}
                {status.data && <Summary status={status.data} />}
                <Runs targets={status.data?.targets ?? []} />
                <Alert tone="outline" icon={Info}>
                    {t`Відновлює з копії лише оператор командою на сервері: відновлення замінює все, що з'явилося після створення копії. Копії лежать на сервері кабінету, тому їх треба регулярно переносити на інший носій.`}
                </Alert>
            </div>
        </>
    );
}

/**
 * Props of {@link Summary}.
 */
interface SummaryProps {
    /** The newest backups. */
    readonly status: BackupStatusDto;
}

/**
 * The newest good backup of the platform and of every organization, those that need attention first.
 * @param props The props.
 * @returns The card.
 */
function Summary({ status }: SummaryProps) {
    const { t } = useLingui();
    const { busy, request } = useBackupRequest();
    const attention = status.targets.filter((target) => target.needsAttention);
    const ordered = [...attention, ...status.targets.filter((target) => !target.needsAttention)];
    const hour = `${String(status.scheduleHour).padStart(2, "0")}:00`;

    const columns: ListColumn<BackupTargetDto>[] = [
        {
            key: "name",
            title: t`Що копіюється`,
            sortValue: (target) => target.name ?? t`Платформа`,
            primary: true,
            render: (target) =>
                target.organizationId === null ? (
                    <strong>{t`Платформа`}</strong>
                ) : (
                    <GridPrimary to={`/admin/organizations/${target.code}`} secondary={target.code}>
                        {target.name}
                    </GridPrimary>
                ),
        },
        { key: "state", title: t`Статус`, sortValue: stateRank, render: (target) => <BackupTargetBadge target={target} /> },
        {
            key: "good",
            title: t`Остання вдала копія`,
            sortValue: (target) => momentOf(target.newestGood?.startedAt),
            render: (target) => (target.newestGood ? formatDateTime(target.newestGood.startedAt) : "—"),
        },
        {
            key: "request",
            title: t`Дії`,
            actions: true,
            render: (target) => {
                const name = target.name ?? t`Платформа`;
                return (
                    <Button
                        variant="secondary"
                        size="sm"
                        icon={DatabaseBackup}
                        aria-label={t`Створити зараз: ${name}`}
                        busy={busy === (target.organizationId ?? platformTarget)}
                        // The pressed button is only busy, so it keeps the focus the confirmation gives back.
                        disabled={(busy !== null && busy !== (target.organizationId ?? platformTarget)) || isUnderWay(target.newest)}
                        onClick={() => void request(target.organizationId)}
                    >
                        {t`Створити зараз`}
                    </Button>
                );
            },
        },
    ];

    return (
        <Card
            title={t`Останні копії`}
            subtitle={
                status.scheduleEnabled
                    ? t`Кабінет створює копії щодня о ${hour} за Києвом.`
                    : t`Щоденні копії вимкнено: їх вмикає оператор у налаштуваннях сервера.`
            }
        >
            <div className={layout.stack}>
                {attention.length > 0 && (
                    <Alert tone="danger" title={t`Перевірте резервні копії`}>
                        {t`Позначені нижче не мають свіжої вдалої копії: остання спроба не вдалася, копія неповна або старша за ${plural(status.warnAfterHours, { one: "# годину", few: "# години", many: "# годин", other: "# години" })}.`}
                    </Alert>
                )}
                <DataGrid
                    columns={columns}
                    rows={ordered}
                    rowKey={(target) => target.organizationId ?? platformTarget}
                    caption={t`Останні копії`}
                    emptyIcon={DatabaseBackup}
                    emptyTitle={t`Копій ще немає`}
                    pageParam={summaryPage}
                />
            </div>
        </Card>
    );
}

/**
 * Props of {@link Runs}.
 */
interface RunsProps {
    /** What can be filtered by. */
    readonly targets: readonly BackupTargetDto[];
}

/**
 * Every backup, newest first unless sorted by a column, with the filter by what was backed up.
 * @param props The props.
 * @returns The list.
 */
function Runs({ targets }: RunsProps) {
    const { t, i18n } = useLingui();
    const { list, get, setFilter } = useListParams();
    const target = get("target");
    const runs = useQuery(
        backupsQuery({
            target,
            page: list.page,
            pageSize: list.pageSize,
            sortBy: list.sortBy,
            descending: list.descending,
        }),
    );
    const names = new Map(targets.map((item) => [item.organizationId, item.name]));

    /**
     * Shows the backups of everything again; the page of the summary stays.
     */
    function reset(): void {
        setFilter("target", undefined);
    }

    const columns: GridColumn<BackupRunDto>[] = [
        {
            key: "what",
            title: t`Що копіюється`,
            sortKey: "what",
            primary: true,
            render: (run) => (
                <span className={layout.stackSm}>
                    <strong className={layout.truncate}>
                        {run.organizationId === null ? t`Платформа` : (names.get(run.organizationId) ?? run.code)}
                    </strong>
                    {run.folder && <span className={[layout.truncate, layout.textSm, layout.muted].join(" ")}>{run.folder}</span>}
                </span>
            ),
        },
        {
            key: "when",
            title: t`Коли`,
            sortKey: "when",
            render: (run) => (
                <span className={layout.stackSm}>
                    <span className={layout.truncate}>{formatDateTime(run.startedAt)}</span>
                    <span className={[layout.truncate, layout.textSm, layout.muted].join(" ")}>
                        {[i18n._(triggerNames[run.trigger]), run.requestedBy].filter(Boolean).join(" · ")}
                    </span>
                </span>
            ),
        },
        {
            key: "size",
            title: t`Розмір`,
            sortKey: "size",
            end: true,
            render: (run) => (run.sizeBytes === null ? "—" : formatFileSize(run.sizeBytes)),
        },
        { key: "outcome", title: t`Результат`, sortKey: "outcome", width: 28, render: (run) => <BackupOutcomeBadge run={run} /> },
        {
            key: "verified",
            title: t`Перевірено читанням`,
            sortKey: "verified",
            render: (run) => (run.verifiedAt ? formatDateTime(run.verifiedAt) : run.outcome === "Succeeded" ? t`Ні` : "—"),
        },
    ];

    return (
        <Card title={t`Усі копії`}>
            <div>
                <FilterBar
                    quick={
                        <Select
                            compact
                            aria-label={t`Чиї копії показати`}
                            value={target ?? ""}
                            onChange={(value) => setFilter("target", value)}
                            options={[
                                { value: "", label: t`Платформа й організації` },
                                { value: platformTarget, label: t`Платформа` },
                                ...targets.flatMap((item) =>
                                    item.organizationId === null ? [] : [{ value: item.organizationId, label: item.name ?? item.code }],
                                ),
                            ]}
                        />
                    }
                    filtered={target !== undefined}
                    found={runs.data?.totalCount}
                    onReset={reset}
                />
                {runs.isPending && <SkeletonTable columns={5} />}
                {runs.data && (
                    <DataGrid
                        columns={columns}
                        result={runs.data}
                        rowKey={(run) => run.id}
                        caption={t`Усі копії`}
                        emptyIcon={DatabaseBackup}
                        emptyTitle={t`Копій ще немає`}
                        emptyText={t`Тут з'являться копії за розкладом, на запит і створені командою оператора.`}
                        emptyAction={target && <ResetFilters onReset={reset} />}
                    />
                )}
            </div>
        </Card>
    );
}
