import { pageSizeOf, useViewParams } from "./viewParams";

/**
 * What every list asks the server for: the search, the page and the order.
 */
export interface ListParams {
    /** The text searched for. */
    readonly search?: string | undefined;
    /** The 1-based page. */
    readonly page: number;
    /** The page size. */
    readonly pageSize: number;
    /** The column the list is ordered by. */
    readonly sortBy?: string | undefined;
    /** Whether the order is descending. */
    readonly descending: boolean;
}

/** The view parameters that order and page a list; every other one narrows it. */
const layoutParams: ReadonlySet<string> = new Set(["page", "pageSize", "sortBy", "descending"]);

/**
 * The search, sorting and paging of a list page, read from its view state, and a setter for its filters.
 * @param defaultPageSize The page size when the view has none (10 unless given).
 * @returns The list parameters, a reader of other parameters, a filter setter that goes back to the first page, whether
 * anything narrows the list (`filtered`) and whether a filter besides the search does (`narrowed`), and a `reset` of them all.
 */
export function useListParams(defaultPageSize?: number) {
    const [params, setParams] = useViewParams();
    const list: ListParams = {
        search: params.get("search") ?? undefined,
        page: Math.max(1, Number(params.get("page")) || 1),
        pageSize: pageSizeOf(params, defaultPageSize),
        sortBy: params.get("sortBy") ?? undefined,
        descending: params.get("descending") === "true",
    };
    const filters = [...params].filter(([name, value]) => value !== "" && !layoutParams.has(name)).map(([name]) => name);

    /**
     * Sets or clears a filter and returns to the first page.
     * @param name The parameter name.
     * @param value The value; empty clears it.
     */
    function setFilter(name: string, value: string | undefined): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set(name, value);
        } else {
            next.delete(name);
        }

        next.delete("page");
        setParams(next, { replace: true });
    }

    /**
     * Clears the search and every filter; the order and the page size stay.
     */
    function reset(): void {
        const kept = [...params].filter(([name]) => layoutParams.has(name) && name !== "page");
        setParams(new URLSearchParams(kept), { replace: true });
    }

    return {
        list,
        get: (name: string) => params.get(name) ?? undefined,
        setFilter,
        filtered: filters.length > 0,
        narrowed: filters.some((name) => name !== "search"),
        reset,
    };
}
