import { useLingui } from "@lingui/react/macro";
import type { ContractState } from "@/shared/api/schema";
import { Badge, type BadgeTone } from "@/shared/ui/Badge";
import { contractStateNames } from "./contractTerms";

/** The looks of the states: what asks for attention stands out. */
const tones: Record<ContractState, BadgeTone> = {
    Draft: "dashed",
    Active: "success",
    Expiring: "warning",
    Expired: "danger",
    Terminated: "outline",
    Completed: "neutral",
    Annulled: "outline",
};

/**
 * The state of a contract.
 * @param props The state.
 * @returns The badge.
 */
export function ContractStateBadge({ state }: { readonly state: ContractState }) {
    const { t } = useLingui();
    return <Badge tone={tones[state]}>{t(contractStateNames[state])}</Badge>;
}
