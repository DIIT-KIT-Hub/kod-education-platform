import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { formatDay } from "@/shared/i18n/format";
import { Field } from "@/shared/ui/Field";
import { Segmented } from "@/shared/ui/Segmented";
import { TextInput } from "@/shared/ui/TextInput";
import { maxWorkingDays, resolutionDueDayQuery } from "@/features/documents/api/resolutionsApi";
import styles from "./Resolutions.module.css";

/** How a last day is given: as a day, or as a number of working days from today. */
export type DueWay = "day" | "workingDays";

/**
 * Props of {@link ResolutionDueWay}.
 */
export interface ResolutionDueWayProps {
    /** The chosen way. */
    readonly value: DueWay;
    /** Called with the new way. */
    readonly onChange: (value: DueWay) => void;
}

/**
 * The choice between a day and a number of working days.
 * @param props The props.
 * @returns The choice.
 */
export function ResolutionDueWay({ value, onChange }: ResolutionDueWayProps) {
    const { t } = useLingui();
    return (
        <Segmented
            label={t`Як вказати строк`}
            value={value}
            onChange={onChange}
            options={[
                { value: "day", label: t`День` },
                { value: "workingDays", label: t`Робочі дні` },
            ]}
        />
    );
}

/**
 * Props of {@link WorkingDaysField}.
 */
export interface WorkingDaysFieldProps {
    /** The number, or undefined while the field is empty. */
    readonly value: number | undefined;
    /** Called with the new number, or undefined once the field is empty. */
    readonly onChange: (value: number | undefined) => void;
    /** What is wrong. */
    readonly error?: string | undefined;
}

/**
 * A deadline in working days, with the day it ends on by the calendar of the organization. Only digits are taken, and no
 * more than the server allows.
 * @param props The props.
 * @returns The field.
 */
export function WorkingDaysField({ value, onChange, error }: WorkingDaysFieldProps) {
    const { t } = useLingui();
    const due = useQuery(resolutionDueDayQuery(value));
    const day = value !== undefined && due.data ? formatDay(due.data.day) : null;

    /**
     * Takes what was typed.
     * @param text The text.
     */
    function type(text: string): void {
        const days = Number(text.replace(/\D/gu, ""));
        onChange(days > 0 ? Math.min(days, maxWorkingDays) : undefined);
    }

    return (
        <Field
            label={t`Кількість робочих днів`}
            required
            error={error}
            hint={day ? t`Останній день: ${day}.` : t`Рахуємо від завтра, без вихідних і неробочих днів організації.`}
        >
            {(ids) => (
                <TextInput
                    {...ids}
                    className={styles.days}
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
