import { useLingui } from "@lingui/react/macro";
import { ArrowDown, ArrowUp, ArrowUpDown, type LucideIcon } from "lucide-react";
import { useEffect, useEffectEvent, useRef, type ReactNode } from "react";
import { Link } from "react-router";
import layout from "@/shared/styles/layout.module.css";
import styles from "./DataGrid.module.css";
import { EmptyState } from "./EmptyState";
import { Icon } from "./Icon";
import { Pagination } from "./Pagination";
import { Select } from "./Select";
import { useTableFit } from "@/shared/lib/tableFit";
import { useViewParams } from "@/shared/lib/viewParams";

/**
 * A column of {@link DataGrid}.
 */
export interface GridColumn<T> {
    /** A unique key. */
    readonly key: string;
    /** The header, also the label of the cell on phones. */
    readonly title: string;
    /** Renders the cell. */
    readonly render: (item: T) => ReactNode;
    /** The `sortBy` value of the API; the header then sorts the list. */
    readonly sortKey?: string;
    /** The main column: shown as the card title on phones. */
    readonly primary?: boolean;
    /** The actions column: right-aligned, as narrow as possible. */
    readonly actions?: boolean;
    /** Numbers: tabular figures, no wrapping. */
    readonly numeric?: boolean;
    /** Quantities (sizes, counts): right-aligned with the header, so their digits line up. */
    readonly end?: boolean;
    /** Keeps the cell on one line. */
    readonly nowrap?: boolean;
}

/**
 * A page of rows.
 */
export interface GridPage<T> {
    readonly items: readonly T[];
    readonly page: number;
    readonly pageSize: number;
    readonly totalCount: number;
}

/**
 * Props of {@link DataGrid}.
 */
export interface DataGridProps<T> {
    /** The columns. */
    readonly columns: readonly GridColumn<T>[];
    /** The page of rows. */
    readonly result: GridPage<T>;
    /** The row key. */
    readonly rowKey: (item: T) => string;
    /** The table caption (read by assistive technology). */
    readonly caption: string;
    /** The icon of the empty state. */
    readonly emptyIcon: LucideIcon;
    /** The title of the empty state. */
    readonly emptyTitle: string;
    /** The text of the empty state. */
    readonly emptyText?: string;
    /** What to do about an empty list: a button that creates the first item or resets the filters. */
    readonly emptyAction?: ReactNode;
    /** Shows the pagination (off for short lists loaded at once). */
    readonly paged?: boolean;
    /**
     * The view parameter of the page (another one when a page has two lists).
     */
    readonly pageParam?: string;
}

/**
 * A table of server-side paged rows; where the table does not fit its room (a phone, or many columns beside the open
 * menu) every row becomes a card. Sorting and paging live in the view state of
 * the page (`sortBy`, `descending`, `page`, `pageSize`; `useViewParams`), so reloads and the back button keep the view.
 * @param props The props.
 * @returns The grid.
 */
export function DataGrid<T>({
    columns,
    result,
    rowKey,
    caption,
    emptyIcon,
    emptyTitle,
    emptyText,
    emptyAction,
    paged = true,
    pageParam = "page",
}: DataGridProps<T>) {
    const { t } = useLingui();
    const [params, setParams, link] = useViewParams();
    const room = useRef<HTMLDivElement>(null);
    const frame = useRef<HTMLDivElement>(null);
    useTableFit(room, frame);
    const sortBy = params.get("sortBy");
    const descending = params.get("descending") === "true";

    /**
     * The link that sorts by a column: ascending first, then descending.
     * @param key The sort key.
     * @returns The link target.
     */
    function sortLink(key: string) {
        const next = new URLSearchParams(params);
        next.set("sortBy", key);
        next.set("descending", String(sortBy === key && !descending));
        next.delete(pageParam);
        return link(next);
    }

    const sortable = columns.filter((column) => column.sortKey !== undefined);

    /**
     * Sorts by the choice of the phone layout, whose rows are cards without headers.
     * @param choice The sort key and the direction (`created:desc`).
     */
    function chooseSort(choice: string) {
        const [key = "", direction] = choice.split(":");
        const next = new URLSearchParams(params);
        next.set("sortBy", key);
        next.set("descending", String(direction === "desc"));
        next.delete(pageParam);
        setParams(next);
    }

    // The page is gone (its last row was deleted, a bookmark is old): the list goes to its last one instead of saying that
    // there is nothing.
    const lastPage = Math.max(1, Math.ceil(result.totalCount / result.pageSize));
    const nearest = paged && result.items.length === 0 && result.totalCount > 0 && result.page > lastPage ? lastPage : null;
    const goToPage = useEffectEvent((page: number) => {
        // Already asked for: the rows are on their way.
        if (params.get(pageParam) !== String(page)) {
            const next = new URLSearchParams(params);
            next.set(pageParam, String(page));
            setParams(next, { replace: true });
        }
    });
    useEffect(() => {
        if (nearest !== null) {
            goToPage(nearest);
        }
    }, [nearest]);

    if (result.items.length === 0) {
        return (
            <div className={styles.grid}>
                <EmptyState icon={emptyIcon} title={emptyTitle} text={emptyText}>
                    {emptyAction}
                </EmptyState>
            </div>
        );
    }

    return (
        <div ref={room} className={styles.room}>
            {sortable.length > 0 && result.totalCount > 1 && (
                <div className={styles.sort}>
                    <Select
                        compact
                        aria-label={t`Сортувати`}
                        placeholder={t`Сортувати`}
                        value={sortBy ? `${sortBy}:${descending ? "desc" : "asc"}` : ""}
                        onChange={chooseSort}
                        options={sortable.flatMap((column) => [
                            { value: `${column.sortKey}:asc`, label: `${column.title} ↑` },
                            { value: `${column.sortKey}:desc`, label: `${column.title} ↓` },
                        ])}
                    />
                </div>
            )}
            <div ref={frame} className={styles.grid}>
                <table className={styles.table}>
                    <caption className={layout.visuallyHidden}>{caption}</caption>
                    <thead>
                        <tr>
                            {columns.map((column) => {
                                const sorted = column.sortKey !== undefined && column.sortKey === sortBy;
                                return (
                                    <th
                                        key={column.key}
                                        scope="col"
                                        className={column.actions ? styles.actions : column.end ? styles.end : undefined}
                                        aria-sort={sorted ? (descending ? "descending" : "ascending") : undefined}
                                    >
                                        {column.actions ? (
                                            <span className={layout.visuallyHidden}>{column.title}</span>
                                        ) : column.sortKey ? (
                                            <Link {...sortLink(column.sortKey)} preventScrollReset title={t`Сортувати`}>
                                                {column.title}
                                                <Icon icon={sorted ? (descending ? ArrowDown : ArrowUp) : ArrowUpDown} size="sm" />
                                            </Link>
                                        ) : (
                                            column.title
                                        )}
                                    </th>
                                );
                            })}
                        </tr>
                    </thead>
                    <tbody>
                        {result.items.map((item) => (
                            <tr key={rowKey(item)}>
                                {columns.map((column) => (
                                    <td
                                        key={column.key}
                                        data-label={column.title}
                                        data-primary={column.primary || undefined}
                                        className={cellClass(column)}
                                    >
                                        {column.render(item)}
                                    </td>
                                ))}
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>
            {paged && <Pagination page={result.page} pageSize={result.pageSize} totalCount={result.totalCount} pageParam={pageParam} />}
        </div>
    );
}

/**
 * The classes of a cell by its column. A function of its own: the React Compiler gives up on a whole component that
 * holds `(a || b) && c`, and the grid is drawn on every list page.
 * @param column The column.
 * @returns The class names, or nothing.
 */
function cellClass(column: Pick<GridColumn<never>, "actions" | "numeric" | "end" | "nowrap">): string | undefined {
    const classes = [
        column.actions ? styles.actions : undefined,
        column.numeric || column.end ? styles.numeric : undefined,
        column.end ? styles.end : undefined,
        column.nowrap ? styles.nowrap : undefined,
    ].filter(Boolean);
    return classes.length > 0 ? classes.join(" ") : undefined;
}

/**
 * Props of {@link GridPrimary}.
 */
export interface GridPrimaryProps {
    /** The application route of the item. */
    readonly to: string;
    /** The main text. */
    readonly children: ReactNode;
    /** A muted line under it. */
    readonly secondary?: ReactNode;
}

/**
 * The content of a primary cell: a link to the item and a muted line.
 * @param props The props.
 * @returns The cell content.
 */
export function GridPrimary({ to, children, secondary }: GridPrimaryProps) {
    return (
        <>
            <Link className={styles.primary} to={to}>
                {children}
            </Link>
            {secondary && <span className={styles.secondary}>{secondary}</span>}
        </>
    );
}
