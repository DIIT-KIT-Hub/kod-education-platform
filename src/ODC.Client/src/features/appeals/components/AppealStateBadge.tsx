import { useLingui } from "@lingui/react/macro";
import type { AppealState } from "@/shared/api/schema";
import { appealStateNames } from "@/shared/i18n/display";
import { Badge } from "@/shared/ui/Badge";
import { appealStateTones } from "@/features/appeals/lib/appeals";

/**
 * The state of an appeal.
 * @param props The state.
 * @returns The badge.
 */
export function AppealStateBadge({ state }: { readonly state: AppealState }) {
    const { t } = useLingui();
    return <Badge tone={appealStateTones[state]}>{t(appealStateNames[state])}</Badge>;
}
