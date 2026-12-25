import { TriangleAlert } from "lucide-react";
import { useId, type ReactNode } from "react";
import styles from "./Field.module.css";
import { Icon } from "./Icon";

/**
 * The ids a field gives to its control.
 */
export interface FieldControlProps {
    /** The control id (the label points to it). */
    readonly id: string;
    /** The ids of the hint and the error, for aria-describedby. */
    readonly "aria-describedby": string | undefined;
    /** Whether the value is invalid. */
    readonly "aria-invalid": boolean | undefined;
    /** Whether a value must be given (the star of the label is only seen). */
    readonly "aria-required"?: boolean | undefined;
}

/**
 * Props of {@link Field}.
 */
export interface FieldProps {
    /** The label. */
    readonly label: ReactNode;
    /** A hint under the control. */
    readonly hint?: ReactNode;
    /** The validation error, shown instead of nothing under the control. */
    readonly error?: string | undefined;
    /** A warning that keeps nothing from being saved (amber), shown under the control when there is no error. */
    readonly warning?: string | undefined;
    /** Marks the field as required. */
    readonly required?: boolean;
    /** Renders the control with the ids it needs. */
    readonly children: (control: FieldControlProps) => ReactNode;
    /** An extra class. */
    readonly className?: string;
}

/**
 * A form field: label, control, hint and validation error (or a warning), wired for assistive technology.
 * @param props The props.
 * @returns The field.
 */
export function Field({ label, hint, error, warning, required, children, className }: FieldProps) {
    const id = useId();
    const hintId = hint ? `${id}-hint` : undefined;
    const errorId = error ? `${id}-error` : undefined;
    const warningId = !error && warning ? `${id}-warning` : undefined;
    const describedBy = [errorId, warningId, hintId].filter(Boolean).join(" ") || undefined;

    return (
        <div className={[styles.field, className].filter(Boolean).join(" ")}>
            <label className={styles.label} htmlFor={id}>
                {label}
                {required && (
                    <span className={styles.required} aria-hidden="true">
                        *
                    </span>
                )}
            </label>
            {children({
                id,
                "aria-describedby": describedBy,
                "aria-invalid": error ? true : undefined,
                "aria-required": required || undefined,
            })}
            {error && (
                <span id={errorId} className={styles.error} role="alert">
                    {error}
                </span>
            )}
            {warningId && (
                <span id={warningId} className={styles.warning}>
                    <Icon icon={TriangleAlert} size="sm" />
                    {warning}
                </span>
            )}
            {hint && (
                <span id={hintId} className={styles.hint}>
                    {hint}
                </span>
            )}
        </div>
    );
}
