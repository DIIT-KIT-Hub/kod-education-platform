import { useLingui } from "@lingui/react/macro";
import { Mailbox } from "lucide-react";
import type { AppealReportRowDto, AppealReportSectionDto } from "@/shared/api/schema";
import { formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { EmptyState } from "@/shared/ui/EmptyState";
import styles from "./ReportTable.module.css";

/** A column of figures. */
interface FigureColumn {
    /** The figure of a row. */
    readonly key: Exclude<keyof AppealReportRowDto, "name">;
    /** The title. */
    readonly title: string;
}

/**
 * A breakdown of the report: a table of numbers, whose rows keep their figures side by side on a phone too.
 * @param props The section.
 * @returns The table, or what stands in its place when nothing came in the period.
 */
export function ReportTable({ section }: { readonly section: AppealReportSectionDto }) {
    const { t } = useLingui();
    if (section.rows.length === 0) {
        return <EmptyState icon={Mailbox} title={t`За цей період звернень не було`} />;
    }

    const columns: readonly FigureColumn[] = [
        { key: "received", title: t`Надійшло` },
        { key: "inTime", title: t`Вчасно` },
        { key: "late", title: t`Із запізненням` },
        { key: "pending", title: t`У роботі` },
        { key: "overdue", title: t`Прострочено` },
        { key: "notConsidered", title: t`Не розглядалися` },
    ];
    return (
        <table className={styles.table}>
            <caption className={layout.visuallyHidden}>{section.name}</caption>
            <thead>
                <tr>
                    <th scope="col">{section.name}</th>
                    {columns.map((column) => (
                        <th key={column.key} scope="col" className={styles.number}>
                            {column.title}
                        </th>
                    ))}
                </tr>
            </thead>
            <tbody>
                {section.rows.map((row) => (
                    <tr key={section.rows.indexOf(row)}>
                        <th scope="row">{row.name}</th>
                        {columns.map((column) => (
                            <td key={column.key} className={styles.number} data-label={column.title}>
                                {formatNumber(row[column.key])}
                            </td>
                        ))}
                    </tr>
                ))}
            </tbody>
        </table>
    );
}
