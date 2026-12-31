import { Fragment, useCallback, useEffect, useEffectEvent, useMemo, useRef, useState, type ReactNode } from "react";
import { EditedRecordContext, useEditedRecord } from "@/shared/lib/editedRecord";
import { useReveal } from "@/shared/lib/reveal";
import { isStaleChange } from "@/shared/lib/staleChange";
import { StaleChange } from "./StaleChange";

/**
 * A record that tells its revision: a save names the one its form was opened with, and the server refuses another.
 */
export interface Revised {
    /** The revision; a text without a meaning. */
    readonly revision: string | null;
}

/**
 * Props of {@link EditedRecord}.
 */
export interface EditedRecordProps<T extends Revised> {
    /** The record as it was read last; null for a new one. */
    readonly latest: T | null;
    /** Reads the record again; null when it could not be read. */
    readonly reload: () => Promise<T | null | undefined>;
    /** Draws the form of a version of the record, whose revision the save names. */
    readonly children: (record: T | null) => ReactNode;
}

/**
 * Reads a record again with its query.
 * @param refetch The query's own refetch.
 * @param pick Finds the record in the answer.
 * @returns The record, or null when the reading failed or the record is gone.
 */
export async function readAgain<D, T>(
    refetch: () => Promise<{ readonly data: D | undefined; readonly isError: boolean }>,
    pick: (data: D) => T | null | undefined,
): Promise<T | null> {
    const { data, isError } = await refetch();
    return isError || data === undefined ? null : (pick(data) ?? null);
}

/**
 * Keeps a form with the version of a record it was opened with. The form is often opened from what the cache holds while the
 * record is read again: a newer version takes the place of an untouched form at once, and a form with something typed stays
 * as it is — its save names the version it began from, so nothing changed elsewhere is written back unseen (review R11-E01).
 * @param props The props.
 * @returns The form.
 */
export function EditedRecord<T extends Revised>({ latest, reload, children }: EditedRecordProps<T>) {
    const [shown, setShown] = useState(latest);
    // Each version put in place of the form begins it anew.
    const [turn, setTurn] = useState(0);
    const [refusals, setRefusals] = useState(0);
    const isTouched = useRef<(() => boolean) | null>(null);
    // Tells the version a save of this very form made, until it was read.
    const isOwn = useRef<((record: T) => boolean) | null>(null);

    /**
     * Begins the form anew from a version.
     * @param record The version.
     */
    const begin = useCallback((record: T): void => {
        setShown(record);
        setTurn((count) => count + 1);
        setRefusals(0);
    }, []);

    const arrive = useEffectEvent((record: T | null) => {
        if (!record || !shown) {
            return;
        }

        if (record.revision === shown.revision) {
            // The same version read again: what the form does not hold (the state of an account, a count) is newer in it, and
            // stays so when a later version arrives under a touched form.
            setShown(record);
        } else if (isOwn.current?.(record)) {
            // What this form saved: it goes on from there, with the focus where it was and whatever was typed meanwhile (review
            // R11-F03).
            isOwn.current = null;
            setShown(record);
            setRefusals(0);
        } else if (!isTouched.current?.()) {
            begin(record);
        }
    });
    // eslint-disable-next-line react-hooks/set-state-in-effect -- whether the form was touched is asked of it, in an effect only
    useEffect(() => arrive(latest), [latest]);

    const watch = useCallback((ask: () => boolean) => {
        isTouched.current = ask;
        return () => {
            if (isTouched.current === ask) {
                isTouched.current = null;
            }
        };
    }, []);
    const state = useMemo(
        () => ({
            watch,
            refusals,
            refused: (failure: unknown) => {
                const stale = isStaleChange(failure);
                if (stale) {
                    setRefusals((count) => count + 1);
                }

                return stale;
            },
            saved: <S extends { readonly revision: string | null }>(holds: (record: S) => boolean) => {
                isOwn.current = holds as unknown as (record: T) => boolean;
            },
            load: async () => {
                const record = await reload();
                if (record) {
                    begin(record);
                }
            },
        }),
        [watch, refusals, reload, begin],
    );

    // What the form holds is the same in both: the newer one tells the rest (the state of an account, a count).
    const record = latest && shown && latest.revision === shown.revision ? latest : shown;
    return (
        <EditedRecordContext value={latest ? state : null}>
            <Fragment key={turn}>{children(record)}</Fragment>
        </EditedRecordContext>
    );
}

/**
 * Props of {@link StaleRecord}.
 */
export interface StaleRecordProps {
    /** What was changed elsewhere, as a sentence. */
    readonly title: string;
}

/**
 * Says in a form of an {@link EditedRecord} that it was not saved because the record was changed elsewhere, and offers what is
 * saved now.
 * @param props The props.
 * @returns The explanation, or nothing while no save was refused so.
 */
export function StaleRecord({ title }: StaleRecordProps) {
    const edited = useEditedRecord();
    const refusals = edited?.refusals ?? 0;
    const notice = useReveal(refusals);
    if (!edited || refusals === 0) {
        return null;
    }

    return (
        <div ref={notice}>
            <StaleChange title={title} onLoad={edited.load} />
        </div>
    );
}
