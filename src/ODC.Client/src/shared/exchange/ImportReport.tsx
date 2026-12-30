import { useLingui } from "@lingui/react/macro";
import { CircleAlert, CircleCheck, Equal, FilePen, FilePlus } from "lucide-react";
import type { ImportOutcome, ImportProblem } from "@/shared/api/schema";
import { formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { StatCard } from "@/shared/ui/StatCard";

/** The view parameter of the page of the problems. */
const problemsPage = "errors";

/**
 * Props of {@link ImportReport}.
 */
export interface ImportReportProps {
    /** What the import did, or would do. */
    readonly report: ImportOutcome;
}

/**
 * The report of an import: how many records are new, changed and the same, and what must be corrected, row by row.
 * @param props The props.
 * @returns The figures and the problems.
 */
export function ImportReport({ report }: ImportReportProps) {
    const { t } = useLingui();
    const problems = report.problems.map((problem, index) => ({ ...problem, key: `${index}` }));
    const columns: ListColumn<ImportProblem & { readonly key: string }>[] = [
        {
            key: "row",
            title: t`Рядок`,
            sortValue: (item) => item.row,
            primary: true,
            numeric: true,
            render: (item) => item.row ?? t({ message: "Увесь файл", context: "import" }),
        },
        {
            key: "subject",
            title: t({ message: "Запис", context: "import" }),
            sortValue: (item) => item.subject,
            render: (item) => item.subject ?? "—",
        },
        { key: "message", title: t`Що виправити`, sortValue: (item) => item.message, width: 40, render: (item) => item.message },
    ];

    return (
        <div className={layout.stack}>
            <div className={layout.colsStats}>
                <StatCard label={t({ message: "Нові", context: "import" })} value={formatNumber(report.created)} icon={FilePlus} />
                <StatCard label={t({ message: "Змінені", context: "import" })} value={formatNumber(report.updated)} icon={FilePen} />
                <StatCard label={t({ message: "Без змін", context: "import" })} value={formatNumber(report.unchanged)} icon={Equal} />
                <StatCard
                    label={t({ message: "Помилки", context: "import" })}
                    value={formatNumber(problems.length)}
                    icon={CircleAlert}
                    inverse={problems.length > 0}
                />
            </div>
            {problems.length > 0 && (
                <DataGrid
                    columns={columns}
                    rows={problems}
                    pageParam={problemsPage}
                    rowKey={(item) => item.key}
                    caption={t`Помилки імпорту`}
                    emptyIcon={CircleCheck}
                    emptyTitle={t`Помилок не знайдено`}
                />
            )}
        </div>
    );
}
