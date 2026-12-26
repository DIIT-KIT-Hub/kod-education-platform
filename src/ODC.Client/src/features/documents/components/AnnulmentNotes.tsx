import { useLingui } from "@lingui/react/macro";
import { FileX2, Hourglass } from "lucide-react";
import { Link } from "react-router";
import type { DocumentDetailsDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import styles from "./annulment.module.css";

/**
 * What the card says of an annulment: that the document is no longer in force and why, that its parties are deciding, or that
 * it is itself the act that annuls another document.
 * @param props The document.
 * @returns The notes; nothing for a document no annulment concerns.
 */
export function AnnulmentNotes({ document }: { readonly document: DocumentDetailsDto }) {
    return (
        <>
            {document.annulment && <AnnulmentNote document={document} annulment={document.annulment} />}
            {document.annuls && <ActNote document={document} original={document.annuls} />}
        </>
    );
}

/**
 * The annulment of the document: done, or waiting for its parties.
 * @param props The document and its annulment.
 * @returns The note.
 */
function AnnulmentNote({
    document,
    annulment,
}: {
    readonly document: DocumentDetailsDto;
    readonly annulment: NonNullable<DocumentDetailsDto["annulment"]>;
}) {
    const { t } = useLingui();
    const { annulledAt, actId, actNumber, reason, agreed, parties } = annulment;
    // A document nobody had to sign is approved, and its parties approve the act too.
    const approved = (document.archivedFrom ?? document.status) === "Approved";
    const facts = (
        <>
            {reason && <p className={styles.reason}>{t`Причина: ${reason}`}</p>}
            {actId ? (
                <Link className={layout.link} to={`/documents/${actId}`}>
                    {actNumber ? t`Акт про анулювання № ${actNumber}` : t`Акт про анулювання`}
                </Link>
            ) : (
                actNumber && <p>{t`Акт про анулювання № ${actNumber}`}</p>
            )}
        </>
    );

    if (annulledAt) {
        const moment = formatDateTime(annulledAt);
        return (
            <Alert tone="danger" icon={FileX2} title={t`Документ анульовано за згодою сторін`}>
                <p>{document.mainDocument ? t`Не чинний з ${moment}, як і основний документ.` : t`Не чинний з ${moment}.`}</p>
                {facts}
            </Alert>
        );
    }

    return (
        <Alert
            tone="outline"
            icon={Hourglass}
            title={
                approved ? t`Триває анулювання: погодили ${agreed} з ${parties}` : t`Триває анулювання: підписали ${agreed} з ${parties}`
            }
        >
            <p>{t`Документ залишається чинним, доки згоду не дадуть усі сторони.`}</p>
            {facts}
        </Alert>
    );
}

/**
 * What the act of annulment is about and whether it took effect.
 * @param props The act and the document it annuls.
 * @returns The note.
 */
function ActNote({
    document,
    original,
}: {
    readonly document: DocumentDetailsDto;
    readonly original: NonNullable<DocumentDetailsDto["annuls"]>;
}) {
    const { t } = useLingui();
    const { id, registrationNumber: number, isAnnulled } = original;
    const refused = (document.archivedFrom ?? document.status) === "Rejected";

    /**
     * What the act means for the document now.
     * @returns The sentence.
     */
    function meaning(): string {
        if (isAnnulled) {
            return t`Усі сторони дали згоду, тому документ більше не чинний.`;
        }

        return refused
            ? t`Акт відхилили або відкликали, тому за ним документ не анульовано.`
            : t`Документ втратить чинність, щойно згоду дадуть усі сторони.`;
    }

    return (
        <Alert tone="outline" icon={FileX2} title={number ? t`Акт анулює документ № ${number}` : t`Акт про анулювання документа`}>
            <p>{meaning()}</p>
            {id && (
                <Link className={layout.link} to={`/documents/${id}`}>
                    {t`Відкрити документ, якого стосується акт`}
                </Link>
            )}
        </Alert>
    );
}
