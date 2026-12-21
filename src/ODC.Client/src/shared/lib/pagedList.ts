/**
 * A page of a list that came whole.
 */
export interface ListPage<T> {
    /** The rows of the page. */
    readonly items: readonly T[];
    /** The 1-based page: the asked one, or the nearest that exists. */
    readonly page: number;
    /** The page size. */
    readonly pageSize: number;
    /** The number of rows of all pages. */
    readonly totalCount: number;
}

/**
 * Cuts a page out of a list loaded whole. A page past the end (the list became shorter, the pages larger) is the last one.
 * @param items The whole list.
 * @param page The 1-based page; anything that is no page is the first one.
 * @param pageSize The page size.
 * @returns The page.
 */
export function pageOf<T>(items: readonly T[], page: number, pageSize: number): ListPage<T> {
    const last = Math.max(1, Math.ceil(items.length / pageSize));
    const shown = Math.min(Math.max(1, Math.trunc(page) || 1), last);
    return { items: items.slice((shown - 1) * pageSize, shown * pageSize), page: shown, pageSize, totalCount: items.length };
}

/**
 * Makes a text comparable: lower case, one kind of apostrophe.
 * @param text The text.
 * @returns The comparable text.
 */
function comparable(text: string): string {
    return text.toLocaleLowerCase("uk").replace(/[’ʼ`]/gu, "'");
}

/**
 * Whether a text (a person's name and what is shown beside it) holds every word of a search, in any order.
 * @param text The text searched in.
 * @param term What was typed; an empty search matches everything.
 * @returns True for a match.
 */
export function matchesWords(text: string, term: string): boolean {
    const where = comparable(text);
    return comparable(term)
        .split(/\s+/u)
        .every((word) => where.includes(word));
}
