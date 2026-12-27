import { useLingui } from "@lingui/react/macro";
import { Mailbox } from "lucide-react";
import type { AppealReportRowDto, AppealReportSectionDto } from "@/shared/api/schema";
import { formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";

/** A column of figures. */
interface FigureColumn {
    /** The figure of a row. */
    readonly key: Exclude<keyof AppealReportRowDto, "name">;
    /** The title. */
    readonly title: string;
}

/**
 * The view parameter of a breakdown's page: the breakdowns stand on one page, and each is paged and sorted on its own.
 * @param section The section.
 * @returns The name of the parameter.
 */
export function reportPageParam(section: AppealReportSectionDto): string {
    return `report${section.dimension}`;
}

/**
 * A breakdown of the report: a table of numbers, the most numerous rows first until a heading is pressed. The figures of
 * all the rows together stand in the cards above the breakdowns, so the table has no row of totals.
 * @param props The section.
 * @returns The table, or what stands in its place when nothing came in the period.
 */
export function ReportTable({ section }: { readonly section: AppealReportSectionDto }) {
    const { t } = useLingui();
    const figures: readonly FigureColumn[] = [
        { key: "received", title: t`Надійшло` },
        { key: "inTime", title: t`Вчасно` },
        { key: "late", title: t`Із запізненням` },
        { key: "pending", title: t`У роботі` },
        { key: "overdue", title: t`Прострочено` },
        { key: "notConsidered", title: t`Не розглядалися` },
    ];
    const columns: ListColumn<AppealReportRowDto>[] = [
        {
            key: "name",
            title: section.name,
            primary: true,
            sortValue: (row) => row.name,
            render: (row) => <span className={layout.strong}>{row.name}</span>,
        },
        ...figures.map(({ key, title }): ListColumn<AppealReportRowDto> => ({
            key,
            title,
            end: true,
            sortValue: (row) => row[key],
            render: (row) => formatNumber(row[key]),
        })),
    ];
    return (
        <DataGrid
            columns={columns}
            rows={section.rows}
            // Two units may have the same name, so a row is known by its place in the report.
            rowKey={(row) => String(section.rows.indexOf(row))}
            caption={section.name}
            emptyIcon={Mailbox}
            emptyTitle={t`За цей період звернень не було`}
            pageParam={reportPageParam(section)}
        />
    );
}
