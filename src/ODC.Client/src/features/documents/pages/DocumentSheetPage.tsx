import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "react-router";
import type { DocumentDetailsDto, DocumentParticipantDto, DocumentVerificationCodeDto } from "@/shared/api/schema";
import {
    documentStatusNames,
    participantDecisionNames,
    participantRoleNames,
    signatureCheckNames,
} from "@/shared/i18n/display";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { useOrganization } from "@/shared/session/session";
import { signatureName } from "@/shared/signing/formats";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { documentQuery } from "@/features/documents/api/documentsApi";
import { qrCodeUrl, verificationCodeQuery } from "@/features/documents/api/documentVerificationApi";
import {
    PaperBlock,
    PaperBlocks,
    PaperFacts,
    PaperPage,
    PaperSection,
    PaperUnavailable,
} from "@/features/documents/components/PaperPage";
import { VerificationCodeTools } from "@/features/documents/components/VerificationCodeTools";
import styles from "./DocumentSheetPage.module.css";

/**
 * The sheet of signatures of a document, made to be printed with its paper copy: the document, who signed, approved and
 * acknowledged it, and the QR code of its public verification. The signed file itself is never changed.
 * @returns The page.
 */
export function DocumentSheetPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    const document = useQuery({ ...documentQuery(id), meta: { loadErrors: "refusal-is-content" } });
    const code = useQuery(verificationCodeQuery(id));

    // The sheet waits for the code: printed without it, the paper could not be verified.
    if (document.isPending || (document.isSuccess && code.isPending)) {
        return <SkeletonPage />;
    }

    return document.isError ? (
        <PaperUnavailable title={t`Аркуш підписів`} error={document.error} />
    ) : (
        <Sheet document={document.data} code={code.data} />
    );
}

/**
 * The loaded sheet.
 * @param props The document and its public code (absent when it could not be read).
 * @returns The page.
 */
function Sheet({ document, code }: { readonly document: DocumentDetailsDto; readonly code: DocumentVerificationCodeDto | undefined }) {
    const { t } = useLingui();
    const organization = useOrganization();
    const participants = document.stages.flatMap((stage) => stage.participants);
    const people = new Map(participants.map((participant) => [participant.userId, participant]));
    const decided = participants.filter((participant) => participant.status === "Approved" || participant.status === "Acknowledged");
    const annulled = document.annulledSignatures.length;

    return (
        <PaperPage
            documentId={document.id}
            number={document.registrationNumber}
            title={t`Аркуш підписів`}
            organization={organization?.name}
            lead={t`Додаток до паперової копії електронного документа`}
            tools={code && <VerificationCodeTools documentId={document.id} code={code} />}
        >
            <PaperFacts
                facts={[
                    [t`Реєстраційний номер`, document.registrationNumber],
                    [t`Назва`, document.title],
                    [t`Вид документа`, document.type.name],
                    [t`Дата реєстрації`, formatDateTime(document.createdAt)],
                    [t`Статус`, t(documentStatusNames[document.status])],
                    [t`Файл`, document.file.fileName],
                    [t`Розмір файлу`, formatFileSize(document.file.size)],
                    ["SHA-256", document.file.sha256, true],
                ]}
            />

            <PaperSection title={t`Підписи`}>
                {document.signatures.length === 0 && <p>{t`Документ ще ніхто не підписав.`}</p>}
                {document.signatures.length > 0 && (
                    <PaperBlocks>
                        {document.signatures.map((signature) => {
                            const signer = people.get(signature.userId);
                            return (
                                <PaperBlock key={signature.id} title={signature.userName}>
                                    <PaperFacts
                                        facts={[
                                            [t`Посада`, signer?.position],
                                            [t`Діє за (заміщення)`, signature.actedFor],
                                            [t`Роль`, t(participantRoleNames[signer?.role ?? "Sign"])],
                                            [t`Час підписання`, formatDateTime(signature.signedAt)],
                                            [t`Сертифікат видав`, signature.certificate.issuerName],
                                            [t`Серійний номер`, signature.certificate.serialNumber, true],
                                            [t`Рівень підпису`, signatureName(signature.format, signature.level)],
                                            [t`Перевірка`, t(signatureCheckNames[signature.check])],
                                        ]}
                                    />
                                </PaperBlock>
                            );
                        })}
                    </PaperBlocks>
                )}
                {annulled > 0 && <p>{t`Анульовано підписів після змін документа: ${annulled}`}</p>}
            </PaperSection>

            {decided.length > 0 && (
                <PaperSection title={t`Погодження та ознайомлення`}>
                    <PaperBlocks>
                        {decided.map((participant) => (
                            <Decision key={participant.userId} participant={participant} />
                        ))}
                    </PaperBlocks>
                </PaperSection>
            )}

            <footer className={styles.verification}>
                {code?.address && (
                    <img
                        className={styles.qr}
                        src={qrCodeUrl(document.id, code.createdAt)}
                        alt={t`QR-код сторінки перевірки документа`}
                        width={136}
                        height={136}
                    />
                )}
                <div className={styles.explanation}>
                    {code?.address && (
                        <>
                            <p>{t`Щоб перевірити документ, скануйте QR-код або відкрийте адресу:`}</p>
                            <p className={styles.address}>{code.address}</p>
                        </>
                    )}
                    <p
                        className={styles.copy}
                    >{t`Цей папір — копія. Оригіналом є електронний документ із накладеними на нього електронними підписами.`}</p>
                </div>
            </footer>
        </PaperPage>
    );
}

/**
 * An approval or an acknowledgement on the sheet.
 * @param props The participant.
 * @returns The block.
 */
function Decision({ participant }: { readonly participant: DocumentParticipantDto }) {
    const { t } = useLingui();
    const { actedBy, status } = participant;
    return (
        <PaperBlock title={actedBy ?? participant.fullName}>
            <PaperFacts
                facts={[
                    [t`Діє за (заміщення)`, actedBy && participant.fullName],
                    [t`Посада`, actedBy ? null : participant.position],
                    [t`Рішення`, status === "Pending" ? null : t(participantDecisionNames[status])],
                    [t`Час рішення`, participant.decidedAt && formatDateTime(participant.decidedAt)],
                ]}
            />
        </PaperBlock>
    );
}
