import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import type { CounterpartyRefDto } from "@/shared/api/schema";
import { documentQuery } from "@/features/documents/api/documentsApi";
import { leavesPartiesOut, partiesOf, protocolOf, type ProtocolKind } from "@/features/documents/lib/contractProtocol";
import type { RouteStages } from "@/features/documents/lib/route";

/**
 * What a new protocol of disagreements takes from its contract.
 */
export interface ProtocolStart {
    /** The contract. */
    readonly contractId: string;
    /** Its title. */
    readonly contractTitle: string;
    /** What the document is to it. */
    readonly kind: ProtocolKind;
    /** The title offered. */
    readonly title: string;
    /** The counterparties of the contract. */
    readonly counterparties: readonly CounterpartyRefDto[];
    /** The parties of its route. */
    readonly stages: RouteStages;
    /** Whether somebody of its route has to be added by hand. */
    readonly incomplete: boolean;
}

/**
 * Reads the contract a new document is a protocol to. A contract the person does not see leaves an ordinary new document.
 * @param params The parameters of the view.
 * @param isNew Whether the document is a new one.
 * @returns What the form starts with, once it is known.
 */
export function useProtocolStart(
    params: URLSearchParams,
    isNew: boolean,
): { readonly isPending: boolean; readonly start: ProtocolStart | null } {
    const { t } = useLingui();
    const protocol = isNew ? protocolOf(params) : null;
    const contract = useQuery({ ...documentQuery(protocol?.contractId ?? ""), enabled: protocol !== null });
    if (!protocol || !contract.data) {
        return { isPending: protocol !== null && contract.isPending, start: null };
    }

    const { title, registrationNumber, counterparties, stages } = contract.data;
    const number = registrationNumber ?? "";
    const disputes = protocol.kind === "DisagreementsTo";
    const numbered = disputes ? t`Протокол розбіжностей до договору № ${number}` : t`Протокол узгодження розбіжностей до договору № ${number}`;
    const plain = disputes ? t`Протокол розбіжностей до договору` : t`Протокол узгодження розбіжностей до договору`;
    return {
        isPending: false,
        start: {
            ...protocol,
            contractTitle: title,
            title: number ? numbered : plain,
            counterparties,
            stages: partiesOf(stages),
            incomplete: leavesPartiesOut(contract.data),
        },
    };
}
