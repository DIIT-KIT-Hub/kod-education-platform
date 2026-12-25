import { useLingui } from "@lingui/react/macro";
import layout from "@/shared/styles/layout.module.css";

/**
 * Tells that a route saved for oneself keeps no conditions, before they are gone.
 * @returns The line.
 */
export function OwnRouteNote() {
    const { t } = useLingui();
    return (
        <p className={[layout.textSm, layout.muted].join(" ")} role="status">
            {t`Умови етапів зберігає лише базовий маршрут. У Вашому власному ці етапи будуть завжди.`}
        </p>
    );
}
