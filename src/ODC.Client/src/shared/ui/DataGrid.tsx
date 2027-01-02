import { useLingui } from "@lingui/react/macro";
import { ArrowDown, ArrowUp, ArrowUpDown, type LucideIcon } from "lucide-react";
import {
    useCallback,
    useEffect,
    useEffectEvent,
    useId,
    useRef,
    type CSSProperties,
    type KeyboardEvent,
    type PointerEvent,
    type ReactNode,
} from "react";
import { Link } from "react-router";
import layout from "@/shared/styles/layout.module.css";
import styles from "./DataGrid.module.css";
import { EmptyState } from "./EmptyState";
import { Icon } from "./Icon";
import { Pager } from "./Pager";
import { Pagination } from "./Pagination";
import {
    clampWidth,
    fitColumn,
    gridNameOf,
    maxColumnWidth,
    measureColumns,
    minColumnWidth,
    rootFontSize,
    setColumnWidths,
    totalWidth,
    useColumnWidths,
    widthStep,
    widthValue,
    type ColumnWidths,
} from "@/shared/lib/columnWidths";
import { titleCutText } from "@/shared/lib/cutText";
import { gridParamNames, readGridView, type GridState, type GridView } from "@/shared/lib/gridView";
import { pageOf } from "@/shared/lib/pagedList";
import { followRow, isRowWheelPress, rowLinkAttribute } from "@/shared/lib/rowLink";
import { watchScrollEdges } from "@/shared/lib/scrollEdges";
import { sortRows, type SortValue } from "@/shared/lib/sorting";
import { useViewParams } from "@/shared/lib/viewParams";

/**
 * What every column of {@link DataGrid} has.
 */
interface ColumnBase<T> {
    /** A unique key. */
    readonly key: string;
    /** The heading. */
    readonly title: string;
    /** Renders the cell. */
    readonly render: (item: T) => ReactNode;
    /** The main column, the row's title: it stands first and stays in sight while a wide table scrolls sideways. */
    readonly primary?: boolean;
    /** Numbers: tabular figures. */
    readonly numeric?: boolean;
    /** Quantities (sizes, counts): right-aligned with the heading, so their digits line up. */
    readonly end?: boolean;
    /**
     * The widest the column is before the person resizes it, in rem: a longer text ends in an ellipsis. Unless given, a
     * column grows to 22rem and the row's title to 32rem.
     */
    readonly width?: number;
}

/**
 * A column the server sorts by.
 */
interface SortedByServer {
    /** The `sortBy` value of the API. */
    readonly sortKey: string;
}

/**
 * A column the grid sorts by itself.
 */
interface SortedHere<T> {
    /**
     * What a row is sorted by: a text (compared by the Ukrainian alphabet), a number, a flag or a moment (`momentOf` of
     * `shared/lib/sorting` for one the server sent as text); nothing sorts last.
     */
    readonly sortValue: (item: T) => SortValue;
    /** The name of the order in the view parameters; the key of the column unless given. */
    readonly sortKey?: string;
}

/**
 * The column of the row's buttons: right-aligned, as narrow as possible, with nothing to sort by.
 */
interface ActionsColumn {
    /** Marks the column. */
    readonly actions: true;
}

/**
 * A column that cannot be sorted. Every column of a grid sorts; this is the way out for one that truly cannot.
 */
interface UnsortedColumn {
    /** Why the column is not sorted (for the reader of the code; it is not shown). */
    readonly unsorted: string;
}

/**
 * A column of a {@link DataGrid} whose rows the server pages and sorts: it names the API's `sortBy` value.
 */
export type GridColumn<T> = ColumnBase<T> & (SortedByServer | ActionsColumn | UnsortedColumn);

/**
 * A column of a {@link DataGrid} that got its list whole (`rows`): it says what its rows are sorted by.
 */
export type ListColumn<T> = ColumnBase<T> & (SortedHere<T> | ActionsColumn | UnsortedColumn);

/**
 * A column as the grid reads it, whichever kind it is.
 */
interface AnyColumn<T> extends ColumnBase<T> {
    /** The name of the order. */
    readonly sortKey?: string;
    /** What a row is sorted by here. */
    readonly sortValue?: (item: T) => SortValue;
    /** The column of the buttons. */
    readonly actions?: boolean;
    /** Why the column is not sorted. */
    readonly unsorted?: string;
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
 * What every {@link DataGrid} is given.
 */
interface GridCommonProps<T> {
    /** The row key. */
    readonly rowKey: (item: T) => string;
    /** The table caption (read by assistive technology; the name of the area that scrolls sideways). */
    readonly caption: string;
    /** The icon of the empty state. */
    readonly emptyIcon: LucideIcon;
    /** The title of the empty state. */
    readonly emptyTitle: string;
    /** The text of the empty state. */
    readonly emptyText?: string;
    /** What to do about an empty list: a button that creates the first item or resets the filters. */
    readonly emptyAction?: ReactNode;
    /**
     * The view parameter of the page; another one when a page has two grids, which then also keep an order of their
     * own (`gridParamNames`).
     */
    readonly pageParam?: string;
    /**
     * The view kept by the caller (`useGridState`) instead of the page's view state: a grid in a dialog. Its pages are
     * two arrows (`Pager`).
     */
    readonly state?: GridState;
}

/**
 * Props of a {@link DataGrid} whose rows the server pages and sorts.
 */
interface PagedGridProps<T> extends GridCommonProps<T> {
    /** The columns. */
    readonly columns: readonly GridColumn<T>[];
    /** The page of rows. */
    readonly result: GridPage<T>;
    /** Not for a list the server pages. */
    readonly rows?: undefined;
}

/**
 * Props of a {@link DataGrid} that got its list whole and sorts and pages it itself.
 */
interface ListGridProps<T> extends GridCommonProps<T> {
    /** The columns. */
    readonly columns: readonly ListColumn<T>[];
    /** The whole list, in the order it is shown in until a heading is pressed. */
    readonly rows: readonly T[];
    /** Not for a list loaded whole. */
    readonly result?: undefined;
}

/**
 * Props of {@link DataGrid}.
 */
export type DataGridProps<T> = PagedGridProps<T> | ListGridProps<T>;

/**
 * The name of a column's order in the view.
 * @param column The column.
 * @param listed Whether the grid sorts its rows itself (a list that came whole).
 * @returns The sort key, or nothing for a column that does not sort.
 */
function sortKeyOf<T>(column: AnyColumn<T>, listed: boolean): string | undefined {
    if (column.actions) {
        return undefined;
    }

    if (listed) {
        return column.sortValue ? (column.sortKey ?? column.key) : undefined;
    }

    return column.sortKey;
}

/**
 * The page of a list that came whole: sorted by the column the view names, then cut.
 * @param rows The whole list.
 * @param columns The columns.
 * @param view The view.
 * @returns The page.
 */
function pageOfList<T>(rows: readonly T[], columns: readonly AnyColumn<T>[], view: GridView): GridPage<T> {
    const column = view.sortBy === null ? undefined : columns.find((candidate) => sortKeyOf(candidate, true) === view.sortBy);
    const sorted = column?.sortValue ? sortRows(rows, column.sortValue, view.descending) : rows;
    return pageOf(sorted, view.page, view.pageSize);
}

/**
 * The column a person is resizing with the pointer.
 */
interface Pull {
    /** The pointer that holds the handle. */
    readonly pointer: number;
    /** The key of the column. */
    readonly key: string;
    /** Where the pointer was when it took the handle. */
    readonly from: number;
    /** The widths of all columns at that moment, in rem. */
    readonly base: ColumnWidths;
    /** What one rem was, in pixels. */
    readonly rem: number;
}

/**
 * A table of rows, ten a page: a list the server pages and sorts (`result`), or one that came whole and is sorted and
 * paged here (`rows`). It is a table at every width: where it does not fit its room (a phone, many columns beside the open
 * menu) it scrolls sideways inside its own frame, by a swipe or, once it has the focus, by the arrow keys, and an edge
 * shows on which side more is waiting; the page itself never scrolls sideways. Every heading sorts — ascending first,
 * then descending — except the column of buttons. The order and the page live in the view state of the page (`sortBy`,
 * `descending`, `page`, `pageSize`; `useViewParams`), so reloads and the back button keep the view; a grid in a dialog
 * keeps them in `state` instead.
 *
 * A cell is one line: a text longer than its column ends in an ellipsis, with the whole text in the tooltip and in the
 * page for a screen reader. The edge of every heading is a handle that resizes its column — dragged with the mouse or a
 * finger, moved with the arrow keys, fitted to the content by a double click or Enter —, and the widths stay for the
 * visit (`columnWidths`). Until the person resizes a column the browser lays the table out by its content.
 *
 * A row whose title cell holds the row's link (`GridPrimary`) opens by a press anywhere in it; the buttons, check boxes
 * and menus of the row keep their own presses, and so does a text the person has just selected (`rowLink`).
 * @param props The props.
 * @returns The grid.
 */
export function DataGrid<T>({
    columns,
    result,
    rows,
    rowKey,
    caption,
    emptyIcon,
    emptyTitle,
    emptyText,
    emptyAction,
    pageParam = "page",
    state,
}: DataGridProps<T>) {
    const { t } = useLingui();
    const captionId = useId();
    const [params, setParams] = useViewParams();
    const names = gridParamNames(pageParam);
    const view = state ? state.view : readGridView(params, pageParam);
    const listed = rows !== undefined;
    const shown: readonly AnyColumn<T>[] = columns;
    const page: GridPage<T> = listed ? pageOfList(rows, shown, view) : result;
    const keys = shown.map((column) => column.key);
    const gridName = gridNameOf(caption, pageParam, keys);
    const widths = useColumnWidths(gridName);
    const table = useRef<HTMLTableElement>(null);
    const pull = useRef<Pull | null>(null);

    /**
     * Sorts by a column: ascending first, then descending; the first page of the new order.
     * @param key The sort key.
     */
    function sort(key: string): void {
        const descending = view.sortBy === key && !view.descending;
        if (state) {
            state.change({ ...view, sortBy: key, descending, page: 1 });
            return;
        }

        const next = new URLSearchParams(params);
        next.set(names.sortBy, key);
        next.set(names.descending, String(descending));
        next.delete(names.page);
        setParams(next);
    }

    // The page is gone (its last row was deleted, a bookmark is old): the list goes to its last one instead of saying that
    // there is nothing.
    const lastPage = Math.max(1, Math.ceil(page.totalCount / page.pageSize));
    const nearest = page.items.length === 0 && page.totalCount > 0 && page.page > lastPage ? lastPage : null;
    const goToPage = useEffectEvent((target: number) => {
        if (state) {
            state.change({ ...state.view, page: target });
            return;
        }

        // Already asked for: the rows are on their way.
        if (params.get(names.page) !== String(target)) {
            const next = new URLSearchParams(params);
            next.set(names.page, String(target));
            setParams(next, { replace: true });
        }
    });
    useEffect(() => {
        if (nearest !== null) {
            goToPage(nearest);
        }
    }, [nearest]);

    /**
     * The widths a resizing starts from: the person's, else what the columns have on the screen now, so the first
     * resizing moves no other column.
     * @returns The widths, or nothing while the table is not on the page.
     */
    function widthsNow(): ColumnWidths | undefined {
        return widths ?? (table.current ? measureColumns(table.current, keys) : undefined);
    }

    /**
     * The pointer takes the handle of a column: from now on it resizes the column, wherever it goes.
     * @param event The press.
     * @param key The key of the column.
     */
    function grab(event: PointerEvent<HTMLElement>, key: string): void {
        const base = widthsNow();
        if (!base || (event.pointerType === "mouse" && event.button !== 0)) {
            return;
        }

        // No text is selected and no row is opened by the drag.
        event.preventDefault();
        event.currentTarget.setPointerCapture(event.pointerId);
        pull.current = { pointer: event.pointerId, key, from: event.clientX, base, rem: rootFontSize() };
        setColumnWidths(gridName, base);
    }

    /**
     * The pointer that holds a handle moved: its column follows.
     * @param event The move.
     */
    function drag(event: PointerEvent<HTMLElement>): void {
        const held = pull.current;
        if (!held || held.pointer !== event.pointerId) {
            return;
        }

        const width = (held.base[held.key] ?? minColumnWidth) + (event.clientX - held.from) / held.rem;
        setColumnWidths(gridName, { ...held.base, [held.key]: clampWidth(width) });
    }

    /**
     * The pointer let the handle go.
     * @param event The release.
     */
    function release(event: PointerEvent<HTMLElement>): void {
        if (pull.current?.pointer === event.pointerId) {
            pull.current = null;
        }
    }

    /**
     * Makes a column as wide as the longest of its cells.
     * @param key The key of the column.
     * @param index Its place.
     */
    function fit(key: string, index: number): void {
        const base = widthsNow();
        const fitted = table.current ? fitColumn(table.current, index) : undefined;
        if (base && fitted !== undefined) {
            setColumnWidths(gridName, { ...base, [key]: fitted });
        }
    }

    /**
     * The keyboard on a handle: the arrows resize the column, Home makes it the narrowest, Enter fits it to its content.
     * @param event The key.
     * @param key The key of the column.
     * @param index Its place.
     */
    function resizeByKey(event: KeyboardEvent<HTMLElement>, key: string, index: number): void {
        const base = widthsNow();
        const width = base?.[key];
        if (!base || width === undefined) {
            return;
        }

        const next = widthAfterKey(event.key, width);
        if (next === undefined && event.key !== "Enter") {
            return;
        }

        // The arrows are the handle's here, not the scrolling area's.
        event.preventDefault();
        event.stopPropagation();
        if (next === undefined) {
            fit(key, index);
        } else {
            setColumnWidths(gridName, { ...base, [key]: clampWidth(next) });
        }
    }

    /**
     * A handle got the focus before anything was resized: it says how wide its column is on the screen (afterwards the
     * widths the person chose say it).
     * @param handle The handle.
     */
    function tellWidth(handle: HTMLElement): void {
        if (!widths) {
            const width = handle.closest("th")?.getBoundingClientRect().width ?? 0;
            handle.setAttribute("aria-valuenow", String(widthValue(width / rootFontSize())));
        }
    }

    // A separator that takes the focus must always say its value (WAI-ARIA requires aria-valuenow of it): until the person
    // resizes anything, a handle says the width its column has as it comes to the page, and again at every focus.
    const tellAtFirst = useCallback(
        (handle: HTMLSpanElement | null) => {
            if (handle && !widths) {
                const width = handle.closest("th")?.getBoundingClientRect().width ?? 0;
                handle.setAttribute("aria-valuenow", String(widthValue(width / rootFontSize())));
            }
        },
        [widths],
    );

    // Follows the area that scrolls sideways while it is on the page (React calls the returned function when it leaves).
    const follow = useCallback(
        (scroller: HTMLDivElement | null) => (scroller ? watchScrollEdges(scroller, captionId) : undefined),
        [captionId],
    );

    if (page.items.length === 0) {
        return (
            <div className={styles.grid}>
                <EmptyState icon={emptyIcon} title={emptyTitle} text={emptyText}>
                    {emptyAction}
                </EmptyState>
            </div>
        );
    }

    return (
        <div className={styles.room}>
            <div className={styles.grid}>
                <div ref={follow} className={styles.scroll}>
                    <table
                        ref={table}
                        className={styles.table}
                        data-sized={widths ? true : undefined}
                        style={tableStyle(widths, keys)}
                        onMouseOver={(event) => titleCutText(event.currentTarget, event.target)}
                        onFocus={(event) => titleCutText(event.currentTarget, event.target)}
                    >
                        <caption id={captionId} className={layout.visuallyHidden}>
                            {caption}
                        </caption>
                        <colgroup>
                            {shown.map((column, index) => (
                                <col key={column.key} style={columnStyle(widths, column.key, index === shown.length - 1)} />
                            ))}
                        </colgroup>
                        <thead>
                            <tr>
                                {shown.map((column, index) => {
                                    const key = sortKeyOf(column, listed);
                                    const sorted = key !== undefined && key === view.sortBy;
                                    return (
                                        <th
                                            key={column.key}
                                            scope="col"
                                            // The name of the column alone: the handle inside names itself.
                                            aria-label={column.title}
                                            className={headingClass(column)}
                                            data-sticky={isSticky(column, index)}
                                            aria-sort={sorted ? (view.descending ? "descending" : "ascending") : undefined}
                                        >
                                            <div className={styles.head}>
                                                {column.actions ? (
                                                    <span className={layout.visuallyHidden}>{column.title}</span>
                                                ) : key !== undefined ? (
                                                    <button type="button" className={styles.sorter} onClick={() => sort(key)}>
                                                        <span className={styles.label}>{column.title}</span>
                                                        <Icon
                                                            icon={sorted ? (view.descending ? ArrowDown : ArrowUp) : ArrowUpDown}
                                                            size="sm"
                                                        />
                                                    </button>
                                                ) : (
                                                    <span className={styles.label}>{column.title}</span>
                                                )}
                                            </div>
                                            {!column.actions && (
                                                // A separator that takes the focus and has a value is a widget (the window splitter of
                                                // WAI-ARIA): the arrows move it, so it is a stop of the Tab key and answers the pointer.
                                                // eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions
                                                <span
                                                    ref={tellAtFirst}
                                                    role="separator"
                                                    aria-orientation="vertical"
                                                    aria-label={t`Ширина стовпця: ${column.title}`}
                                                    aria-valuemin={widthValue(minColumnWidth)}
                                                    aria-valuemax={widthValue(maxColumnWidth)}
                                                    aria-valuenow={shownWidth(widths, column.key)}
                                                    // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex
                                                    tabIndex={0}
                                                    className={styles.handle}
                                                    onPointerDown={(event) => grab(event, column.key)}
                                                    onPointerMove={drag}
                                                    onPointerUp={release}
                                                    onPointerCancel={release}
                                                    onDoubleClick={() => fit(column.key, index)}
                                                    onKeyDown={(event) => resizeByKey(event, column.key, index)}
                                                    onFocus={(event) => tellWidth(event.currentTarget)}
                                                />
                                            )}
                                        </th>
                                    );
                                })}
                            </tr>
                        </thead>
                        {/*
                          A press anywhere in a row opens it through the row's own link, which is what the keyboard and a
                          screen reader reach: the body only passes the pointer on.
                        */}
                        {/* eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions */}
                        <tbody
                            onClick={(event) => {
                                followRow(event.currentTarget, event.nativeEvent);
                            }}
                            onAuxClick={(event) => {
                                followRow(event.currentTarget, event.nativeEvent);
                            }}
                            onMouseDown={(event) => {
                                if (isRowWheelPress(event.currentTarget, event.nativeEvent)) {
                                    event.preventDefault();
                                }
                            }}
                        >
                            {page.items.map((item) => (
                                <tr key={rowKey(item)}>
                                    {shown.map((column, index) => (
                                        <td
                                            key={column.key}
                                            data-primary={column.primary || undefined}
                                            data-sticky={isSticky(column, index)}
                                            className={cellClass(column)}
                                            style={cellStyle(widths, column.width)}
                                        >
                                            <div className={styles.cell} data-grid-cell="">
                                                {column.render(item)}
                                            </div>
                                        </td>
                                    ))}
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            </div>
            {state ? (
                <div className={styles.pager}>
                    <Pager
                        page={page.page}
                        pageSize={page.pageSize}
                        totalCount={page.totalCount}
                        onPage={(target) => state.change({ ...state.view, page: target })}
                    />
                </div>
            ) : (
                <Pagination page={page.page} pageSize={page.pageSize} totalCount={page.totalCount} pageParam={pageParam} />
            )}
        </div>
    );
}

/**
 * The width of a column after a key on its handle.
 * @param key The key pressed.
 * @param width The width now, in rem.
 * @returns The new width, or nothing for a key that does not resize.
 */
function widthAfterKey(key: string, width: number): number | undefined {
    if (key === "ArrowLeft") {
        return width - widthStep;
    }

    if (key === "ArrowRight") {
        return width + widthStep;
    }

    return key === "Home" ? minColumnWidth : undefined;
}

/**
 * The style of the table: once the person resized a column it is as wide as its columns together, and never narrower
 * than its room.
 * @param widths The widths the person chose.
 * @param keys The keys of the columns.
 * @returns The style, or nothing for a table laid out by its content.
 */
function tableStyle(widths: ColumnWidths | undefined, keys: readonly string[]): CSSProperties | undefined {
    return widths ? { width: `max(100%, ${totalWidth(widths, keys)}rem)` } : undefined;
}

/**
 * The style of a column. The last one names no width: it takes what the others leave, which is its own width or more,
 * so a table narrower than its room still fills it.
 * @param widths The widths the person chose.
 * @param key The key of the column.
 * @param last Whether the column is the last one.
 * @returns The style, or nothing.
 */
function columnStyle(widths: ColumnWidths | undefined, key: string, last: boolean): CSSProperties | undefined {
    return widths && !last ? { width: `${widths[key] ?? minColumnWidth}rem` } : undefined;
}

/**
 * The style of a cell: how wide its column may grow by its content, where the column says so and nobody resized anything.
 * @param widths The widths the person chose.
 * @param width The widest the column starts at, in rem.
 * @returns The style, or nothing.
 */
function cellStyle(widths: ColumnWidths | undefined, width: number | undefined): CSSProperties | undefined {
    return !widths && width !== undefined ? { maxWidth: `${width}rem` } : undefined;
}

/**
 * The width of a column as its handle says it.
 * @param widths The widths the person chose.
 * @param key The key of the column.
 * @returns The value, or nothing before anything was resized (the handle reads its column when it gets the focus).
 */
function shownWidth(widths: ColumnWidths | undefined, key: string): number | undefined {
    const width = widths?.[key];
    return width === undefined ? undefined : widthValue(width);
}

/**
 * Whether a column stays in sight while the table scrolls sideways: the first one, unless it holds the buttons.
 * @param column The column.
 * @param index Its place.
 * @returns True for the column that stays, nothing otherwise (no attribute is written then).
 */
function isSticky(column: Pick<AnyColumn<never>, "actions">, index: number): true | undefined {
    return index === 0 && !column.actions ? true : undefined;
}

/**
 * The class of a heading by its column.
 * @param column The column.
 * @returns The class name, or nothing.
 */
function headingClass(column: Pick<AnyColumn<never>, "actions" | "end">): string | undefined {
    if (column.actions) {
        return styles.actions;
    }

    return column.end ? styles.end : undefined;
}

/**
 * The classes of a cell by its column. A function of its own: the React Compiler gives up on a whole component that
 * holds `(a || b) && c`, and the grid is drawn on every list page.
 * @param column The column.
 * @returns The class names, or nothing.
 */
function cellClass(column: Pick<AnyColumn<never>, "actions" | "numeric" | "end">): string | undefined {
    const classes = [
        column.actions ? styles.actions : undefined,
        column.numeric || column.end ? styles.numeric : undefined,
        column.end ? styles.end : undefined,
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
 * The content of a primary cell: the title of the row, which is the link the whole row opens, and a muted line. It
 * looks like a title, not like a link: the row is the target for the pointer, the link for the keyboard and a screen
 * reader. A row has one such link, and no other cell links anywhere.
 * @param props The props.
 * @returns The cell content.
 */
export function GridPrimary({ to, children, secondary }: GridPrimaryProps) {
    return (
        <>
            <Link className={styles.rowLink} to={to} {...{ [rowLinkAttribute]: "" }}>
                {children}
            </Link>
            {secondary && <span className={styles.secondary}>{secondary}</span>}
        </>
    );
}
