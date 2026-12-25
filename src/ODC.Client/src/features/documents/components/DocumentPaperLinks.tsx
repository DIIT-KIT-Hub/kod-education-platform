import { useLingui } from "@lingui/react/macro";
import { FileCheck, Printer } from "lucide-react";
import type { DocumentDetailsDto } from "@/shared/api/schema";
import { ButtonLink } from "@/shared/ui/Button";

/**
 * The way from the card to the sheet of signatures, once somebody has signed, approved or acknowledged the document.
 * @param props The document.
 * @returns The link, or nothing while the sheet would be empty.
 */
export function SignatureSheetLink({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();
    const decided = document.stages.some((stage) =>
        stage.participants.some((participant) => participant.status === "Approved" || participant.status === "Acknowledged"),
    );
    if (document.signatures.length === 0 && !decided && document.origin !== "Imported") {
        return null;
    }

    return (
        <ButtonLink to={`/documents/${document.id}/sheet`} variant="secondary" icon={Printer}>
            {t`Аркуш підписів`}
        </ButtonLink>
    );
}

/**
 * The way from the signatures of the card to their verification protocol.
 * @param props The document's identifier.
 * @returns The link.
 */
export function VerificationProtocolLink({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    return (
        <ButtonLink to={`/documents/${documentId}/protocol`} variant="secondary" size="sm" icon={FileCheck}>
            {t`Протокол перевірки`}
        </ButtonLink>
    );
}
