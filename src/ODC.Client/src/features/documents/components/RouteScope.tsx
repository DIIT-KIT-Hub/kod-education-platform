import { useLingui } from "@lingui/react/macro";
import { Segmented } from "@/shared/ui/Segmented";

/**
 * Props of {@link RouteScope}.
 */
export interface RouteScopeProps {
    /** Whether the route is a base one of the organization. */
    readonly shared: boolean;
    /** Called with the choice. */
    readonly onChange: (shared: boolean) => void;
}

/**
 * Whom a saved route is for: the person alone, or everyone who creates documents in the organization. Shown only to
 * those who keep the base routes; anyone else saves routes for themselves and is not asked.
 * @param props The props.
 * @returns The choice.
 */
export function RouteScope({ shared, onChange }: RouteScopeProps) {
    const { t } = useLingui();
    return (
        <Segmented
            label={t`Для кого маршрут`}
            value={shared ? "shared" : "own"}
            onChange={(value) => onChange(value === "shared")}
            options={[
                { value: "own", label: t`Для себе`, hint: t`бачите лише Ви` },
                { value: "shared", label: t`Базовий`, hint: t`для всіх в організації` },
            ]}
        />
    );
}
