import { useLingui } from "@lingui/react/macro";
import type { OrganizationCreationStep, OrganizationState } from "@/shared/api/schema";
import { organizationCreationStepNames, organizationStateNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { deletionWaits } from "@/features/admin/api/adminApi";

/**
 * Props of {@link OrganizationStateBadge}.
 */
export interface OrganizationStateBadgeProps {
    /** The state. */
    readonly state: OrganizationState;
    /** Whether its database has the latest schema (an active one without it answers no requests). */
    readonly isCurrent: boolean;
    /** How far its creation has come while it is being created in the background. */
    readonly step?: OrganizationCreationStep | null;
    /** When its decided deletion is carried out. */
    readonly deleteAfter: string | null;
}

/**
 * The state of an organization (works, suspended, being created or deleted, or its deletion decided), the step of a creation under way and a
 * warning when its database waits for the migrations.
 * @param props The props.
 * @returns The badges.
 */
export function OrganizationStateBadge({ state, isCurrent, step = null, deleteAfter }: OrganizationStateBadgeProps) {
    const { t, i18n } = useLingui();
    return (
        <span className={layout.row}>
            <Badge tone={state === "Active" ? "outline" : state === "Suspended" ? "warning" : "dashed"}>
                {deletionWaits({ state, deleteAfter }) ? t`Видалення призначено` : i18n._(organizationStateNames[state])}
            </Badge>
            {state === "Creating" && step !== null && <Badge tone="outline">{i18n._(organizationCreationStepNames[step])}</Badge>}
            {state === "Active" && !isCurrent && <Badge tone="danger">{t`База не оновлена`}</Badge>}
        </span>
    );
}
