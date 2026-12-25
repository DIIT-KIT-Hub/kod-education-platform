import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowRight, CircleCheck, FilePen, FilePlus, FileSpreadsheet, ListChecks, Table, Upload } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { CounterpartyImportErrorDto, CounterpartyImportReportDto } from "@/shared/api/schema";
import { formatNumber } from "@/shared/i18n/format";
import { useReveal } from "@/shared/lib/reveal";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Pagination } from "@/shared/ui/Pagination";
import { Progress } from "@/shared/ui/Progress";
import { StatCard } from "@/shared/ui/StatCard";
import { toast } from "@/shared/ui/Toast";
import { counterpartiesApi, importTemplateUrl, refreshCounterparties } from "@/features/counterparties/api/counterpartiesApi";
import { DownloadButton } from "@/features/counterparties/components/DownloadButton";

/** The largest import file (matches FileRules.MaxImportSize). */
const maxImportBytes = 5 * 1024 * 1024;

/** How many errors a page of the report has. */
const errorPageSize = 20;

/** The columns of the file; the server reads them by these names whatever the language of the interface. */
const importColumns = "Вид, Назва, Коротка назва, Код, Адреса, Контактна особа, Посада, E-mail, Телефон";

/** The words of the first column. */
const importKinds = "Юридична особа, ФОП, Фізична особа";

/**
 * Imports counterparties from a workbook: a check first, then the import of a file without errors.
 * @returns The page.
 */
export function CounterpartiesImportPage() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [file, setFile] = useState<File | null>(null);
    const [report, setReport] = useState<CounterpartyImportReportDto | null>(null);
    const [busy, setBusy] = useState(false);
    const [params, setParams] = useViewParams();
    const result = useReveal(report);
    // The next step after a check without errors is the import, so the check gives up the main button.
    const ready = report !== null && !report.applied && report.errors.length === 0;

    /**
     * Checks the file (dry run) or imports it; a toast says how it ended.
     * @param dryRun Whether only to check.
     */
    async function run(dryRun: boolean): Promise<void> {
        if (!file) {
            return;
        }

        setBusy(true);
        try {
            const answer = await counterpartiesApi.importFile(file, dryRun);
            setReport(answer);
            // The errors of another file start from their first page.
            if (params.has("errors")) {
                const next = new URLSearchParams(params);
                next.delete("errors");
                setParams(next, { replace: true });
            }

            const errors = answer.errors.length;
            if (errors > 0) {
                toast(dryRun ? t`Перевірку завершено. Знайдено помилок: ${errors}.` : t`Імпорт не виконано. Знайдено помилок: ${errors}.`, {
                    tone: "warning",
                });
            } else if (dryRun) {
                toast(t`Перевірку завершено: помилок не знайдено.`);
            } else {
                await refreshCounterparties(queryClient);
                toast(t`Імпорт завершено. Створено: ${answer.toCreate}, оновлено: ${answer.toUpdate}.`);
            }
        } catch (failure) {
            setReport(null);
            toast(describeError(failure, t`Не вдалося обробити файл. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <>
            <PageHeader
                title={t`Імпорт контрагентів`}
                subtitle={t`Додавання й оновлення багатьох контрагентів з одного файлу XLSX.`}
                breadcrumbs={[{ text: t`Контрагенти`, to: "/counterparties" }, { text: t`Імпорт` }]}
            />

            <div className={layout.split}>
                <div className={layout.stackLg}>
                    <Card title={t`1. Оберіть файл`} subtitle={t`Рядки з однаковим кодом — це кілька контактних осіб одного контрагента.`}>
                        <FileDrop
                            icon={FileSpreadsheet}
                            accept=".xlsx"
                            disabled={busy}
                            title={file?.name ?? t`Перетягніть файл XLSX`}
                            hint={t`До 5 МБ, до 5 000 рядків. Наявних контрагентів буде оновлено за кодом; порожня клітинка нічого не змінює.`}
                            onFiles={(files) => {
                                const chosen = files[0] ?? null;
                                setReport(null);
                                if (chosen && chosen.size > maxImportBytes) {
                                    setFile(null);
                                    toast(t`Файл імпорту не може бути більшим за 5 МБ.`, { tone: "warning" });
                                    return;
                                }

                                setFile(chosen);
                            }}
                        />
                        <div className={layout.cluster}>
                            <Button
                                variant={ready ? "secondary" : "primary"}
                                icon={ListChecks}
                                disabled={!file}
                                busy={busy}
                                onClick={() => void run(true)}
                            >
                                {t({ message: "Перевірити", context: "import" })}
                            </Button>
                        </div>
                    </Card>

                    {busy && <Progress />}
                    {report && (
                        <div ref={result}>
                            <ImportReport report={report} busy={busy} onImport={() => void run(false)} />
                        </div>
                    )}
                </div>

                <Card title={t`Шаблон`}>
                    <p className={[layout.textSm, layout.muted].join(" ")}>{t`Стовпці: ${importColumns}.`}</p>
                    <p className={[layout.textSm, layout.muted].join(" ")}>{t`Обов'язкові — вид і назва. Вид: ${importKinds}.`}</p>
                    <div className={layout.cluster}>
                        <DownloadButton url={importTemplateUrl()} fileName="counterparties-import-template.xlsx">
                            {t`Завантажити шаблон`}
                        </DownloadButton>
                    </div>
                </Card>
            </div>
        </>
    );
}

/**
 * Props of {@link ImportReport}.
 */
interface ImportReportProps {
    /** The report. */
    readonly report: CounterpartyImportReportDto;
    /** Whether a check or an import is under way. */
    readonly busy: boolean;
    /** Imports the checked file. */
    readonly onImport: () => void;
}

/**
 * The result of a check or an import: the counts, the errors by row, and the next step.
 * @param props The props.
 * @returns The card.
 */
function ImportReport({ report, busy, onImport }: ImportReportProps) {
    const { t } = useLingui();
    const [params] = useViewParams();
    const page = Math.max(1, Math.trunc(Number(params.get("errors"))) || 1);
    const errors = report.errors.slice((page - 1) * errorPageSize, page * errorPageSize);

    const columns: GridColumn<CounterpartyImportErrorDto>[] = [
        { key: "row", title: t`Рядок`, numeric: true, render: (item) => item.row },
        { key: "name", title: t`Назва`, primary: true, render: (item) => item.name ?? "—" },
        { key: "message", title: t`Помилка`, render: (item) => item.message },
    ];

    return (
        <Card title={report.applied ? t`2. Імпорт виконано` : t`2. Результат перевірки`}>
            <div className={[layout.colsStats, layout.stagger].join(" ")}>
                <StatCard label={t`Рядків у файлі`} value={formatNumber(report.totalRows)} icon={Table} />
                <StatCard
                    label={report.applied ? t`Створено` : t`Буде створено`}
                    value={formatNumber(report.toCreate)}
                    icon={FilePlus}
                    inverse={report.applied}
                />
                <StatCard label={report.applied ? t`Оновлено` : t`Буде оновлено`} value={formatNumber(report.toUpdate)} icon={FilePen} />
            </div>

            {report.errors.length > 0 && (
                <>
                    <Alert tone="danger" title={t`Знайдено помилок: ${report.errors.length}`}>
                        {t`Виправте файл і перевірте його ще раз — імпорт можливий лише без помилок.`}
                    </Alert>
                    <DataGrid
                        columns={columns}
                        result={{ items: errors, page, pageSize: errorPageSize, totalCount: report.errors.length }}
                        paged={false}
                        rowKey={(item) => `${item.row}:${item.message}`}
                        caption={t`Помилки імпорту`}
                        emptyIcon={CircleCheck}
                        emptyTitle={t`Помилок не знайдено`}
                    />
                    <Pagination
                        page={page}
                        pageSize={errorPageSize}
                        totalCount={report.errors.length}
                        pageParam="errors"
                        pageSizes={null}
                    />
                </>
            )}
            {report.errors.length === 0 && !report.applied && (
                <>
                    <Alert tone="outline" icon={CircleCheck}>
                        {t`Помилок не знайдено.`}
                    </Alert>
                    <div className={layout.cluster}>
                        <Button icon={Upload} busy={busy} onClick={onImport}>
                            {t`Імпортувати`}
                        </Button>
                    </div>
                </>
            )}
            {report.applied && (
                <div className={layout.cluster}>
                    <ButtonLink to="/counterparties" variant="secondary" iconEnd={ArrowRight}>
                        {t`До контрагентів`}
                    </ButtonLink>
                </div>
            )}
        </Card>
    );
}
