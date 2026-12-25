import { useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { isFileable } from "@/features/documents/api/caseFilingApi";
import { maxSelected } from "@/features/documents/lib/selection";

/**
 * The completed documents a person chooses in the register to put into a case together.
 */
export interface FilingSelection {
    /** Whether the person is choosing. */
    readonly on: boolean;
    /** The chosen documents, also those of other pages. */
    readonly items: readonly DocumentListItemDto[];
    /** Begins or ends the choice; ending it leaves nothing chosen. */
    readonly toggle: () => void;
    /** Adds documents, up to the most allowed; those that cannot be put into a case are left out. */
    readonly add: (added: readonly DocumentListItemDto[]) => void;
    /** Takes documents off. */
    readonly remove: (ids: readonly string[]) => void;
}

/**
 * Keeps the choice while the register is open, over its pages and filters.
 * @returns The selection.
 */
export function useFilingSelection(): FilingSelection {
    const [on, setOn] = useState(false);
    const [items, setItems] = useState<readonly DocumentListItemDto[]>([]);
    return {
        on,
        items,
        toggle: () => {
            setOn(!on);
            setItems([]);
        },
        add: (added) =>
            setItems((current) =>
                [...current, ...added.filter((item) => isFileable(item) && !current.some((other) => other.id === item.id))].slice(
                    0,
                    maxSelected,
                ),
            ),
        remove: (ids) => setItems((current) => current.filter((item) => !ids.includes(item.id))),
    };
}
