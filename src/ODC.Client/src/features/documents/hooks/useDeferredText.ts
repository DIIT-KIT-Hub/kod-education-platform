import { useImperativeHandle, useLayoutEffect, useRef, type Ref } from "react";

/** How long the typing has to rest before the text is read, in milliseconds. */
export const textPause = 500;

/**
 * What the form around an editor asks of it.
 */
export interface DeferredTextHandle {
    /**
     * Reads what was typed and not told yet: a save and the question before leaving wait for no pause.
     * @returns The HTML, or null when the form has the text as it is.
     */
    readonly untold: () => string | null;
}

/**
 * What the editor tells of its text.
 */
export interface DeferredText {
    /** Tells that the text changed and how to read it. */
    readonly changed: (read: () => string) => void;
    /** Tells at once what is still untold. */
    readonly settle: () => void;
}

/**
 * Tells a form of the changes of a long text without turning all of it into HTML at every key: the first change is told at
 * once, so the form knows that it is no longer what was saved, the following ones when the typing rests or the editor loses
 * the focus.
 * @param onChange Called with the HTML.
 * @param textRef Gives the form what is still untold.
 * @returns What the editor calls.
 */
export function useDeferredText(onChange: (html: string) => void, textRef: Ref<DeferredTextHandle> | undefined): DeferredText {
    const tell = useRef(onChange);
    const unread = useRef<(() => string) | null>(null);
    const timer = useRef<number | undefined>(undefined);

    useLayoutEffect(() => {
        tell.current = onChange;
    }, [onChange]);

    // An editor taken off the page tells nothing more: its late word would bring back what the form has left.
    useLayoutEffect(
        () => () => {
            window.clearTimeout(timer.current);
            timer.current = undefined;
            unread.current = null;
        },
        [],
    );

    useImperativeHandle(textRef, () => ({ untold: () => (unread.current ? unread.current() : null) }), []);

    /**
     * Ends the pause and tells what was typed in it.
     */
    function settle(): void {
        window.clearTimeout(timer.current);
        timer.current = undefined;
        const read = unread.current;
        unread.current = null;
        if (read) {
            tell.current(read());
        }
    }

    /**
     * Takes a change of the text.
     * @param read Reads the text as HTML.
     */
    function changed(read: () => string): void {
        if (timer.current === undefined) {
            tell.current(read());
        } else {
            window.clearTimeout(timer.current);
            unread.current = read;
        }

        timer.current = window.setTimeout(settle, textPause);
    }

    return { changed, settle };
}
