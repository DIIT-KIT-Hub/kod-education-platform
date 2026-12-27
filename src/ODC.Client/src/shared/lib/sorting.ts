/**
 * What a row is sorted by: a text, a number, a flag or a moment; nothing (null, undefined, an empty text) sorts last.
 */
export type SortValue = string | number | boolean | Date | null | undefined;

/** Compares texts as Ukrainian readers expect («і» after «и», «ґ» after «г»), digits by their value, case and accents ignored. */
const collator = new Intl.Collator(["uk", "en"], { numeric: true, sensitivity: "base" });

/**
 * Whether a value says nothing to sort by.
 * @param value The value.
 * @returns True for null, undefined, an empty text, a number that is none and a moment that is none.
 */
function isNothing(value: SortValue): value is null | undefined {
    if (value === null || value === undefined || value === "") {
        return true;
    }

    if (typeof value === "number") {
        return Number.isNaN(value);
    }

    return value instanceof Date && Number.isNaN(value.getTime());
}

/**
 * A value as a number, where it is one: a number, a flag (false before true) or a moment.
 * @param value The value.
 * @returns The number, or null for a text.
 */
function asNumber(value: Exclude<SortValue, null | undefined>): number | null {
    if (typeof value === "number") {
        return value;
    }

    if (typeof value === "boolean") {
        return value ? 1 : 0;
    }

    return value instanceof Date ? value.getTime() : null;
}

/**
 * Compares two values of one column: numbers, flags and moments by their value, texts by the rules of the Ukrainian
 * alphabet. Two values that say nothing are equal; which of the two comes first otherwise is the caller's
 * ({@link sortRows} puts nothing last whatever the direction).
 * @param left The first value.
 * @param right The second value.
 * @returns A negative number when the first comes first, a positive one when the second does, zero for equal ones.
 */
export function compareValues(left: Exclude<SortValue, null | undefined>, right: Exclude<SortValue, null | undefined>): number {
    const first = asNumber(left);
    const second = asNumber(right);
    if (first !== null && second !== null) {
        return first - second;
    }

    return collator.compare(String(left), String(right));
}

/**
 * Sorts the rows of a list loaded whole by a column. Rows with nothing in the column come last in both directions, and
 * equal rows keep the order the list came in, so the same click always gives the same list.
 * @param rows The rows; they are not changed.
 * @param valueOf What a row is sorted by.
 * @param descending Whether the greatest comes first.
 * @returns The sorted rows.
 */
export function sortRows<T>(rows: readonly T[], valueOf: (row: T) => SortValue, descending: boolean): T[] {
    const keyed = rows.map((row, index) => ({ row, index, value: valueOf(row) }));
    keyed.sort((left, right) => {
        const leftNothing = isNothing(left.value);
        const rightNothing = isNothing(right.value);
        if (leftNothing || rightNothing) {
            return leftNothing === rightNothing ? left.index - right.index : leftNothing ? 1 : -1;
        }

        const order = compareValues(
            left.value as Exclude<SortValue, null | undefined>,
            right.value as Exclude<SortValue, null | undefined>,
        );
        return order === 0 ? left.index - right.index : descending ? -order : order;
    });
    return keyed.map((item) => item.row);
}

/**
 * A moment the server sent as text, as something to sort by: texts of moments with different offsets do not compare as
 * texts.
 * @param value The moment (ISO 8601), or nothing.
 * @returns The moment in milliseconds, or null for nothing.
 */
export function momentOf(value: string | null | undefined): number | null {
    if (!value) {
        return null;
    }

    const moment = Date.parse(value);
    return Number.isNaN(moment) ? null : moment;
}
