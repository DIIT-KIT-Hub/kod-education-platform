import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useState } from "react";
import layout from "@/shared/styles/layout.module.css";
import { announcementOf, type MaintenanceMark } from "./phase";
import { useMaintenanceClock } from "./useMaintenance";

/**
 * Tells a screen reader, politely and once each, of the moments of a maintenance that matter: an hour, 15, 5 and 2 minutes
 * before the start, the start, and the end. Always in the page, since a live region that appears with its text is not read.
 * @returns The hidden live region.
 */
export function MaintenanceAnnouncer() {
    const { t } = useLingui();
    const { known, phase, minutesLeft, window } = useMaintenanceClock();
    const [mark, setMark] = useState<MaintenanceMark>({ known, phase, minutesLeft });
    const [text, setText] = useState("");

    /**
     * The words for the phase or for the minutes left before it.
     * @param before The phase before.
     * @returns The words.
     */
    function words(before: MaintenanceMark["phase"]): string {
        switch (phase) {
            case "Announced": {
                const minutes = minutesLeft ?? 0;
                return window?.mode === "Full"
                    ? t`Обслуговування кабінету почнеться через ${plural(minutes, { one: "# хвилину", few: "# хвилини", many: "# хвилин", other: "# хвилини" })}. Кабінет буде закрито: збережіть роботу.`
                    : t`Обслуговування кабінету почнеться через ${plural(minutes, { one: "# хвилину", few: "# хвилини", many: "# хвилин", other: "# хвилини" })}. Кабінет працюватиме лише на читання: збережіть роботу.`;
            }

            case "ReadOnly":
                return t`Почалося обслуговування. Кабінет працює лише на читання, зміни не зберігаються.`;
            case "Full":
                return t`Почалося обслуговування. Кабінет закрито.`;
            case "None":
                return before === "Announced"
                    ? t`Заплановане обслуговування скасовано.`
                    : t`Обслуговування завершено. Кабінет працює як завжди.`;
        }
    }

    if (mark.known !== known || mark.phase !== phase || mark.minutesLeft !== minutesLeft) {
        const now: MaintenanceMark = { known, phase, minutesLeft };
        setMark(now);
        if (announcementOf(mark, now)) {
            setText(words(mark.phase));
        }
    }

    return (
        <div role="status" className={layout.visuallyHidden}>
            {text}
        </div>
    );
}
