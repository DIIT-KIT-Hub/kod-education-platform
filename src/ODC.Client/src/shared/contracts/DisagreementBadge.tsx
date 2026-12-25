import { Trans } from "@lingui/react/macro";
import type { ContractDisagreementState } from "@/shared/api/schema";
import { Badge } from "@/shared/ui/Badge";

/**
 * Marks a contract whose parties disagree, or did. A contract without disagreements has no mark: that is the usual state.
 * @param props The state.
 * @returns The badge, or nothing.
 */
export function DisagreementBadge({ state }: { readonly state: ContractDisagreementState }) {
    switch (state) {
        case "Raised":
            return (
                <Badge tone="warning">
                    <Trans context="contract-disagreements">Є розбіжності</Trans>
                </Badge>
            );
        case "Settled":
            return (
                <Badge tone="outline">
                    <Trans context="contract-disagreements">Розбіжності врегульовано</Trans>
                </Badge>
            );
        default:
            return null;
    }
}
