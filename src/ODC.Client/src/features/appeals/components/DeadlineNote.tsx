import { useLingui } from "@lingui/react/macro";
import { formatDay } from "@/shared/i18n/format";
import { weekdayOf } from "@/features/appeals/lib/appeals";

/**
 * Props of {@link DeadlineNote}.
 */
export interface DeadlineNoteProps {
    /** The day the deadline falls on (`yyyy-MM-dd`). */
    readonly dueOn: string;
    /** The last working day before it; null when the deadline itself is a working day. */
    readonly lastWorkingDay: string | null;
}

/**
 * Tells that a deadline falls on a day nobody works, and which working day is the last before it: the deadline does not move.
 * @param props The props.
 * @returns The sentence, or nothing for a working day.
 */
export function DeadlineNote({ dueOn, lastWorkingDay }: DeadlineNoteProps) {
    const { t } = useLingui();
    if (lastWorkingDay === null) {
        return null;
    }

    const weekday = weekdayOf(dueOn);
    const day = formatDay(dueOn);
    const last = formatDay(lastWorkingDay);
    return <>{t`Строк — ${weekday}, ${day}. Останній робочий день перед ним — ${last}.`}</>;
}
