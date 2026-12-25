import type { DocumentDetailsDto, DocumentLinkKind, DocumentStageDto } from "@/shared/api/schema";
import type { RouteMember, RouteStages } from "./route";

/** What a protocol made from the card of a contract is to it. */
export type ProtocolKind = Extract<DocumentLinkKind, "DisagreementsTo" | "SettlementTo">;

/**
 * The contract the address of the editor names, and what the new document is to it.
 * @param params The parameters of the view.
 * @returns The contract with the kind, or null for an ordinary document.
 */
export function protocolOf(params: URLSearchParams): { readonly contractId: string; readonly kind: ProtocolKind } | null {
    const disputed = params.get("disagreementsTo");
    if (disputed) {
        return { contractId: disputed, kind: "DisagreementsTo" };
    }

    const settled = params.get("settlementTo");
    return settled ? { contractId: settled, kind: "SettlementTo" } : null;
}

/**
 * The parties of a contract as the route of its protocol. Whoever has no account is left out, since the card does not tell how
 * to invite them; of a position or a group stays whoever acted for it. The conditions of the stages belong to the contract.
 * @param stages The stages of the contract.
 * @returns The stages of the protocol; one left empty goes away.
 */
export function partiesOf(stages: readonly DocumentStageDto[]): RouteStages {
    return stages
        .map((stage) =>
            stage.participants
                .filter(
                    ({ external, status, addressId, decidedAt }) =>
                        !external && status !== "Superseded" && (addressId === null || decidedAt !== null),
                )
                .map(
                    ({ userId, fullName, position, photoId, role }): RouteMember => ({
                        person: { id: userId, fullName, email: "", position, photoId },
                        role,
                        daysLimit: stage.daysLimit ?? undefined,
                    }),
                ),
        )
        .filter((stage) => stage.length > 0);
}

/**
 * Whether the route of a contract names somebody its protocol does not get by itself.
 * @param document The contract.
 * @returns True with a person without an account, or a position or a group nobody acted for.
 */
export function leavesPartiesOut(document: Pick<DocumentDetailsDto, "stages">): boolean {
    return document.stages.some(
        ({ participants, addressees }) =>
            participants.some(({ external }) => external !== null) ||
            addressees.some(({ id }) => !participants.some(({ addressId, decidedAt }) => addressId === id && decidedAt !== null)),
    );
}
