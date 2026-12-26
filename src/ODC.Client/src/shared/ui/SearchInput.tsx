import { useLingui } from "@lingui/react/macro";
import { Search, X } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { useNavigation } from "react-router";
import { Button } from "./Button";
import { Icon } from "./Icon";
import styles from "./SearchInput.module.css";

/**
 * Props of {@link SearchInput}.
 */
export interface SearchInputProps {
    /** The current search (from the address). */
    readonly value: string;
    /** Called with the trimmed text a moment after the user stops typing, and at once on Enter. */
    readonly onSearch: (value: string) => void;
    /** The placeholder, also the accessible name unless a label names the field (`labelled`). */
    readonly placeholder: string;
    /** The input id (a label may point to it). */
    readonly id?: string;
    /** Whether the label that points to `id` names the field: several searches of one page then differ by their labels. */
    readonly labelled?: boolean;
    /** Focuses the field when it appears. */
    readonly autoFocus?: boolean;
    /** The ids of the hint and the error (from `Field`). */
    readonly "aria-describedby"?: string | undefined;
    /** Marks an invalid choice. */
    readonly "aria-invalid"?: boolean | undefined;
    /** Tells that something must be found and chosen. */
    readonly "aria-required"?: boolean | undefined;
}

/** How long after the last key the text is reported, in milliseconds. */
const pause = 350;

/**
 * A rounded search field with a magnifier that reports the text after a short pause. A typed text gets a clear button
 * of the design system (the browser's own one is hidden); Escape clears it too.
 * @param props The props.
 * @returns The field.
 */
export function SearchInput({ value, onSearch, placeholder, id, labelled, autoFocus, ...aria }: SearchInputProps) {
    const { t } = useLingui();
    const input = useRef<HTMLInputElement>(null);
    const [text, setText] = useState(value);
    const [shown, setShown] = useState(value);
    // What this field reported last: it comes back as the value and must not replace what was typed since.
    const [reported, setReported] = useState<string | null>(null);
    // The person has already chosen a row and its page is loading: a late search would cancel that and bring them back.
    const leaving = useNavigation().state !== "idle";

    // The address changed elsewhere (a tab, the back button): show its search.
    if (value !== shown) {
        setShown(value);
        setReported(null);
        if (value !== reported) {
            setText(value);
        }
    }

    /**
     * Reports a search.
     * @param term The trimmed text.
     */
    function search(term: string): void {
        setReported(term);
        onSearch(term);
    }

    // The callback is a new one on every render of most pages: that must not start the pause again.
    const searchTyped = useEffectEvent(() => search(text.trim()));

    useEffect(() => {
        if (leaving || text.trim() === value) {
            return;
        }

        let timer = setTimeout(report, pause);

        /**
         * Reports the text.
         */
        function report(): void {
            searchTyped();
        }

        /**
         * Waits anew after a click: a row chosen right after typing opens its page before this field learns of it, and the
         * search must not get in between.
         */
        function wait(): void {
            clearTimeout(timer);
            timer = setTimeout(report, pause);
        }

        document.addEventListener("click", wait, true);
        return () => {
            clearTimeout(timer);
            document.removeEventListener("click", wait, true);
        };
    }, [text, value, leaving]);

    /**
     * Empties the field, reports it at once and keeps the focus in the field.
     */
    function clear(): void {
        setText("");
        search("");
        input.current?.focus();
    }

    return (
        <div className={styles.search} data-filled={text ? true : undefined}>
            <Icon icon={Search} className={styles.icon} />
            <input
                {...aria}
                ref={input}
                id={id}
                type="search"
                className={styles.input}
                value={text}
                placeholder={placeholder}
                aria-label={labelled ? undefined : placeholder}
                autoComplete="off"
                autoFocus={autoFocus}
                onChange={(event) => setText(event.target.value)}
                onKeyDown={(event) => {
                    if (event.key === "Enter") {
                        event.preventDefault();
                        search(text.trim());
                    } else if (event.key === "Escape" && text) {
                        event.preventDefault();
                        event.stopPropagation();
                        clear();
                    }
                }}
            />
            {text && (
                <Button variant="ghost" size="sm" icon={X} iconOnly className={styles.clear} onClick={clear}>
                    {t`Очистити пошук`}
                </Button>
            )}
        </div>
    );
}
