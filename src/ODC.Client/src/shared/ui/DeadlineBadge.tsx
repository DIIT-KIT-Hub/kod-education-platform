import { Plural, useLingui } from "@lingui/react/macro";
import { CalendarClock, TriangleAlert } from "lucide-react";
import { formatDay } from "@/shared/i18n/format";
import { daysLeft } from "@/shared/lib/deadlines";
import { Badge } from "./Badge";

/**
 * Props of {@link DeadlineBadge} and {@link DeadlineText}.
 */
export interface DeadlineProps {
    /** The deadline (the end of its day in Kyiv). */
    readonly dueAt: string;
}

/**
 * How far a deadline is: the days left, the last day, or the days it has passed.
 * @param props The props.
 * @returns The text.
 */
export function DeadlineText({ dueAt }: DeadlineProps) {
    const { t } = useLingui();
    const left = daysLeft(dueAt);
    const late = -left;
    if (left === 0) {
        return <>{t`Сьогодні останній день`}</>;
    }

    return left > 0 ? (
        <Plural value={left} one="Залишився # день" few="Залишилося # дні" many="Залишилося # днів" other="Залишилося # дня" />
    ) : (
        <Plural
            value={late}
            one="Прострочено на # день"
            few="Прострочено на # дні"
            many="Прострочено на # днів"
            other="Прострочено на # дня"
        />
    );
}

/**
 * How far a deadline is, as a badge: red once it has passed, amber on its last two days. The words say the same as the
 * colour, and the exact day is in the hint.
 * @param props The props.
 * @returns The badge.
 */
export function DeadlineBadge({ dueAt }: DeadlineProps) {
    const { t } = useLingui();
    const left = daysLeft(dueAt);
    const day = formatDay(dueAt);
    return (
        <span title={t`Строк: до ${day}`}>
            <Badge tone={left < 0 ? "danger" : left <= 1 ? "warning" : "outline"} icon={left < 0 ? TriangleAlert : CalendarClock}>
                {/* One element: the text of a badge must not fall apart into flex items. */}
                <span>
                    <DeadlineText dueAt={dueAt} />
                </span>
            </Badge>
        </span>
    );
}
