import { useLingui } from "@lingui/react/macro";
import { momentsOf, momentText, untilText, type PlanForm } from "@/features/admin/lib/maintenance";
import type { MaintenanceWindowDto } from "@/features/admin/api/maintenanceApi";
import layout from "@/shared/styles/layout.module.css";

/**
 * Props of {@link PlanSummary}.
 */
export interface PlanSummaryProps {
    /** The id, for the button this text describes. */
    readonly id: string;
    /** The values of the form. */
    readonly form: PlanForm;
    /** The window being changed; null for a new one. */
    readonly base: MaintenanceWindowDto | null;
    /** The server's time. */
    readonly now: Date;
}

/**
 * What the plan means for people, in words: when the cabinet closes and how, who is told and who opens it again.
 * @param props The props.
 * @returns The sentences.
 */
export function PlanSummary({ id, form, base, now }: PlanSummaryProps) {
    const { t } = useLingui();
    const { begun, start, end, announced } = momentsOf(form, base, now);
    if (start === null || end === null || end <= start) {
        return (
            <p id={id} className={layout.muted}>
                {t`Вкажіть початок і кінець: тут з'явиться, що й коли побачать люди.`}
            </p>
        );
    }

    const isFull = form.mode === "Full";
    const from = momentText(start, now);
    const shownEnd = untilText(end, begun || form.start === "now" ? now : start, now);
    // The planned end is an estimate unless the window ends by the clock.
    const until = form.endsAutomatically ? shownEnd : `~${shownEnd}`;
    const isTold = begun || (base !== null && Date.parse(base.announcedFrom) <= now.getTime());

    /**
     * What the cabinet does and when.
     * @returns The sentence.
     */
    function effect(): string {
        if (begun) {
            return isFull ? t`До ${until} кабінет буде закрито.` : t`До ${until} кабінет працюватиме лише на читання.`;
        }

        if (form.start === "now") {
            return isFull
                ? t`Відразу після збереження й до ${until} кабінет буде закрито.`
                : t`Відразу після збереження й до ${until} кабінет працюватиме лише на читання.`;
        }

        return isFull ? t`Із ${from} до ${until} кабінет буде закрито.` : t`Із ${from} до ${until} кабінет працюватиме лише на читання.`;
    }

    /**
     * Since when people are told.
     * @returns The sentence; nothing when there is no time to tell them in, or it is not named yet.
     */
    function warning(): string | null {
        if (begun || form.start === "now" || announced === null) {
            return null;
        }

        if (announced > now) {
            const since = momentText(announced, now);
            return t`Попередження побачать усі з ${since}.`;
        }

        return isTold ? t`Попередження вже бачать усі.` : t`Попередження всі побачать відразу після збереження.`;
    }

    return (
        <div id={id} className={layout.stackSm}>
            <p className={layout.strong}>{effect()}</p>
            {warning() && <p>{warning()}</p>}
            <p className={layout.muted}>
                {form.endsAutomatically
                    ? t`У плановий час обслуговування завершиться автоматично.`
                    : t`Обслуговування триватиме, доки його не завершить адміністратор або оператор, навіть якщо плановий час мине.`}
            </p>
        </div>
    );
}
