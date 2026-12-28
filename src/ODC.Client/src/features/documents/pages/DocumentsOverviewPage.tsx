import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, FileCheck2, Hourglass, TriangleAlert, UserCog } from "lucide-react";
import type { CSSProperties } from "react";
import type { DocumentsOverviewDto, OverduePersonDto, WaitingDocumentDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { formatDay, formatDuration, formatNumber } from "@/shared/i18n/format";
import { momentOf } from "@/shared/lib/sorting";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type ListColumn } from "@/shared/ui/DataGrid";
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

/** The view parameter of the page of the documents that wait the longest. */
const waitingPage = "waiting";

/** The view parameter of the page of the people with overdue documents. */
const overduePage = "overdue";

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

    /**
     * Shows another period; the order and the pages of the lists, which tell of now, stay.
     * @param value The number of days.
     */
    function choosePeriod(value: string): void {
        const next = new URLSearchParams(params);
        next.set("days", value);
        setParams(next, { replace: true });
    }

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
                                    onChange={choosePeriod}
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

    // Never less than a minute, so lengths the text does not tell apart draw no full bars.
    const longest = Math.max(averageSeconds, medianSeconds, 60);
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
    const columns: ListColumn<WaitingDocumentDto>[] = [
        {
            key: "title",
            title: t`Документ`,
            sortValue: (item) => item.title,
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
            sortValue: (item) => item.waitingFor.map((person) => person.fullName).join(", "),
            width: 28,
            render: ({ waitingFor }) => {
                const [first, ...others] = waitingFor;
                return first && others.length === 0 ? (
                    <PersonName name={first.fullName} photoId={first.photoId} />
                ) : (
                    waitingFor.map((person) => person.fullName).join(", ")
                );
            },
        },
        {
            key: "since",
            title: t`Чекає з`,
            sortValue: (item) => momentOf(item.waitingSince),
            render: (item) => formatDay(item.waitingSince),
        },
        {
            key: "due",
            title: t`Строк`,
            sortValue: (item) => momentOf(item.dueAt),
            render: (item) => (item.dueAt ? <DeadlineBadge dueAt={item.dueAt} /> : t`Без строку`),
        },
    ];
    return (
        <DataGrid
            columns={columns}
            rows={items}
            rowKey={(item) => item.id}
            caption={t`Чекають найдовше`}
            pageParam={waitingPage}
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
    const columns: ListColumn<OverduePersonDto>[] = [
        {
            key: "person",
            title: t`Працівник`,
            sortValue: ({ person }) => person.fullName,
            primary: true,
            render: ({ person, position }) => <PersonName name={person.fullName} photoId={person.photoId} meta={position ?? undefined} />,
        },
        {
            key: "count",
            title: t`Прострочено документів`,
            sortValue: (item) => item.count,
            render: (item) => (
                <span className={styles.count}>
                    {formatNumber(item.count)}
                    <Bar share={item.count / most} />
                </span>
            ),
        },
        {
            key: "earliest",
            title: t`Найдавніший строк`,
            sortValue: (item) => momentOf(item.earliestDueAt),
            render: (item) => formatDay(item.earliestDueAt),
        },
    ];
    return (
        <DataGrid
            columns={columns}
            rows={items}
            rowKey={(item) => item.person.id}
            caption={t`Прострочені документи за людьми`}
            pageParam={overduePage}
            emptyIcon={CircleCheck}
            emptyTitle={t`Прострочених документів немає`}
            emptyText={t`Усі встигають у строк.`}
        />
    );
}
