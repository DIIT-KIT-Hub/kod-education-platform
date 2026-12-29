import { useState } from "react";
import { defaultPageSize, pageSizeOf } from "./viewParams";

/**
 * How a grid is shown: the column it is sorted by, the direction and the page.
 */
export interface GridView {
    /** The sort key of the column the rows are sorted by; null for the order the list came in. */
    readonly sortBy: string | null;
    /** Whether the greatest comes first. */
    readonly descending: boolean;
    /** The 1-based page. */
    readonly page: number;
    /** The page size. */
    readonly pageSize: number;
}

/**
 * The view of a grid kept by its caller instead of the page's view state: a grid in a dialog, whose order and page end
 * with the dialog.
 */
export interface GridState {
    /** The view. */
    readonly view: GridView;
    /** Shows another view. */
    readonly change: (view: GridView) => void;
}

/**
 * The names of the view parameters of a grid.
 */
export interface GridParamNames {
    /** The page. */
    readonly page: string;
    /** The sort key. */
    readonly sortBy: string;
    /** Whether the order is descending. */
    readonly descending: string;
}

/**
 * The view parameters of a grid by the name of its page parameter. The only grid of a page keeps `page`, `sortBy` and
 * `descending`; a second one named `signatures` keeps `signatures`, `signaturesSortBy` and `signaturesDescending`, so two
 * grids of one page never sort or page each other.
 * @param pageParam The page parameter of the grid.
 * @returns The names.
 */
export function gridParamNames(pageParam = "page"): GridParamNames {
    return pageParam === "page"
        ? { page: "page", sortBy: "sortBy", descending: "descending" }
        : { page: pageParam, sortBy: `${pageParam}SortBy`, descending: `${pageParam}Descending` };
}

/**
 * Reads the view of a grid from the view parameters of its page.
 * @param params The view parameters.
 * @param pageParam The page parameter of the grid.
 * @returns The view.
 */
export function readGridView(params: URLSearchParams, pageParam = "page"): GridView {
    const names = gridParamNames(pageParam);
    return {
        sortBy: params.get(names.sortBy) || null,
        descending: params.get(names.descending) === "true",
        page: Math.max(1, Math.trunc(Number(params.get(names.page))) || 1),
        pageSize: pageSizeOf(params),
    };
}

/**
 * The view of a grid that stands in a dialog: kept in the state of the component, so it ends with the dialog and adds
 * nothing to the history. Pass it to `DataGrid` as `state`; a list the server pages reads `view` for its query.
 * @param pageSize The page size (10 unless given).
 * @returns The view and its setter.
 */
export function useGridState(pageSize = defaultPageSize): GridState {
    const [view, change] = useState<GridView>({ sortBy: null, descending: false, page: 1, pageSize });
    return { view, change };
}
