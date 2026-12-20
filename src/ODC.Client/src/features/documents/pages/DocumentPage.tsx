import { zodResolver } from "@hookform/resolvers/zod";
import { apiUrl } from "@/shared/api/organization";
import { Trans, useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
    Archive,
    ArchiveRestore,
    ArrowLeft,
    BadgeCheck,
    Ban,
    Download,
    FileText,
    FileX,
    Pencil,
    Send,
    ShieldAlert,
    Signature,
    Trash2,
    Undo2,
    Users,
} from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto, DocumentSignerItemDto } from "@/shared/api/schema";
import {
    annulmentReasonNames,
    documentKindNames,
    documentStatusNames,
    packagingNames,
    signatureCheckNames,
    signerStatusNames,
    signingModeNames,
} from "@/shared/i18n/display";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { viewTarget } from "@/shared/lib/viewParams";
import { useCurrentUser } from "@/shared/session/session";
import { signatureName } from "@/shared/signing/formats";
import { SigningWizard } from "@/shared/signing/SigningWizard";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { Timeline, TimelineItem, type TimelineState } from "@/shared/ui/Timeline";
import { toast } from "@/shared/ui/Toast";
import { documentKeys, documentQuery, documentsApi } from "@/features/documents/api/documentsApi";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
import styles from "./documents.module.css";

/**
 * The kind of a file as people name it: its extension in capitals (PDF, DOCX).
 * @param fileName The file's name.
 * @returns The kind.
 */
function fileKind(fileName: string): string {
    return fileName.slice(fileName.lastIndexOf(".") + 1).toUpperCase();
}

/**
 * A document: its file and signed versions, details, signatures and the signing route, with the actions the user may
 * take (sign, reject, edit, submit, withdraw, archive, restore, delete).
 * @returns The page.
 */
export function DocumentPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    // A document that does not exist (or is not the user's) is the page's own state; other failures are a toast.
    const document = useQuery({ ...documentQuery(id), meta: { loadErrors: "refusal-is-content" } });

    if (document.isPending) {
        return <SkeletonPage />;
    }

    if (document.isError) {
        return (
            <>
                <PageHeader title={t`Документ`} breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Документ` }]} />
                {isRefusal(document.error) && (
                    <Card>
                        <EmptyState
                            icon={FileX}
                            title={t`Документ не знайдено`}
                            text={t`Документ не існує або у Вас немає до нього доступу.`}
                        >
                            <ButtonLink to="/documents" icon={ArrowLeft}>
                                {t`До реєстру`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return <DocumentView document={document.data} />;
}

/**
 * The loaded document.
 * @param props The document.
 * @returns The view.
 */
function DocumentView({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [signing, setSigning] = useState(false);
    const [signingBusy, setSigningBusy] = useState(false);
    const [signingRound, setSigningRound] = useState(0);
    const [rejecting, setRejecting] = useState(false);
    const actions = document.actions;
    const number = document.registrationNumber;
    const formerStatus = document.archivedFrom ? t(documentStatusNames[document.archivedFrom]) : undefined;

    /**
     * Runs a change after a confirmation, then reloads the document.
     * @param question The question.
     * @param change The call.
     * @param done The notification.
     * @param text What the change means, under the question.
     */
    async function change(question: string, change: () => Promise<unknown>, done: string, text?: string): Promise<void> {
        if (!(await confirm({ title: question, text }))) {
            return;
        }

        try {
            await change();
            await queryClient.invalidateQueries({ queryKey: documentKeys.all });
            toast(done);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes the document after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!(await confirm({ title: t`Видалити документ остаточно?`, confirmText: t`Видалити`, danger: true }))) {
            return;
        }

        try {
            await documentsApi.remove(document.id);
            queryClient.removeQueries({ queryKey: documentKeys.details(document.id) });
            await queryClient.invalidateQueries({ queryKey: documentKeys.all });
            toast(t`Документ видалено`);
            const registry = viewTarget(`/documents?scope=${document.author.id === user.id ? "Authored" : "Accessible"}`);
            await navigate(registry.to, { replace: true, state: registry.state });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Whether the document waits for this signer now: anyone who has not signed, or only the next one of a sequential route.
     * @param signer The signer.
     * @returns True on their turn.
     */
    const isTurnOf = (signer: DocumentSignerItemDto): boolean =>
        document.status === "InSigning" &&
        signer.status === "Pending" &&
        (document.signingMode === "Parallel" ||
            !document.signers.some((other) => other.status === "Pending" && other.order < signer.order));

    /**
     * The state of a signer on the timeline.
     * @param signer The signer.
     * @returns The state.
     */
    const stateOf = (signer: DocumentSignerItemDto): TimelineState =>
        signer.status === "Signed" ? "done" : signer.status === "Rejected" ? "failed" : isTurnOf(signer) ? "current" : "pending";

    /**
     * What a signer did, or what the document waits for from them.
     * @param signer The signer.
     * @returns The text.
     */
    const statusOf = (signer: DocumentSignerItemDto): string => {
        if (signer.status !== "Pending") {
            return t(signerStatusNames[signer.status]);
        }

        switch (document.status) {
            case "InSigning":
                return isTurnOf(signer) ? t`Очікується підпис` : t`Очікує своєї черги`;
            case "Draft":
                return t`Ще не надіслано`;
            default:
                return t`Не підписано`;
        }
    };

    return (
        <>
            <PageHeader
                title={document.title}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`№ ${number}` }]}
                actions={
                    <>
                        {actions.canSign && (
                            <Button icon={Signature} onClick={() => setSigning(true)}>
                                {t`Підписати`}
                            </Button>
                        )}
                        {actions.canReject && (
                            <Button variant="secondary" icon={Ban} onClick={() => setRejecting(true)}>
                                {t`Відмовити`}
                            </Button>
                        )}
                        {actions.canEdit && (
                            <ButtonLink to={`/documents/${document.id}/edit`} variant="secondary" icon={Pencil}>
                                {t`Редагувати`}
                            </ButtonLink>
                        )}
                        {actions.canSubmit && (
                            <Button
                                icon={Send}
                                onClick={() =>
                                    void change(
                                        t`Надіслати документ на підпис?`,
                                        () => documentsApi.setStatus(document.id, "InSigning"),
                                        t`Документ надіслано на підпис`,
                                    )
                                }
                            >
                                {t`Надіслати на підпис`}
                            </Button>
                        )}
                        {actions.canWithdraw && (
                            <Button
                                variant="secondary"
                                icon={Undo2}
                                onClick={() =>
                                    void change(
                                        t`Відкликати документ у чернетки?`,
                                        () => documentsApi.setStatus(document.id, "Draft"),
                                        t`Документ повернуто в чернетки`,
                                    )
                                }
                            >
                                {t`Відкликати`}
                            </Button>
                        )}
                        {actions.canArchive && (
                            <Button
                                variant="secondary"
                                icon={Archive}
                                onClick={() =>
                                    void change(
                                        t`Перемістити документ в архів?`,
                                        () => documentsApi.setStatus(document.id, "Archived"),
                                        t`Документ переміщено в архів`,
                                        t`Він залишиться лише у вкладці «Архів». Повернути його можна будь-коли.`,
                                    )
                                }
                            >
                                {t`В архів`}
                            </Button>
                        )}
                        {actions.canRestore && (
                            <Button
                                variant="secondary"
                                icon={ArchiveRestore}
                                onClick={() =>
                                    void change(
                                        t`Повернути документ з архіву?`,
                                        () => documentsApi.restore(document.id),
                                        t`Документ повернуто з архіву`,
                                        formerStatus && t`Документ знову матиме статус «${formerStatus}».`,
                                    )
                                }
                            >
                                {t`Повернути з архіву`}
                            </Button>
                        )}
                        {actions.canDelete && (
                            <Button variant="ghost" iconOnly icon={Trash2} onClick={() => void remove()}>
                                {t`Видалити`}
                            </Button>
                        )}
                    </>
                }
            >
                <div className={layout.cluster}>
                    <DocumentStatusBadge status={document.status} />
                    <Badge>{t(documentKindNames[document.kind])}</Badge>
                    <Badge tone="dashed">{t`№ ${number}`}</Badge>
                </div>
            </PageHeader>

            <div className={layout.split}>
                <div className={[layout.stackLg, layout.stagger].join(" ")}>
                    {actions.canSign && (
                        <Alert tone="inverse" icon={Signature} title={t`Документ очікує Вашого підпису`}>
                            {t`Перевірте файл і натисніть «Підписати». Ключ і пароль використовуються лише у Вашому браузері.`}
                        </Alert>
                    )}

                    {document.status === "Rejected" && actions.canEdit && (
                        <Alert tone="outline" icon={Ban} title={t`Документ відхилено`}>
                            {t`Причину вказано в маршруті підписання. Щоб виправити файл, реквізити чи маршрут, натисніть «Редагувати». Щоб надіслати документ без змін, натисніть «Надіслати на підпис». Хто вже підписав поточний файл, не підписуватиме його знову.`}
                        </Alert>
                    )}

                    <Card title={t`Файл документа`}>
                        <div className={styles.file}>
                            <span className={styles.fileIcon}>
                                <Icon icon={FileText} />
                            </span>
                            <span className={styles.fileText}>
                                <span className={styles.fileName}>{document.file.fileName}</span>
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {formatFileSize(document.file.size)} · {fileKind(document.file.fileName)}
                                </span>
                            </span>
                            <ButtonLink
                                href={apiUrl(`/api/v1/documents/${document.id}/file`)}
                                download=""
                                variant="secondary"
                                size="sm"
                                icon={Download}
                            >
                                {t`Завантажити`}
                            </ButtonLink>
                        </div>
                        <p className={styles.hash}>
                            SHA-256: <span className={layout.mono}>{document.file.sha256}</span>
                        </p>
                        {document.combinedSignatureId ? (
                            <div className={[styles.file, styles.signed].join(" ")}>
                                <span className={styles.fileIcon}>
                                    <Icon icon={BadgeCheck} />
                                </span>
                                <span className={styles.fileText}>
                                    <span className={styles.fileName}>{t`Документ з усіма підписами`}</span>
                                    <span
                                        className={[layout.textSm, layout.muted].join(" ")}
                                    >{t`Один файл, що містить документ і всі накладені підписи.`}</span>
                                </span>
                                <ButtonLink
                                    href={apiUrl(`/api/v1/documents/${document.id}/signatures/${document.combinedSignatureId}/file`)}
                                    download=""
                                    size="sm"
                                    icon={Download}
                                >
                                    {t`Завантажити`}
                                </ButtonLink>
                            </div>
                        ) : (
                            document.signatures.length > 0 && (
                                <p
                                    className={[layout.textSm, layout.muted].join(" ")}
                                >{t`Це оригінал без підписів. Підписані файли завантажуйте в розділі «Підписи».`}</p>
                            )
                        )}
                    </Card>

                    <Card title={t`Відомості`}>
                        <DescriptionList
                            items={[
                                [t`Реєстраційний номер`, number],
                                [t`Вид`, t(documentKindNames[document.kind])],
                                [
                                    t`Підрозділ`,
                                    <Link key="unit" className={layout.link} to={`/structure/${document.unit.id}`}>
                                        {document.unit.name}
                                    </Link>,
                                ],
                                [t`Автор`, <PersonName key="author" name={document.author.fullName} photoId={document.author.photoId} />],
                                [t`Порядок підписання`, t(signingModeNames[document.signingMode])],
                                [
                                    t`Підпис`,
                                    document.signature.format === "CAdES"
                                        ? `${signatureName("CAdES", document.signature.level)} · ${t(packagingNames[document.signature.packaging])}`
                                        : signatureName(document.signature.format, document.signature.level),
                                ],
                                [t`Створено`, formatDateTime(document.createdAt)],
                                [t`Надіслано на підпис`, formatDateTime(document.submittedAt)],
                                [document.status === "Rejected" ? t`Відхилено` : t`Завершено`, formatDateTime(document.completedAt)],
                                [t`Статус до архіву`, formerStatus],
                            ]}
                        />
                        {document.description && <p className={styles.description}>{document.description}</p>}
                    </Card>

                    <Card title={t`Підписи`} subtitle={t`Електронні підписи, накладені на документ`}>
                        {document.signatures.length === 0 ? (
                            <EmptyState icon={Signature} title={t`Підписів ще немає`} />
                        ) : (
                            <>
                                <ul className={styles.route}>
                                    {document.signatures.map((signature) => (
                                        <li key={signature.id} className={styles.file}>
                                            <span className={styles.signatureIcon}>
                                                <Icon icon={signature.check === "Server" ? BadgeCheck : ShieldAlert} />
                                            </span>
                                            <span className={styles.fileText}>
                                                <span className={styles.fileName}>{signature.certificate.subjectFullName}</span>
                                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                                    {signatureName(signature.format, signature.level)} ·{" "}
                                                    {t(packagingNames[signature.packaging])} · {formatDateTime(signature.signedAt)}
                                                </span>
                                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                                    {signature.certificate.issuerName} · {t`сертифікат №`}{" "}
                                                    <span className={layout.mono}>{signature.certificate.serialNumber}</span>
                                                    {signature.certificate.subjectTaxId && ` · ${signature.certificate.subjectTaxId}`}
                                                </span>
                                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                                    {t(signatureCheckNames[signature.check])}
                                                </span>
                                            </span>
                                            <ButtonLink
                                                href={apiUrl(`/api/v1/documents/${document.id}/signatures/${signature.id}/file`)}
                                                download=""
                                                variant="secondary"
                                                size="sm"
                                                icon={Download}
                                            >
                                                {document.combinedSignatureId
                                                    ? t`Версія після цього підпису`
                                                    : signature.format === "PAdES"
                                                      ? t`Підписаний PDF`
                                                      : t`Файл підпису`}
                                            </ButtonLink>
                                        </li>
                                    ))}
                                </ul>
                                <p className={[layout.textXs, layout.muted].join(" ")}>
                                    <Trans>
                                        Перевірити будь-який підпис можна на сторінці{" "}
                                        <Link className={layout.link} to="/signing/verify">
                                            «Перевірка підпису»
                                        </Link>
                                        .
                                    </Trans>
                                </p>
                            </>
                        )}
                    </Card>
                    {document.annulledSignatures.length > 0 && (
                        <Card
                            title={t`Анульовані підписи`}
                            subtitle={t`Підписи, які перестали діяти після змін документа. Їхні файли й підписані версії збережено.`}
                        >
                            <ul className={styles.route}>
                                {document.annulledSignatures.map((signature) => (
                                    <li key={signature.id} className={styles.file}>
                                        <span className={styles.signatureIcon}>
                                            <Icon icon={FileX} />
                                        </span>
                                        <span className={styles.fileText}>
                                            <span className={styles.fileName}>{signature.certificate.subjectFullName}</span>
                                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                                {signatureName(signature.format, signature.level)} · {formatDateTime(signature.signedAt)} ·{" "}
                                                {signature.signedFileName}
                                            </span>
                                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                                {t`Анульовано ${formatDateTime(signature.annulledAt)}: ${t(annulmentReasonNames[signature.reason])}`}
                                            </span>
                                        </span>
                                        <ButtonLink
                                            href={apiUrl(`/api/v1/documents/${document.id}/annulled-signatures/${signature.id}/document`)}
                                            download=""
                                            variant="secondary"
                                            size="sm"
                                            icon={Download}
                                        >
                                            {t`Підписана версія`}
                                        </ButtonLink>
                                        <ButtonLink
                                            href={apiUrl(`/api/v1/documents/${document.id}/annulled-signatures/${signature.id}/file`)}
                                            download=""
                                            variant="secondary"
                                            size="sm"
                                            icon={Download}
                                        >
                                            {t`Файл підпису`}
                                        </ButtonLink>
                                    </li>
                                ))}
                            </ul>
                        </Card>
                    )}
                </div>

                <Card title={t`Маршрут підписання`} subtitle={t(signingModeNames[document.signingMode])}>
                    {document.signers.length === 0 ? (
                        <EmptyState
                            icon={Users}
                            title={t`Підписантів не додано`}
                            text={actions.canEdit ? t`Відредагуйте документ, щоб додати їх і надіслати його на підпис.` : undefined}
                        />
                    ) : (
                        <Timeline>
                            {document.signers.map((signer) => (
                                <TimelineItem key={signer.userId} state={stateOf(signer)} marker={signer.order}>
                                    <PersonName name={signer.fullName} photoId={signer.photoId} meta={signer.position ?? undefined} />
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {statusOf(signer)}
                                        {signer.decidedAt && ` · ${formatDateTime(signer.decidedAt)}`}
                                    </span>
                                    {signer.comment && (
                                        <Alert tone="danger" icon={Ban}>
                                            {signer.comment}
                                        </Alert>
                                    )}
                                </TimelineItem>
                            ))}
                        </Timeline>
                    )}
                </Card>
            </div>

            {actions.canSign && (
                <Dialog
                    open={signing}
                    wide
                    locked={signingBusy}
                    onClose={() => setSigning(false)}
                    title={t`Підписання документа`}
                    description={`${t`№ ${number}`} · ${document.file.fileName}`}
                >
                    <SigningWizard
                        key={signingRound}
                        active={signing}
                        onBusyChange={setSigningBusy}
                        target={{
                            kind: "document",
                            documentId: document.id,
                            title: document.title,
                            fileName: document.file.fileName,
                            sha256: document.file.sha256,
                        }}
                        onSigned={() => {
                            toast(t`Документ підписано`);
                            void queryClient.invalidateQueries({ queryKey: documentKeys.all });
                            setTimeout(() => {
                                setSigning(false);
                                setSigningRound((value) => value + 1);
                            }, 1400);
                        }}
                    />
                </Dialog>
            )}

            {actions.canReject && (
                <RejectDialog
                    open={rejecting}
                    documentId={document.id}
                    onClose={() => setRejecting(false)}
                    onRejected={async () => {
                        setRejecting(false);
                        await queryClient.invalidateQueries({ queryKey: documentKeys.all });
                        toast(t`Відмову зафіксовано`);
                    }}
                />
            )}
        </>
    );
}

/**
 * Props of {@link RejectDialog}.
 */
interface RejectDialogProps {
    readonly open: boolean;
    readonly documentId: string;
    readonly onClose: () => void;
    readonly onRejected: () => Promise<void>;
}

/**
 * Asks for the reason of a refusal to sign.
 * @param props The props.
 * @returns The dialog.
 */
function RejectDialog({ open, documentId, onClose, onRejected }: RejectDialogProps) {
    const { t } = useLingui();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину відмови.`)
            .max(1000, t`Причина не може бути довшою за 1000 символів.`),
    });
    const { register, handleSubmit, formState, reset } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Sends the refusal.
     * @param values The form values.
     */
    async function reject(values: z.infer<typeof schema>): Promise<void> {
        try {
            await documentsApi.reject(documentId, values.reason);
            reset();
            await onRejected();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            title={t`Відмова в підписанні`}
            description={t`Автор побачить причину й зможе виправити документ.`}
        >
            <form className={layout.stack} noValidate onSubmit={handleSubmit(reject)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(control) => <Textarea {...control} {...register("reason")} maxLength={1000} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant="danger" icon={Ban} busy={formState.isSubmitting}>
                        {t`Відмовити`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
