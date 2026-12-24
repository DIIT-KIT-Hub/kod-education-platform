import { useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { stillChosen, withItems, withoutItems } from "@/features/documents/lib/selection";

/**
 * The documents a person chose in the register to act on together.
 */
export interface DocumentSelection {
    /** The chosen documents as the register showed them, also those of other pages. */
    readonly items: readonly DocumentListItemDto[];
    /** Adds documents, up to the most allowed. */
    readonly add: (items: readonly DocumentListItemDto[]) => void;
    /** Takes documents off. */
    readonly remove: (ids: readonly string[]) => void;
    /** Leaves nothing chosen. */
    readonly clear: () => void;
}

/**
 * Keeps the documents chosen in the register while the page is open, over its pages and filters.
 * @param rows The rows on the screen: a chosen document that changed there is no longer chosen.
 * @returns The selection.
 */
export function useDocumentSelection(rows: readonly DocumentListItemDto[]): DocumentSelection {
    const [items, setItems] = useState<readonly DocumentListItemDto[]>([]);
    return {
        items: stillChosen(items, rows),
        add: (added) => setItems((current) => withItems(stillChosen(current, rows), added)),
        remove: (ids) => setItems((current) => withoutItems(current, ids)),
        clear: () => setItems([]),
    };
}
