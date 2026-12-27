import { useLingui } from "@lingui/react/macro";
import { CalendarClock, TriangleAlert, X } from "lucide-react";
import { useState } from "react";
import type { MaintenanceWindowNoticeDto } from "@/shared/api/schema";
import { formatNearMoment } from "@/shared/i18n/format";
import { readPreference, writePreference } from "@/shared/lib/theme";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import styles from "./MaintenanceBanner.module.css";
import { isNear } from "./phase";
import { useMaintenanceClock } from "./useMaintenance";

/** Where this browser keeps which announcement the person has hidden. */
const hiddenKey = "odc-maintenance-hidden";

/**
 * Names an announcement: one with another time or another mode is news again.
 * @param window The window.
 * @returns The name.
 */
function nameOf(window: MaintenanceWindowNoticeDto): string {
    return [window.id, window.startsAt, window.mode].join("|");
}

/**
 * Tells of a planned or running maintenance above the content of a page. Far from the start it can be hidden; in the last
 * hour it counts the minutes and stays. It is no live region: `MaintenanceAnnouncer` tells a screen reader of the few moments
 * that matter.
 * @returns The banner, or null when there is nothing to tell.
 */
export function MaintenanceBanner() {
    const { t } = useLingui();
    const { phase, window, overrun, minutesLeft, state, now } = useMaintenanceClock();
    const [hidden, setHidden] = useState(() => readPreference(hiddenKey));

    const label = t`Обслуговування кабінету`;
    if (phase === "Announced" && window && minutesLeft !== null) {
        const closes = window.mode === "Full";
        if (isNear(minutesLeft)) {
            return (
                <section className={styles.banner} data-maintenance data-tone="warning" aria-label={label}>
                    <Icon icon={TriangleAlert} className={styles.icon} />
                    <div className={styles.text}>
                        <p>
                            {closes
                                ? t`Через ${minutesLeft} хв кабінет буде закрито на обслуговування. Збережіть роботу і завершіть підписання.`
                                : t`Через ${minutesLeft} хв кабінет перейде в режим лише читання. Збережіть роботу.`}
                        </p>
                        {window.message && <p>{window.message}</p>}
                    </div>
                </section>
            );
        }

        const name = nameOf(window);
        if (hidden === name) {
            return null;
        }

        const start = formatNearMoment(window.startsAt, now);
        const end = formatNearMoment(window.endsAt, new Date(window.startsAt));
        return (
            <section className={styles.banner} data-maintenance aria-label={label}>
                <Icon icon={CalendarClock} className={styles.icon} />
                <div className={styles.text}>
                    <p>
                        {closes
                            ? t`Заплановано обслуговування кабінету: ${start} – ${end}. У цей час кабінет буде недоступний.`
                            : t`Заплановано обслуговування кабінету: ${start} – ${end}. У цей час кабінет працюватиме лише на читання.`}
                    </p>
                    {window.message && <p>{window.message}</p>}
                </div>
                <Button
                    variant="ghost"
                    size="sm"
                    iconOnly
                    icon={X}
                    onClick={() => {
                        writePreference(hiddenKey, name);
                        setHidden(name);
                    }}
                >
                    {t`Сховати повідомлення`}
                </Button>
            </section>
        );
    }

    // Whoever works in spite of the maintenance reads of it in the strip.
    if ((phase !== "ReadOnly" && phase !== "Full") || state.bypass) {
        return null;
    }

    const until = window && !overrun ? formatNearMoment(window.endsAt, now) : null;
    return (
        <section className={styles.banner} data-maintenance data-tone="warning" aria-label={label}>
            <Icon icon={TriangleAlert} className={styles.icon} />
            <div className={styles.text}>
                {phase === "ReadOnly" ? (
                    <p>
                        {until
                            ? t`Триває обслуговування: кабінет працює лише на читання орієнтовно до ${until}. Зміни зараз не зберігаються.`
                            : t`Триває обслуговування: кабінет працює лише на читання. Зміни зараз не зберігаються.`}
                    </p>
                ) : (
                    <p>
                        {until
                            ? t`Кабінет на обслуговуванні орієнтовно до ${until}. Увійти можна, але працювати зараз можуть лише адміністратори платформи.`
                            : t`Кабінет на обслуговуванні. Увійти можна, але працювати зараз можуть лише адміністратори платформи.`}
                    </p>
                )}
                {overrun && <p>{t`Обслуговування триває довше, ніж планували. Вибачте за незручності.`}</p>}
                {window?.message && <p>{window.message}</p>}
            </div>
        </section>
    );
}
