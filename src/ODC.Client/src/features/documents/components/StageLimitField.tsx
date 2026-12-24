import { useLingui } from "@lingui/react/macro";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { maxDaysLimit } from "@/features/documents/lib/route";
import styles from "./StageLimitField.module.css";

/**
 * Props of {@link StageLimitField}.
 */
export interface StageLimitFieldProps {
    /** The number of the stage. */
    readonly number: number;
    /** The calendar days, or undefined without a deadline. */
    readonly value: number | undefined;
    /** Called with the new days, or undefined once the field is empty. */
    readonly onChange: (value: number | undefined) => void;
}

/**
 * The optional deadline of a stage in calendar days. Only digits are taken, and no more than the server allows, so the
 * field has nothing to refuse.
 * @param props The props.
 * @returns The field.
 */
export function StageLimitField({ number, value, onChange }: StageLimitFieldProps) {
    const { t } = useLingui();

    /**
     * Takes what was typed.
     * @param text The text.
     */
    function type(text: string): void {
        const days = Number(text.replace(/\D/gu, ""));
        onChange(days > 0 ? Math.min(days, maxDaysLimit) : undefined);
    }

    return (
        <Field
            className={styles.field}
            label={t`Строк етапу ${number}, днів`}
            hint={t`Календарні дні від початку етапу. Порожнє поле — без строку.`}
        >
            {(ids) => (
                <TextInput
                    {...ids}
                    className={styles.input}
                    inputMode="numeric"
                    autoComplete="off"
                    maxLength={3}
                    value={value ?? ""}
                    onChange={(event) => type(event.target.value)}
                />
            )}
        </Field>
    );
}
