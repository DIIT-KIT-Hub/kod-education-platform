import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, FileCheck2, Hourglass, TriangleAlert, UserCog } from "lucide-react";
import type { CSSProperties } from "react";
import type { DocumentsOverviewDto, OverduePersonDto, WaitingDocumentDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { formatDay, formatDuration, formatNumber } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { Segmented } from "@/shared/ui/Segmented";
import { SkeletonCards, SkeletonTable } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import { documentsOverviewQuery, overviewPeriods, type OverviewPeriod } from "@/features/documents/api/deadlinesApi";
import { SearchIndexPanel } from "@/features/documents/components/SearchIndexPanel";
import styles from "./DocumentsOverviewPage.module.css";

/**
 * A short list as the only page of a grid.
 * @param items The rows.
 * @returns The page.
 */
function wholeList<T>(items: readonly T[]) {
    return { items, page: 1, pageSize: Math.max(items.length, 1), totalCount: items.length };
}

/**
 * How the documents of a manager's organizations move: what is in work and overdue now, how long the finished ones took,
 * which wait the longest and for whom.
 * @returns The page.
 */
export function DocumentsOverviewPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const days: OverviewPeriod = overviewPeriods.find((period) => String(period) === params.get("days")) ?? 30;
    const overview = useQuery(documentsOverviewQuery(days));

    return (
        <>
            <PageHeader
                title={t`Огляд документів`}
                subtitle={t`Де зупинилися документи, якими Ви керуєте, і скільки часу займає їхній маршрут.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Огляд` }]}
                actions={
                    <ButtonLink to="/documents/reassignment" variant="secondary" icon={UserCog}>
                        {t`Замінити учасника`}
                    </ButtonLink>
                }
            />
            {overview.isPending && (
                <div className={layout.stackLg}>
                    <SkeletonCards variant="stats" count={3} />
                    <SkeletonTable rows={5} columns={3} />
                </div>
            )}
            {overview.data && (
                <div className={layout.stackLg} aria-busy={overview.isPlaceholderData || undefined}>
                    <Figures overview={overview.data} />
                    <Card
                        title={t`Час від надсилання до завершення`}
                        subtitle={t`Документи, які пройшли маршрут за обраний період.`}
                        actions={
                            <div className={styles.period}>
                                <Segmented
                                    label={t`Період`}
                                    value={String(days)}
                                    onChange={(value) => setParams(new URLSearchParams({ days: value }), { replace: true })}
                                    options={[
                                        { value: "30", label: t`30 днів` },
                                        { value: "90", label: t`90 днів` },
                                        { value: "365", label: t`365 днів` },
                                    ]}
                                />
                            </div>
                        }
                    >
                        <Durations overview={overview.data} />
                    </Card>
                    <Card title={t`Чекають найдовше`} subtitle={t`До десяти документів, які найдовше стоять на своєму етапі.`}>
                        <LongestWaiting items={overview.data.longestWaiting} />
                    </Card>
                    <Card
                        title={t`Прострочені документи за людьми`}
                        subtitle={t`До десяти людей, на яких чекає найбільше прострочених документів.`}
                    >
                        <MostOverdue items={overview.data.mostOverdue} />
                    </Card>
                    <SearchIndexPanel />
                </div>
            )}
        </>
    );
}

/**
 * The figures of now and of the period.
 * @param props The overview.
 * @returns The cards.
 */
function Figures({ overview }: { readonly overview: DocumentsOverviewDto }) {
    const { t } = useLingui();
    const days = overview.days;
    return (
        <section className={layout.colsStats} aria-label={t`Показники`}>
            <StatCard
                label={t`Зараз на маршруті`}
                value={formatNumber(overview.inWork)}
                icon={Hourglass}
                to="/documents?scope=Accessible&status=InSigning"
            />
            <StatCard
                label={t`Прострочено зараз`}
                value={formatNumber(overview.overdue)}
                icon={TriangleAlert}
                to="/documents?scope=Accessible&overdue=true&sortBy=due"
                inverse={overview.overdue > 0}
            />
            <StatCard label={t`Завершено за ${days} днів`} value={formatNumber(overview.finished)} icon={FileCheck2} />
        </section>
    );
}

/**
 * The average and the median time of a route, as bars of one scale with their values in words.
 * @param props The overview.
 * @returns The list, or the empty state.
 */
function Durations({ overview }: { readonly overview: DocumentsOverviewDto }) {
    const { t } = useLingui();
    const { averageSeconds, medianSeconds } = overview;
    if (averageSeconds === null || medianSeconds === null) {
        return (
            <EmptyState
                icon={FileCheck2}
                title={t`За цей період документів не завершено`}
                text={t`Оберіть довший період або поверніться, коли документи пройдуть свій маршрут.`}
            />
        );
    }

    const longest = Math.max(averageSeconds, medianSeconds, 1);
    const rows = [
        { key: "median", label: t`Половина документів — не довше ніж`, seconds: medianSeconds },
        { key: "average", label: t`У середньому`, seconds: averageSeconds },
    ];
    return (
        <dl className={styles.durations}>
            {rows.map(({ key, label, seconds }) => (
                <div key={key} className={styles.duration}>
                    <dt>{label}</dt>
                    <dd>
                        <span className={layout.strong}>{formatDuration(seconds)}</span>
                        <Bar share={seconds / longest} />
                    </dd>
                </div>
            ))}
        </dl>
    );
}

/**
 * A bar beside a value that says the same, so assistive technology skips it.
 * @param props The props.
 * @param props.share The length, from 0 to 1.
 * @returns The bar.
 */
function Bar({ share }: { readonly share: number }) {
    return <span className={styles.bar} style={{ "--_share": share.toFixed(3) } as CSSProperties} aria-hidden="true" />;
}

/**
 * The documents that wait the longest, with whom they wait for.
 * @param props The documents.
 * @returns The table.
 */
function LongestWaiting({ items }: { readonly items: readonly WaitingDocumentDto[] }) {
    const { t } = useLingui();
    const columns: GridColumn<WaitingDocumentDto>[] = [
        {
            key: "title",
            title: t`Документ`,
            primary: true,
            render: (item) => (
                <GridPrimary to={`/documents/${item.id}`} secondary={t(numberLabel(item.registrationNumber))}>
                    {item.title}
                </GridPrimary>
            ),
        },
        {
            key: "people",
            title: t`На кого чекає`,
            render: (item) => (
                <ul className={styles.people}>
                    {item.waitingFor.map((person) => (
                        <li key={person.id}>
                            <PersonName name={person.fullName} photoId={person.photoId} />
                        </li>
                    ))}
                </ul>
            ),
        },
        { key: "since", title: t`Чекає з`, nowrap: true, render: (item) => formatDay(item.waitingSince) },
        {
            key: "due",
            title: t`Строк`,
            nowrap: true,
            render: (item) => (item.dueAt ? <DeadlineBadge dueAt={item.dueAt} /> : t`Без строку`),
        },
    ];
    return (
        <DataGrid
            columns={columns}
            result={wholeList(items)}
            rowKey={(item) => item.id}
            caption={t`Чекають найдовше`}
            paged={false}
            emptyIcon={CircleCheck}
            emptyTitle={t`Жоден документ не чекає`}
            emptyText={t`Тут з'являться документи, надіслані за маршрутом.`}
        />
    );
}

/**
 * The people with the most overdue documents.
 * @param props The people.
 * @returns The table.
 */
function MostOverdue({ items }: { readonly items: readonly OverduePersonDto[] }) {
    const { t } = useLingui();
    const most = Math.max(1, ...items.map((item) => item.count));
    const columns: GridColumn<OverduePersonDto>[] = [
        {
            key: "person",
            title: t`Працівник`,
            primary: true,
            render: ({ person, position }) => <PersonName name={person.fullName} photoId={person.photoId} meta={position ?? undefined} />,
        },
        {
            key: "count",
            title: t`Прострочено документів`,
            render: (item) => (
                <span className={styles.count}>
                    {formatNumber(item.count)}
                    <Bar share={item.count / most} />
                </span>
            ),
        },
        { key: "earliest", title: t`Найдавніший строк`, nowrap: true, render: (item) => formatDay(item.earliestDueAt) },
    ];
    return (
        <DataGrid
            columns={columns}
            result={wholeList(items)}
            rowKey={(item) => item.person.id}
            caption={t`Прострочені документи за людьми`}
            paged={false}
            emptyIcon={CircleCheck}
            emptyTitle={t`Прострочених документів немає`}
            emptyText={t`Усі встигають у строк.`}
        />
    );
}
