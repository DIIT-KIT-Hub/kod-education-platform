import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CalendarClock, CircleCheck, CircleX, ClipboardPen, EyeOff, Hourglass, TriangleAlert } from "lucide-react";
import type { ControlBoardDto, ControlBoardPersonDto, ControlBoardUnitDto } from "@/shared/api/schema";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { formatNumber } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { Segmented } from "@/shared/ui/Segmented";
import { SkeletonCards, SkeletonTable } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import { controlBoardQuery, controlPeriods, exportResolutions, type ControlPeriod } from "@/features/documents/api/resolutionsApi";
import { ControlRemovals } from "@/features/documents/components/ControlRemovals";
import styles from "./DocumentsOverviewPage.module.css";

/** The list the figures lead to. */
const list = "/documents/resolutions?scope=Controlled";

/**
 * The figures a unit and a person have alike.
 */
type Figures = Pick<ControlBoardUnitDto, "active" | "overdue" | "inTime" | "late" | "notExecuted">;

/** The view parameter of the page of the units; the resolutions taken off control keep the plain one. */
const unitsPage = "units";

/** The view parameter of the page of the people. */
const peoplePage = "people";

/**
 * How the resolutions under control are carried out: what is open and overdue now, what was done in time and late over a
 * period, by unit and by person.
 * @returns The page.
 */
export function ControlBoardPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const days: ControlPeriod = controlPeriods.find((period) => String(period) === params.get("days")) ?? 30;
    const board = useQuery(controlBoardQuery(days));

    /**
     * Shows another period from the first page of every list, in the order chosen for it.
     * @param value The number of days.
     */
    function choosePeriod(value: string): void {
        const next = new URLSearchParams(params);
        next.set("days", value);
        ["page", unitsPage, peoplePage].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    return (
        <>
            <PageHeader
                title={t`Контроль виконання`}
                subtitle={t`Як виконують доручення, узяті на контроль.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Контроль виконання` }]}
                actions={<ExportButton run={(format) => exportResolutions({ scope: "Controlled" }, format)} />}
            />
            {board.isPending && (
                <div className={layout.stackLg}>
                    <SkeletonCards variant="stats" count={4} />
                    <SkeletonTable rows={5} columns={5} />
                </div>
            )}
            {board.data && (
                <div className={layout.stackLg} aria-busy={board.isPlaceholderData || undefined}>
                    <Now board={board.data} />
                    <Card
                        title={t`Виконано за період`}
                        subtitle={t`Своєчасність рахують за днем звіту, який прийняв автор доручення.`}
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
                        <div className={layout.colsStats}>
                            <StatCard label={t`Виконано вчасно`} value={formatNumber(board.data.inTime)} icon={CircleCheck} />
                            <StatCard label={t`Виконано із запізненням`} value={formatNumber(board.data.late)} icon={TriangleAlert} />
                            <StatCard label={t`Не виконано в строк`} value={formatNumber(board.data.notExecuted)} icon={CircleX} />
                            <StatCard label={t`Знято з контролю`} value={formatNumber(board.data.takenOff)} icon={EyeOff} />
                        </div>
                    </Card>
                    <Card title={t`За підрозділами`} subtitle={t`Підрозділ визначено за основною посадою відповідальної людини.`}>
                        <Units items={board.data.units} />
                    </Card>
                    <Card
                        title={t`За людьми`}
                        subtitle={t`До ста відповідальних людей, спершу ті, хто має найбільше прострочених доручень.`}
                    >
                        <People items={board.data.people} />
                    </Card>
                    <ControlRemovals days={days} />
                </div>
            )}
        </>
    );
}

/**
 * The figures of now; each leads to its list.
 * @param props The board.
 * @returns The cards.
 */
function Now({ board }: { readonly board: ControlBoardDto }) {
    const { t } = useLingui();
    return (
        <section className={layout.colsStats} aria-label={t`Показники`}>
            <StatCard label={t`Виконуються зараз`} value={formatNumber(board.active)} icon={Hourglass} to={list} />
            <StatCard
                label={t`Прострочено зараз`}
                value={formatNumber(board.overdue)}
                icon={TriangleAlert}
                to={`${list}&state=Overdue`}
                inverse={board.overdue > 0}
            />
            <StatCard label={t`Строк невдовзі`} value={formatNumber(board.dueSoon)} icon={CalendarClock} to={`${list}&state=Soon`} />
            <StatCard label={t`Звіт на розгляді`} value={formatNumber(board.reported)} icon={ClipboardPen} to={`${list}&state=Reported`} />
        </section>
    );
}

/**
 * The columns with the figures of a unit or a person.
 * @returns The columns.
 */
function useFigureColumns<T extends Figures>(): ListColumn<T>[] {
    const { t } = useLingui();
    return [
        { key: "active", title: t`Виконуються`, sortValue: (item) => item.active, end: true, render: (item) => formatNumber(item.active) },
        {
            key: "overdue",
            title: t`Прострочено`,
            sortValue: (item) => item.overdue,
            end: true,
            render: (item) => <span className={item.overdue > 0 ? layout.strong : undefined}>{formatNumber(item.overdue)}</span>,
        },
        { key: "inTime", title: t`Вчасно`, sortValue: (item) => item.inTime, end: true, render: (item) => formatNumber(item.inTime) },
        { key: "late", title: t`Із запізненням`, sortValue: (item) => item.late, end: true, render: (item) => formatNumber(item.late) },
        {
            key: "notExecuted",
            title: t`Не виконано`,
            sortValue: (item) => item.notExecuted,
            end: true,
            render: (item) => formatNumber(item.notExecuted),
        },
    ];
}

/**
 * The units of the responsible people.
 * @param props The units.
 * @returns The table.
 */
function Units({ items }: { readonly items: readonly ControlBoardUnitDto[] }) {
    const { t } = useLingui();
    const figures = useFigureColumns<ControlBoardUnitDto>();
    return (
        <DataGrid
            columns={[
                { key: "unit", title: t`Підрозділ`, sortValue: (item) => item.name, primary: true, render: (item) => item.name },
                ...figures,
            ]}
            rows={items}
            rowKey={(item) => item.unitId ?? "none"}
            caption={t`Доручення за підрозділами`}
            pageParam={unitsPage}
            emptyIcon={CircleCheck}
            emptyTitle={t`Доручень на контролі немає`}
            emptyText={t`Візьміть доручення на контроль, коли даєте його, або пізніше на сторінці документа.`}
        />
    );
}

/**
 * The responsible people.
 * @param props The people.
 * @returns The table.
 */
function People({ items }: { readonly items: readonly ControlBoardPersonDto[] }) {
    const { t } = useLingui();
    const figures = useFigureColumns<ControlBoardPersonDto>();
    return (
        <DataGrid
            columns={[
                {
                    key: "person",
                    title: t`Працівник`,
                    sortValue: ({ person }) => person.fullName,
                    primary: true,
                    render: ({ person, position }) => (
                        <PersonName name={person.fullName} photoId={person.photoId} meta={position ?? undefined} />
                    ),
                },
                ...figures,
            ]}
            rows={items}
            rowKey={(item) => item.person.id}
            caption={t`Доручення за людьми`}
            pageParam={peoplePage}
            emptyIcon={CircleCheck}
            emptyTitle={t`Доручень на контролі немає`}
            emptyText={t`Тут з'являться люди, відповідальні за доручення на контролі.`}
        />
    );
}
