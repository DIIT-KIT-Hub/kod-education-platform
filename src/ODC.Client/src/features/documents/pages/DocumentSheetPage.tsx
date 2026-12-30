import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import type {
    DocumentDetailsDto,
    DocumentParticipantDto,
    DocumentVerificationCodeDto,
    ImportedSignatureDto,
    VerificationAnnexDto,
} from "@/shared/api/schema";
import { documentStatusNames, participantDecisionNames, participantRoleNames, signatureCheckNames } from "@/shared/i18n/display";
import { formatDate, formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { useOrganization } from "@/shared/session/session";
import { signatureName } from "@/shared/signing/formats";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { documentQuery } from "@/features/documents/api/documentsApi";
import {
    documentVerificationQuery,
    orderSignatureSheet,
    qrCodeUrl,
    verificationCodeQuery,
} from "@/features/documents/api/documentVerificationApi";
import { PaperAnnexes } from "@/features/documents/components/PaperAnnexes";
import { PaperImportedSignatures } from "@/features/documents/components/PaperImportedSignatures";
import {
    PaperAnnulment,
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
    // The protocol names the annexes with their files and the addresses they are verified at.
    const hasAnnexes = (document.data?.annexCount ?? 0) > 0;
    const isImported = document.data?.origin === "Imported";
    const needsProtocol = hasAnnexes || isImported;
    const protocol = useQuery({ ...documentVerificationQuery(id), enabled: needsProtocol });

    // The sheet waits for the code and the annexes: printed without them, the paper could not be verified.
    if (document.isPending || (document.isSuccess && (code.isPending || (needsProtocol && protocol.isPending)))) {
        return <SkeletonPage />;
    }

    // A reload that merely failed keeps the paper.
    return document.data === undefined || isGone(document.error) ? (
        <PaperUnavailable title={t`Аркуш підписів`} error={document.error} />
    ) : (
        <Sheet
            document={document.data}
            code={code.data}
            annexes={hasAnnexes ? protocol.data?.annexes : []}
            imported={isImported ? (protocol.data?.importedSignatures ?? null) : undefined}
        />
    );
}

/**
 * Props of {@link Sheet}.
 */
interface SheetProps {
    /** The document. */
    readonly document: DocumentDetailsDto;
    /** Its public code, absent when it could not be read. */
    readonly code: DocumentVerificationCodeDto | undefined;
    /** Its annexes, absent when they could not be read. */
    readonly annexes: readonly VerificationAnnexDto[] | undefined;
    /** The signatures of an imported document (null when they could not be read); absent for a document made here. */
    readonly imported: readonly ImportedSignatureDto[] | null | undefined;
}

/**
 * The loaded sheet.
 * @param props The props.
 * @returns The page.
 */
function Sheet({ document, code, annexes, imported }: SheetProps) {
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
            pdf={`/api/v1/documents/${document.id}/sheet.pdf`}
            order={() => orderSignatureSheet(document.id)}
            organization={organization?.name}
            lead={t`Додаток до паперової копії електронного документа`}
            tools={code && <VerificationCodeTools documentId={document.id} code={code} />}
        >
            <PaperAnnulment annulledAt={document.annulment?.annulledAt ?? null} actNumber={document.annulment?.actNumber ?? null} />
            <PaperFacts
                facts={[
                    [t`Реєстраційний номер`, document.registrationNumber],
                    [t`Назва`, document.title],
                    [t`Додаток до документа №`, document.mainDocument?.registrationNumber],
                    [t`Вид документа`, document.type.name],
                    [t`Дата реєстрації`, document.registeredOn && formatDate(document.registeredOn)],
                    // A number given at once is of the moment the document was created.
                    [
                        document.registeredOn || document.registrationNumber === null ? t`Створено` : t`Дата реєстрації`,
                        formatDateTime(document.createdAt),
                    ],
                    [t`Статус`, t(documentStatusNames[document.status])],
                    [t`Профіль`, document.signature.international ? t`для ЄС` : null],
                    [t`Файл`, document.file.fileName],
                    [t`Розмір файлу`, formatFileSize(document.file.size)],
                    ["SHA-256", document.file.sha256, true],
                ]}
            />

            {imported && <PaperImportedSignatures signatures={imported} />}
            {imported === null && (
                <PaperSection title={t`Підписи`}>
                    <p>{t`Не вдалося завантажити підписи. Оновіть сторінку, перш ніж друкувати аркуш.`}</p>
                </PaperSection>
            )}
            {imported === undefined && (
                <PaperSection title={t`Підписи`}>
                    {document.signatures.length === 0 && <p>{t`Документ ще ніхто не підписав.`}</p>}
                    {document.signatures.length > 0 && (
                        <PaperBlocks>
                            {document.signatures.map((signature) => {
                                const signer = people.get(signature.userId);
                                const seal = signature.kind === "Seal";
                                const organizationName = signature.organizationName ?? "";
                                return (
                                    <PaperBlock
                                        key={signature.id}
                                        title={seal ? t`Печатка організації «${organizationName}»` : signature.userName}
                                    >
                                        <PaperFacts
                                            facts={[
                                                [t`Код ЄДРПОУ`, seal ? signature.organizationCode : null],
                                                [t`Печатку наклав(ла)`, seal ? signature.userName : null],
                                                [t`Посада`, signer?.position],
                                                [t`Діє за (заміщення)`, signature.actedFor],
                                                [t`Роль`, t(participantRoleNames[signer?.role ?? (seal ? "Seal" : "Sign")])],
                                                [seal ? t`Час накладання` : t`Час підписання`, formatDateTime(signature.signedAt)],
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
            )}

            {decided.length > 0 && (
                <PaperSection title={t`Погодження та ознайомлення`}>
                    <PaperBlocks>
                        {decided.map((participant) => (
                            <Decision key={participant.userId} participant={participant} />
                        ))}
                    </PaperBlocks>
                </PaperSection>
            )}

            {annexes ? (
                <PaperAnnexes annexes={annexes} />
            ) : (
                <PaperSection title={t`Додатки`}>
                    <p>{t`Не вдалося завантажити перелік додатків. Оновіть сторінку, перш ніж друкувати аркуш.`}</p>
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
                            <p>{t`Щоб перевірити документ, відскануйте QR-код або відкрийте адресу:`}</p>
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
