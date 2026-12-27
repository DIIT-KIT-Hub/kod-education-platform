import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, CircleSlash, ClockAlert, Download, Hourglass, Mailbox, Repeat, TriangleAlert, Users } from "lucide-react";
import { useId, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { AppealReportDto, AppealReportSectionDto, RegisterFormat } from "@/shared/api/schema";
import { formatNumber, kyivDay } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DatePicker } from "@/shared/ui/DatePicker";
import { FilterRange } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import { toast } from "@/shared/ui/Toast";
import { appealReportQuery, exportAppealReport } from "@/features/appeals/api/appealsApi";
import styles from "@/features/appeals/components/appeals.module.css";
import { reportPageParam, ReportTable } from "@/features/appeals/components/ReportTable";
import { isReportPeriod } from "@/features/appeals/lib/appeals";

/** The formats, in the order of the buttons. */
const formats: readonly RegisterFormat[] = ["Xlsx", "Csv"];

/**
 * How many appeals came in a period and how they were answered: the figures, the breakdowns and their export.
 * @returns The page.
 */
export function AppealReportPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const today = kyivDay(new Date());
    const from = params.get("from") ?? `${today.slice(0, 4)}-01-01`;
    const to = params.get("to") ?? today;
    const isPeriod = isReportPeriod(from, to);
    const problem = useId();
    const marks = isPeriod ? {} : { "aria-invalid": true, "aria-describedby": problem };
    const report = useQuery({ ...appealReportQuery(from, to), enabled: isPeriod });

    /**
     * Changes a day of the period and returns every breakdown to its first page.
     * @param key The parameter.
     * @param value The day.
     */
    function change(key: "from" | "to", value: string): void {
        const next = new URLSearchParams(params);
        next.set(key, value);
        report.data?.sections.forEach((section) => next.delete(reportPageParam(section)));
        setParams(next, { replace: true });
    }

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Звіт про звернення громадян`}
                subtitle={t`Звернення, зареєстровані за період. Форму державної статистичної звітності цей звіт не замінює.`}
                breadcrumbs={[{ text: t`Звернення громадян`, to: "/appeals" }, { text: t`Звіт` }]}
                actions={isPeriod && <ReportExport from={from} to={to} />}
            />
            <div className={layout.stackLg}>
                <div className={layout.stackSm}>
                    <FilterRange label={t`Період звіту`}>
                        <DatePicker {...marks} aria-label={t`Перший день`} value={from} onChange={(value) => change("from", value)} />
                        <DatePicker {...marks} aria-label={t`Останній день`} value={to} onChange={(value) => change("to", value)} />
                    </FilterRange>
                    {!isPeriod && (
                        <div id={problem}>
                            <Alert tone="danger">{t`Оберіть період до п'яти років. Останній день не може бути раніше першого.`}</Alert>
                        </div>
                    )}
                </div>
                {isPeriod && report.isPending && <SkeletonTable columns={6} />}
                {isPeriod && report.data && (
                    <div className={layout.stackLg} aria-busy={report.isPlaceholderData || undefined}>
                        <Figures report={report.data} />
                        {report.data.sections.map((section) => (
                            <Section key={section.dimension} section={section} />
                        ))}
                    </div>
                )}
            </div>
        </>
    );
}

/**
 * The figures of the whole period.
 * @param props The report.
 * @returns The cards.
 */
function Figures({ report }: { readonly report: AppealReportDto }) {
    const { t } = useLingui();
    const { total } = report;
    return (
        <section className={[layout.colsStats, styles.figures].join(" ")} aria-label={t`Показники`}>
            <StatCard label={t`Надійшло`} value={formatNumber(total.received)} icon={Mailbox} />
            <StatCard label={t`Відповіли вчасно`} value={formatNumber(total.inTime)} icon={CircleCheck} />
            <StatCard label={t`Відповіли із запізненням`} value={formatNumber(total.late)} icon={ClockAlert} />
            <StatCard label={t`У роботі, строк не минув`} value={formatNumber(total.pending)} icon={Hourglass} />
            <StatCard label={t`Прострочено`} value={formatNumber(total.overdue)} icon={TriangleAlert} inverse={total.overdue > 0} />
            <StatCard label={t`Не розглядалися`} value={formatNumber(total.notConsidered)} icon={CircleSlash} />
            <StatCard label={t`Колективні`} value={formatNumber(report.collective)} icon={Users} />
            <StatCard label={t`Повторні`} value={formatNumber(report.repeated)} icon={Repeat} />
        </section>
    );
}

/**
 * A breakdown of the period, e.g. by the kind.
 * @param props The section.
 * @returns The card.
 */
function Section({ section }: { readonly section: AppealReportSectionDto }) {
    return (
        <Card title={section.name}>
            <ReportTable section={section} />
        </Card>
    );
}

/**
 * The export of the report: a button for each format, busy until the file is saved.
 * @param props The period.
 * @returns The buttons.
 */
function ReportExport({ from, to }: { readonly from: string; readonly to: string }) {
    const { t } = useLingui();
    const [running, setRunning] = useState<RegisterFormat | null>(null);

    /**
     * Exports the report and says how it ended.
     * @param format The format.
     */
    async function run(format: RegisterFormat): Promise<void> {
        setRunning(format);
        try {
            const fileName = await exportAppealReport(from, to, format);
            toast(t`Експорт завершено: файл ${fileName} завантажено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося експортувати звіт. Спробуйте ще раз.`), { tone: "error" });
        }

        setRunning(null);
    }

    return (
        <>
            {formats.map((format) => {
                const name = format.toUpperCase();
                return (
                    <Button
                        key={format}
                        variant="secondary"
                        size="sm"
                        icon={Download}
                        busy={running === format}
                        disabled={running !== null}
                        onClick={() => void run(format)}
                    >
                        {t`Експорт ${name}`}
                    </Button>
                );
            })}
        </>
    );
}
