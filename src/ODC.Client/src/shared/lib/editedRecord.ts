import { createContext, use, useEffect } from "react";

/**
 * What a form that changes a saved record asks of the record (`EditedRecord` provides it).
 */
export interface EditedRecordState {
    /** Tells how to find out whether something typed would be lost; asked when a newer version of the record arrives. */
    readonly watch: (isTouched: () => boolean) => () => void;
    /**
     * Notes a failed save when the server refused it because the record was changed elsewhere meanwhile.
     * @returns True when it was that, so the form reports nothing itself.
     */
    readonly refused: (failure: unknown) => boolean;
    /**
     * Tells that the form was saved and stays open: the version with what it saved is its own, not a change made elsewhere.
     * @param holds Whether a version holds exactly what was saved.
     */
    readonly saved: <T extends { readonly revision: string | null }>(holds: (record: T) => boolean) => void;
    /** How many saves were refused so. */
    readonly refusals: number;
    /** Puts what is saved now in place of the form. */
    readonly load: () => Promise<void>;
}

/** The record the form around changes. */
export const EditedRecordContext = createContext<EditedRecordState | null>(null);

/**
 * The record a form changes.
 * @returns Its state; null in a form of something new, which nobody else can have changed.
 */
export function useEditedRecord(): EditedRecordState | null {
    return use(EditedRecordContext);
}

/**
 * Tells the record around whether its form holds something typed: an untouched form takes a newer version by itself, a
 * touched one keeps what was entered. `useUnsavedChanges` does it for a page; a form in a dialog calls this one.
 * @param isTouched Whether something would be lost now.
 */
export function useTouched(isTouched: () => boolean): void {
    const watch = useEditedRecord()?.watch;
    useEffect(() => watch?.(isTouched), [watch, isTouched]);
}
