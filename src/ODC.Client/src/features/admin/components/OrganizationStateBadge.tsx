import { useLingui } from "@lingui/react/macro";
import type { OrganizationState } from "@/shared/api/schema";
import { organizationStateNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";

/**
 * Props of {@link OrganizationStateBadge}.
 */
export interface OrganizationStateBadgeProps {
    /** The state. */
    readonly state: OrganizationState;
    /** Whether its database has the latest schema (an active one without it answers no requests). */
    readonly isCurrent: boolean;
}

/**
 * The state of an organization (works, suspended, being created or deleted) and a warning when its database waits for
 * the migrations.
 * @param props The props.
 * @returns The badges.
 */
export function OrganizationStateBadge({ state, isCurrent }: OrganizationStateBadgeProps) {
    const { t, i18n } = useLingui();
    return (
        <span className={layout.row}>
            <Badge tone={state === "Active" ? "inverse" : state === "Suspended" ? "outline" : "dashed"}>
                {i18n._(organizationStateNames[state])}
            </Badge>
            {state === "Active" && !isCurrent && <Badge tone="danger">{t`База не оновлена`}</Badge>}
        </span>
    );
}
