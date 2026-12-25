import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { ContractDisagreementState } from "@/shared/api/schema";

/** The states of the disagreements in the order of the filter. */
export const disagreementStates: readonly ContractDisagreementState[] = ["Raised", "Settled", "None"];

/** The longest note (matches ContractTerms.DisagreementNoteMaxLength on the server). */
export const disagreementNoteLimit = 500;

/**
 * The states of the disagreements as the filter offers them.
 */
export const disagreementStateNames: Record<ContractDisagreementState, MessageDescriptor> = {
    None: msg({ message: "Без розбіжностей", context: "contract-disagreements" }),
    Raised: msg({ message: "Не врегульовано", context: "contract-disagreements" }),
    Settled: msg({ message: "Врегульовано", context: "contract-disagreements" }),
};

/**
 * The states as a filter that is on reads by itself.
 */
export const disagreementFilterNames: Record<ContractDisagreementState, MessageDescriptor> = {
    None: msg({ message: "Без розбіжностей", context: "contract-disagreements" }),
    Raised: msg({ message: "Розбіжності не врегульовано", context: "contract-disagreements" }),
    Settled: msg({ message: "Розбіжності врегульовано", context: "contract-disagreements" }),
};
