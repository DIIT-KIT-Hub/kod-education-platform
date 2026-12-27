import { useState, type ReactNode } from "react";
import { pageOf } from "@/shared/lib/pagedList";
import { Pager } from "./Pager";
import styles from "./PagedItems.module.css";

/** How many items of a list on a card or in a dialog are shown at once. */
export const itemsPerPage = 10;

/**
 * Props of {@link PagedItems}.
 */
export interface PagedItemsProps<T> {
    /** The whole list, in the order it is shown in. */
    readonly items: readonly T[];
    /** The items and the arrows stand in the caller's own layout, as its children, instead of a block of their own. */
    readonly bare?: boolean;
    /** Draws a page of it: its items and how many stand before them. */
    readonly children: (shown: readonly T[], offset: number) => ReactNode;
}

/**
 * A short list on a card or in a dialog that came whole, ten items at a time: the list itself is drawn by the caller, the
 * two arrows under it appear once it does not fit. A table of records takes `DataGrid` instead.
 * @param props The props.
 * @returns The page of the list with its arrows.
 */
export function PagedItems<T>({ items, bare = false, children }: PagedItemsProps<T>) {
    const [asked, setAsked] = useState(1);
    const { items: shown, page, pageSize, totalCount } = pageOf(items, asked, itemsPerPage);
    const drawn = children(shown, (page - 1) * pageSize);
    if (bare) {
        return (
            <>
                {drawn}
                <Pager page={page} pageSize={pageSize} totalCount={totalCount} onPage={setAsked} />
            </>
        );
    }

    return (
        <div className={styles.list}>
            {drawn}
            {totalCount > pageSize && (
                <div className={styles.pager}>
                    <Pager page={page} pageSize={pageSize} totalCount={totalCount} onPage={setAsked} />
                </div>
            )}
        </div>
    );
}
