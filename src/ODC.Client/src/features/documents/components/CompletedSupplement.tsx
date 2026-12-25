import { useQuery } from "@tanstack/react-query";
import type { DocumentDetailsDto } from "@/shared/api/schema";
import { SupplementNotice } from "@/shared/contracts/SupplementNotice";
import { documentLinksQuery } from "@/features/documents/api/documentTypesApi";

/**
 * On the card of a completed document made as a supplementary agreement: offers whoever may do it to carry its changes over to
 * the terms of the contract.
 * @param props The document.
 * @returns The notices; nothing for any other document.
 */
export function CompletedSupplement({ document }: { readonly document: DocumentDetailsDto }) {
    const completed = document.status === "Signed" || document.status === "Approved";
    const links = useQuery({ ...documentLinksQuery(document.id), enabled: completed });
    const contracts = completed ? (links.data?.items ?? []).filter((link) => link.kind === "SupplementTo" && !link.isIncoming) : [];
    return (
        <>
            {contracts.map((link) => (
                <SupplementNotice key={link.id} supplementId={document.id} contractId={link.documentId} />
            ))}
        </>
    );
}
