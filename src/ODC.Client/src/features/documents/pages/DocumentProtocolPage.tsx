import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import type { DocumentVerificationDto, SignatureEvidenceDto } from "@/shared/api/schema";
import { annulmentReasonNames, packagingNames, signatureCheckNames } from "@/shared/i18n/display";
import { formatDate, formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { useOrganization } from "@/shared/session/session";
import { signatureName } from "@/shared/signing/formats";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { documentVerificationQuery, orderVerificationProtocol } from "@/features/documents/api/documentVerificationApi";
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
import { timeSourceNames } from "@/features/documents/lib/verification";

/**
 * The verification protocol of a document's signatures: what the server checked in each of them when it received it, from
 * the facts the cabinet stored then. Nothing is verified again.
 * @returns The page.
 */
export function DocumentProtocolPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    const protocol = useQuery(documentVerificationQuery(id));

    if (protocol.isPending) {
        return <SkeletonPage />;
    }

    // A reload that merely failed keeps the paper.
    return protocol.data === undefined || isGone(protocol.error) ? (
        <PaperUnavailable title={t`Протокол перевірки`} error={protocol.error} />
    ) : (
        <Protocol documentId={id} protocol={protocol.data} />
    );
}

/**
 * The loaded protocol.
 * @param props The document and its protocol.
 * @returns The page.
 */
function Protocol({ documentId, protocol }: { readonly documentId: string; readonly protocol: DocumentVerificationDto }) {
    const { t } = useLingui();
    const organization = useOrganization();
    const prepared = formatDateTime(protocol.preparedAt);
    return (
        <PaperPage
            documentId={documentId}
            number={protocol.registrationNumber}
            title={t`Протокол перевірки`}
            pdf={`/api/v1/documents/${documentId}/protocol.pdf`}
            order={() => orderVerificationProtocol(documentId)}
            organization={organization?.name}
            lead={
                protocol.importedSignatures
                    ? t`Що сервер кабінету встановив під час останньої перевірки підписів. Протокол складено ${prepared}.`
                    : t`Що сервер кабінету встановив, коли отримав кожен підпис. Протокол складено ${prepared}, підписи повторно не перевірялися.`
            }
        >
            <PaperAnnulment annulledAt={protocol.annulledAt ?? null} actNumber={protocol.annulmentActNumber ?? null} />
            <PaperFacts
                facts={[
                    [t`Реєстраційний номер`, protocol.registrationNumber],
                    [t`Назва`, protocol.title],
                    [t`Додаток до документа №`, protocol.mainDocumentNumber],
                    [t`Профіль`, protocol.international ? t`для ЄС` : null],
                    [t`Файл`, protocol.file.fileName],
                    [t`Розмір файлу`, formatFileSize(protocol.file.size)],
                    ["SHA-256", protocol.file.sha256, true],
                ]}
            />

            {protocol.importedSignatures ? (
                <PaperImportedSignatures signatures={protocol.importedSignatures} />
            ) : (
                <PaperSection title={t`Підписи`}>
                    {protocol.signatures.length === 0 ? (
                        <p>{t`Чинних підписів немає.`}</p>
                    ) : (
                        <PaperBlocks>
                            {protocol.signatures.map((signature) => (
                                <Evidence key={signature.id} signature={signature} />
                            ))}
                        </PaperBlocks>
                    )}
                </PaperSection>
            )}

            {protocol.annulledSignatures.length > 0 && (
                <PaperSection title={t`Анульовані підписи`}>
                    <PaperBlocks>
                        {protocol.annulledSignatures.map((signature) => (
                            <Evidence key={signature.id} signature={signature} />
                        ))}
                    </PaperBlocks>
                </PaperSection>
            )}

            <PaperAnnexes annexes={protocol.annexes} />
        </PaperPage>
    );
}

/**
 * What the cabinet keeps of one signature.
 * @param props The signature.
 * @returns The block.
 */
function Evidence({ signature }: { readonly signature: SignatureEvidenceDto }) {
    const { t } = useLingui();
    const { certificate } = signature;
    const seal = signature.kind === "Seal";
    const organizationName = signature.organizationName ?? "";
    const from = formatDate(certificate.validFrom);
    const to = formatDate(certificate.validTo);
    const reason = signature.annulmentReason && t(annulmentReasonNames[signature.annulmentReason]);
    const annulled = signature.annulledAt && formatDateTime(signature.annulledAt);
    return (
        <PaperBlock title={seal ? t`Печатка організації «${organizationName}»` : signature.userName}>
            <PaperFacts
                facts={[
                    [t`Код ЄДРПОУ`, seal ? signature.organizationCode : null],
                    [t`Печатку наклав(ла)`, seal ? signature.userName : null],
                    [t`Анульовано`, annulled && `${annulled}: ${reason ?? ""}`],
                    [t`Діє за (заміщення)`, signature.actedFor],
                    [t`Результат перевірки`, t(signatureCheckNames[signature.check])],
                    [
                        signature.check === "Library" ? t`Отримано` : t`Отримано й перевірено`,
                        signature.receivedAt && formatDateTime(signature.receivedAt),
                    ],
                    [t`Час підписання`, formatDateTime(signature.signedAt)],
                    [t`Звідки відомий час`, t(timeSourceNames[signature.timeSource])],
                    [t`Власник сертифіката`, certificate.subjectFullName],
                    [t`Організація в сертифікаті`, certificate.subjectOrganization],
                    [t`Сертифікат видав`, certificate.issuerName],
                    [t`Серійний номер`, certificate.serialNumber, true],
                    [t`Строк дії сертифіката`, certificate.validFrom && certificate.validTo && `${from} — ${to}`],
                    [t`Рівень підпису`, signatureName(signature.format, signature.level)],
                    [t`Розміщення підпису`, t(packagingNames[signature.packaging])],
                    [t`SHA-256 підписаного файлу`, signature.signedFileSha256, true],
                ]}
            />
        </PaperBlock>
    );
}
