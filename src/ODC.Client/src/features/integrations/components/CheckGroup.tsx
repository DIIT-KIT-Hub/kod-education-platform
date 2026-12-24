import { useId, type ReactNode } from "react";
import styles from "./integrations.module.css";

/**
 * Props of {@link CheckGroup}.
 */
export interface CheckGroupProps {
    /** The name of the group. */
    readonly legend: string;
    /** What is wrong with the choice. */
    readonly error?: string | undefined;
    /** The check boxes. */
    readonly children: ReactNode;
}

/**
 * Check boxes that belong together, with their name and their error read by assistive technology.
 * @param props The props.
 * @returns The group.
 */
export function CheckGroup({ legend, error, children }: CheckGroupProps) {
    const errorId = useId();
    return (
        <fieldset className={styles.group} aria-describedby={error ? errorId : undefined}>
            <legend className={styles.legend}>{legend}</legend>
            {children}
            {error && (
                <span id={errorId} className={styles.error} role="alert">
                    {error}
                </span>
            )}
        </fieldset>
    );
}
