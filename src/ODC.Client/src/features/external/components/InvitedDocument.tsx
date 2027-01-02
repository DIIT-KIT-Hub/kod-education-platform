import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BadgeCheck, CircleX, Download, Eye, Hourglass, RotateCw, ShieldAlert, Signature, SlidersHorizontal } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ExternalDocumentDto } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { readCheckedPdf } from "@/shared/pdf/checkedPdf";
import { previewKind } from "@/shared/preview/fileContent";
import { FilePreviewDialog } from "@/shared/preview/FilePreviewDialog";
import { internationalCertificate } from "@/shared/signing/certificates";
import { SigningCancelledError, SigningError } from "@/shared/signing/client";
import { DocumentNotSigned } from "@/shared/signing/documentSignature";
import { InternationalKeyAlert } from "@/shared/signing/InternationalKeyAlert";
import { KeyPanel, OwnerCard } from "@/shared/signing/KeyPanel";
import { AlgorithmField } from "@/shared/signing/SignatureChoice";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Disclosure } from "@/shared/ui/Disclosure";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { externalDocumentQuery, externalFileUrl, externalSignedFileUrl } from "@/features/external/api/externalSigningApi";
import { endsVisit, signInvited } from "@/features/external/lib/visit";
import { EuropeanDecision } from "./EuropeanDecision";
import type { VisitStepProps } from "./Identification";
import { PublicHeading } from "./PublicPage";
import { RefusalDialog } from "./RefusalDialog";

/**
 * Props of {@link InvitedDocument}.
 */
export interface InvitedDocumentProps extends VisitStepProps {
    /** Called once the person refused to sign. */
    readonly onRefused: () => void;
}

/**
 * The document of the invitation, once the person proved who they are: what it is, its file and the signature or the
 * refusal; after the signature, the signed file.
 * @param props The props.
 * @returns The step.
 */
export function InvitedDocument(props: InvitedDocumentProps) {
    const { t } = useLingui();
    const document = useQuery(externalDocumentQuery);

    /**
     * Reads the document again; a visit that is over ends the page.
     * @returns The failure, or null.
     */
    async function refresh(): Promise<Error | null> {
        const { error } = await document.refetch();
        if (endsVisit(error)) {
            props.onClosed();
        }

        return error;
    }

    if (document.data) {
        return <Content {...props} document={document.data} refreshing={document.isFetching} onChanged={refresh} />;
    }

    if (document.error) {
        return (
            <Card>
                <DocumentTitle>{t`Не вдалося відкрити документ`}</DocumentTitle>
                <EmptyState
                    page
                    icon={ShieldAlert}
                    title={t`Не вдалося відкрити документ`}
                    text={describeError(document.error, t`Спробуйте ще раз трохи пізніше.`)}
                >
                    <Button
                        icon={RotateCw}
                        busy={document.isFetching}
                        onClick={() => (endsVisit(document.error) ? props.onClosed() : void document.refetch())}
                    >
                        {t`Спробувати ще раз`}
                    </Button>
                </EmptyState>
            </Card>
        );
    }

    return (
        <>
            <PublicHeading title={t`Документ на підпис`} focus />
            <Card>
                <SkeletonText lines={6} />
            </Card>
        </>
    );
}

/**
 * Props of {@link Content}.
 */
interface ContentProps extends InvitedDocumentProps {
    /** The document. */
    readonly document: ExternalDocumentDto;
    /** Whether it is being read again. */
    readonly refreshing: boolean;
    /** Reads it again; answers with the failure, or null. */
    readonly onChanged: () => Promise<Error | null>;
}

/**
 * The loaded document.
 * @param props The props.
 * @returns The content.
 */
function Content({ document, refreshing, onChanged, ...step }: ContentProps) {
    const { t } = useLingui();
    const [reading, setReading] = useState(false);
    const number = document.registrationNumber;
    const signed = document.signedAt !== null;
    const isPdf = document.contentType === "application/pdf";
    const until = document.availableUntil ? formatDateTime(document.availableUntil) : "";

    /**
     * Looks whether the document waits for the person again.
     */
    async function check(): Promise<void> {
        const failure = await onChanged();
        if (failure) {
            toast(describeError(failure, t`Спробуйте ще раз трохи пізніше.`), { tone: "error" });
        }
    }

    return (
        <>
            <PublicHeading key={signed ? "signed" : "open"} title={signed ? t`Документ підписано` : t`Документ на підпис`} focus>
                {document.organization}
            </PublicHeading>

            {signed && (
                <Alert tone="inverse" icon={BadgeCheck} title={t`Ваш підпис збережено`}>
                    {until
                        ? t`Автор побачить Ваш підпис у кабінеті. Завантажте підписаний файл зараз: за цим запрошенням він доступний до ${until}.`
                        : t`Автор побачить Ваш підпис у кабінеті. Завантажте підписаний файл зараз.`}
                </Alert>
            )}

            <Card title={document.title}>
                <div className={layout.stack}>
                    <DescriptionList
                        items={[
                            [t`Організація`, document.organization],
                            [t`Автор`, document.authorName],
                            [t`Реєстраційний номер`, number],
                            [t`Надіслано`, document.sentAt ? formatDateTime(document.sentAt) : null],
                            [t`Запрошено`, document.signerName],
                            [t`Файл`, `${document.fileName} · ${formatFileSize(document.fileSize)}`],
                            [t`Уже підписали`, document.signatureCount],
                            [t`Запрошення діє до`, !signed && document.expiresAt ? formatDateTime(document.expiresAt) : null],
                        ]}
                    />
                    <div className={layout.cluster}>
                        {previewKind(document.fileName, isPdf) !== null && (
                            <Button variant={signed || step.owner ? "secondary" : "primary"} icon={Eye} onClick={() => setReading(true)}>
                                {t`Переглянути`}
                            </Button>
                        )}
                        <ButtonLink href={externalFileUrl} download="" variant="secondary" icon={Download}>
                            {t`Завантажити документ`}
                        </ButtonLink>
                        {signed && (
                            <ButtonLink href={externalSignedFileUrl} download="" icon={Download}>
                                {t`Завантажити підписаний файл`}
                            </ButtonLink>
                        )}
                    </div>
                </div>
                <FilePreviewDialog
                    open={reading}
                    onClose={() => setReading(false)}
                    fileName={document.fileName}
                    isPdf={isPdf}
                    downloadUrl={externalFileUrl}
                    load={(signal) => readCheckedPdf(externalFileUrl, document.fileSha256, signal)}
                />
            </Card>

            {!signed &&
                (document.canAct ? (
                    document.european ? (
                        <EuropeanDecision
                            presence={step.presence}
                            onChanged={onChanged}
                            onRefused={step.onRefused}
                            onClosed={step.onClosed}
                        />
                    ) : (
                        <Decision {...step} document={document} onChanged={onChanged} />
                    )
                ) : (
                    <Alert tone="outline" icon={Hourglass} title={t`Документ зараз не очікує Вашого підпису`}>
                        <p>{t`Автор міг повернути його на виправлення. Коли знову настане Ваша черга, надійде новий лист.`}</p>
                        <Button variant="secondary" icon={RotateCw} busy={refreshing} onClick={() => void check()}>
                            {t`Оновити`}
                        </Button>
                    </Alert>
                ))}
        </>
    );
}

/**
 * The signature or the refusal of an open document.
 * @param props The props.
 * @returns The card.
 */
function Decision({
    client,
    owner,
    onOwner,
    algorithm,
    onAlgorithm,
    onClosed,
    onRefused,
    presence,
    busy,
    onBusyChange,
    document,
    onChanged,
}: Omit<ContentProps, "refreshing">) {
    const { t } = useLingui();
    const [waiting, setWaiting] = useState(false);
    const [refusing, setRefusing] = useState(false);
    const international = Boolean(document.signature.international);
    const unsuitable = owner !== null && international && internationalCertificate(owner) === null;

    /**
     * Lets the key go.
     */
    function forget(): void {
        client.resetKey().catch(() => undefined);
        onOwner(null);
    }

    /**
     * Signs the document the person reviewed and stores the signature.
     */
    async function sign(): Promise<void> {
        onBusyChange(true);
        try {
            await signInvited(client, document, algorithm, presence, setWaiting, forget);
            if (await onChanged()) {
                // The page still shows the document as unsigned: without a word the person would sign it again.
                toast(t`Ваш підпис збережено, але сторінку не вдалося оновити. Оновіть її, щоб завантажити підписаний файл.`, {
                    tone: "error",
                });
            }
        } catch (failure) {
            if (endsVisit(failure)) {
                onClosed();
            } else if (!(failure instanceof SigningCancelledError)) {
                const own = failure instanceof SigningError || failure instanceof DocumentNotSigned;
                toast(describeError(failure, own ? failure.message : t`Не вдалося зберегти підпис. Спробуйте ще раз.`), { tone: "error" });
                await onChanged();
            }
        } finally {
            setWaiting(false);
            onBusyChange(false);
        }
    }

    return (
        <Card title={t`Ваш підпис`} subtitle={t`Прочитайте документ, перш ніж підписувати.`}>
            <div className={layout.stack}>
                {owner ? <OwnerCard owner={owner} busy={busy} onForget={forget} /> : <KeyPanel client={client} onRead={onOwner} />}
                {unsuitable && <InternationalKeyAlert />}
                {owner && !international && (
                    <Disclosure icon={SlidersHorizontal} title={t`Параметри підпису`}>
                        <AlgorithmField value={algorithm} onChange={onAlgorithm} />
                    </Disclosure>
                )}
                {waiting && (
                    <Alert icon={Hourglass} title={t`Зараз документ підписує інший підписант`}>
                        {t`Не закривайте сторінку: підписання продовжиться, щойно він завершить.`}
                    </Alert>
                )}
                <div className={layout.cluster}>
                    {owner && (
                        <Button icon={Signature} busy={busy} disabled={unsuitable} onClick={() => void sign()}>
                            {t`Підписати документ`}
                        </Button>
                    )}
                    <Button variant="dangerQuiet" icon={CircleX} disabled={busy} onClick={() => setRefusing(true)}>
                        {t`Відмовитися від підпису`}
                    </Button>
                </div>
            </div>
            <RefusalDialog open={refusing} onClose={() => setRefusing(false)} onRefused={onRefused} onClosed={onClosed} />
        </Card>
    );
}
