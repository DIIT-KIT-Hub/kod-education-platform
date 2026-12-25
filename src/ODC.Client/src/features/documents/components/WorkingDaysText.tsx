import { Plural, useLingui } from "@lingui/react/macro";

/**
 * Props of {@link WorkingDaysText}.
 */
export interface WorkingDaysTextProps {
    /** The working days left to the last day, or since it; null when there is nothing to tell. */
    readonly days: number | null;
    /** Whether the last day has passed. */
    readonly late: boolean;
}

/**
 * How far the last day of a resolution is in working days of the organization.
 * @param props The props.
 * @returns The text; nothing when there is nothing to tell.
 */
export function WorkingDaysText({ days, late }: WorkingDaysTextProps) {
    const { t } = useLingui();
    if (days === null) {
        return null;
    }

    if (days === 0) {
        return <>{late ? t`Після строку робочих днів ще не було` : t`Робочих днів до строку не лишилося`}</>;
    }

    return late ? (
        <Plural
            value={days}
            one="# робочий день після строку"
            few="# робочі дні після строку"
            many="# робочих днів після строку"
            other="# робочого дня після строку"
        />
    ) : (
        <Plural
            value={days}
            one="# робочий день до строку"
            few="# робочі дні до строку"
            many="# робочих днів до строку"
            other="# робочого дня до строку"
        />
    );
}
