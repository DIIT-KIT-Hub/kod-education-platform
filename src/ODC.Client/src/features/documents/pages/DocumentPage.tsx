import { zodResolver } from "@hookform/resolvers/zod";
import { apiUrl } from "@/shared/api/organization";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
    Archive,
    ArchiveRestore,
    ArrowLeft,
    BadgeCheck,
    Ban,
    Download,
    Eye,
    FileText,
    FileX,
    Pencil,
    Send,
    Signature,
    Trash2,
    Undo2,
} from "lucide-react";
import { useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto } from "@/shared/api/schema";
import { documentKindNames, documentStatusNames, packagingNames } from "@/shared/i18n/display";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { viewTarget } from "@/shared/lib/viewParams";
import { readCheckedPdf } from "@/shared/pdf/checkedPdf";
import { PdfDialog } from "@/shared/pdf/PdfDialog";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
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
import { Disclosure } from "@/shared/ui/Disclosure";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { documentKeys, documentQuery, documentsApi, refreshDocuments } from "@/features/documents/api/documentsApi";
import { AnnulledSignatures, DocumentRefusals, DocumentSignatures } from "@/features/documents/components/DocumentSignatures";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
import { SigningRoute } from "@/features/documents/components/SigningRoute";
import { DocumentComments } from "@/features/documents/components/DocumentComments";
import { DocumentHistory } from "@/features/documents/components/DocumentHistory";
import { DocumentViews } from "@/features/documents/components/DocumentViews";
import { useRecordedView } from "@/features/documents/hooks/useRecordedView";
import styles from "./documents.module.css";

/**
 * The kind of a file as people name it: its extension in capitals (PDF, DOCX).
 * @param fileName The file's name.
 * @returns The kind.
 */
function fileKind(fileName: string): string {
    return fileName.slice(fileName.lastIndexOf(".") + 1).toUpperCase();
}

/** A change of the document that is under way: its button is busy and the others wait. */
type RunningAction = "submit" | "withdraw" | "archive" | "restore" | "delete";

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
                                {t`До документів`}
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
    useRecordedView(document.id, document.author.id === user.id);
    const [reading, setReading] = useState(false);
    const [signing, setSigning] = useState(false);
    const [signingBusy, setSigningBusy] = useState(false);
    const [signingRound, setSigningRound] = useState(0);
    // The signature was stored: the window stays with the wizard's result until the person closes it.
    const [signed, setSigned] = useState(false);
    const [rejecting, setRejecting] = useState(false);
    const [running, setRunning] = useState<RunningAction | null>(null);
    // The same at once: a second click may come before the buttons are drawn as disabled.
    const underWay = useRef(false);
    const actions = document.actions;
    const fileUrl = apiUrl(`/api/v1/documents/${document.id}/file`);
    const number = document.registrationNumber;
    const formerStatus = document.archivedFrom ? t(documentStatusNames[document.archivedFrom]) : undefined;
    const rejected = document.status === "Rejected";
    const refusal = document.signers.find((signer) => signer.status === "Rejected");

    /**
     * Runs a change unless one is under way, and reports its failure.
     * @param action The change.
     * @param work What it does.
     */
    async function run(action: RunningAction, work: () => Promise<void>): Promise<void> {
        if (underWay.current) {
            return;
        }

        underWay.current = true;
        setRunning(action);
        try {
            await work();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            underWay.current = false;
            setRunning(null);
        }
    }

    /**
     * Changes the state of the document, then reads it again.
     * @param action The change.
     * @param call The call.
     * @param done The notification.
     */
    async function change(action: RunningAction, call: () => Promise<unknown>, done: string): Promise<void> {
        await run(action, async () => {
            await call();
            await refreshDocuments(queryClient);
            toast(done);
        });
    }

    /**
     * Takes the document back from its signers after a confirmation.
     */
    async function withdraw(): Promise<void> {
        const agreed = await confirm({
            title: t`Відкликати документ?`,
            text: t`Підписанти більше не бачитимуть його серед документів на підпис. Після змін надішліть документ знову.`,
            confirmText: t`Відкликати`,
        });
        if (agreed) {
            await change("withdraw", () => documentsApi.setStatus(document.id, "Draft"), t`Документ повернуто в чернетки`);
        }
    }

    /**
     * Deletes the document after a confirmation and leaves its card.
     */
    async function remove(): Promise<void> {
        const agreed = await confirm({
            title: t`Видалити документ?`,
            text: t`Документ і його файл буде видалено. Відновити їх не можна.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        await run("delete", async () => {
            await documentsApi.remove(document.id);
            queryClient.removeQueries({ queryKey: documentKeys.details(document.id) });
            await refreshDocuments(queryClient);
            toast(t`Документ видалено`);
            const registry = viewTarget(`/documents?scope=${document.author.id === user.id ? "Authored" : "Accessible"}`);
            await navigate(registry.to, { replace: true, state: registry.state });
        });
    }

    /**
     * Closes the signing window. After a signature the next opening starts with a fresh wizard.
     */
    function closeSigning(): void {
        setSigning(false);
        if (signed) {
            setSigned(false);
            setSigningRound((value) => value + 1);
        }
    }

    const editButton = actions.canEdit && (
        <ButtonLink to={`/documents/${document.id}/edit`} variant={rejected ? "primary" : "secondary"} icon={Pencil}>
            {t`Редагувати`}
        </ButtonLink>
    );

    return (
        <>
            <PageHeader
                title={document.title}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`№ ${number}` }]}
                actions={
                    <>
                        {actions.canSign && (
                            <Button icon={Signature} disabled={running !== null} onClick={() => setSigning(true)}>
                                {t`Підписати`}
                            </Button>
                        )}
                        {actions.canReject && (
                            <Button variant="secondary" icon={Ban} disabled={running !== null} onClick={() => setRejecting(true)}>
                                {t`Відмовити`}
                            </Button>
                        )}
                        {/* The next step leads: a draft is sent, a refused document is corrected first (the same file again is the second choice). */}
                        {rejected && editButton}
                        {actions.canSubmit && (
                            <Button
                                variant={rejected ? "secondary" : "primary"}
                                icon={Send}
                                busy={running === "submit"}
                                disabled={running !== null}
                                onClick={() =>
                                    void change(
                                        "submit",
                                        () => documentsApi.setStatus(document.id, "InSigning"),
                                        t`Документ надіслано на підпис`,
                                    )
                                }
                            >
                                {t`Надіслати на підпис`}
                            </Button>
                        )}
                        {!rejected && editButton}
                        {actions.canWithdraw && (
                            <Button
                                variant="secondary"
                                icon={Undo2}
                                busy={running === "withdraw"}
                                disabled={running !== null}
                                onClick={() => void withdraw()}
                            >
                                {t`Відкликати`}
                            </Button>
                        )}
                        {actions.canArchive && (
                            <Button
                                variant="secondary"
                                icon={Archive}
                                busy={running === "archive"}
                                disabled={running !== null}
                                onClick={() =>
                                    void change(
                                        "archive",
                                        () => documentsApi.setStatus(document.id, "Archived"),
                                        t`Документ в архіві. Знайти й повернути його можна на вкладці «Архів».`,
                                    )
                                }
                            >
                                {t`Перемістити в архів`}
                            </Button>
                        )}
                        {actions.canRestore && (
                            <Button
                                variant="secondary"
                                icon={ArchiveRestore}
                                busy={running === "restore"}
                                disabled={running !== null}
                                onClick={() =>
                                    void change("restore", () => documentsApi.restore(document.id), t`Документ повернуто з архіву`)
                                }
                            >
                                {t`Повернути з архіву`}
                            </Button>
                        )}
                        {actions.canDelete && (
                            <Button
                                variant="dangerQuiet"
                                icon={Trash2}
                                busy={running === "delete"}
                                disabled={running !== null}
                                onClick={() => void remove()}
                            >
                                {t`Видалити`}
                            </Button>
                        )}
                    </>
                }
            >
                <div className={layout.cluster}>
                    <DocumentStatusBadge status={document.status} />
                    <Badge>{t(documentKindNames[document.kind])}</Badge>
                </div>
            </PageHeader>

            <div className={styles.card}>
                <div className={[layout.stackLg, layout.stagger].join(" ")}>
                    {actions.canSign && (
                        <Alert tone="inverse" icon={Signature} title={t`Документ очікує Вашого підпису`}>
                            {t`Перевірте файл і натисніть «Підписати». Ключ і пароль використовуються лише у Вашому браузері.`}
                        </Alert>
                    )}

                    {rejected && (
                        <Alert tone="danger" icon={Ban} title={t`Документ відхилено`}>
                            {refusal && (
                                <p className={styles.refusal}>
                                    {refusal.comment ? `${refusal.fullName}: ${refusal.comment}` : refusal.fullName}
                                </p>
                            )}
                            {actions.canEdit && (
                                <p>{t`Виправте документ або надішліть його без змін. Хто вже підписав цей файл, не підписуватиме знову.`}</p>
                            )}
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
                            <span className={styles.fileActions}>
                                {document.file.isPdf && (
                                    <Button variant="secondary" size="sm" icon={Eye} onClick={() => setReading(true)}>
                                        {t`Переглянути`}
                                    </Button>
                                )}
                                <ButtonLink href={fileUrl} download="" variant="secondary" size="sm" icon={Download}>
                                    {t`Завантажити`}
                                </ButtonLink>
                            </span>
                        </div>
                        <PdfDialog
                            open={reading}
                            onClose={() => setReading(false)}
                            fileName={document.file.fileName}
                            downloadUrl={fileUrl}
                            load={(signal) => readCheckedPdf(fileUrl, document.file.sha256, signal)}
                        />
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
                </div>

                <div className={styles.cardRoute}>
                    <SigningRoute document={document} />
                </div>

                <div className={[layout.stackLg, layout.stagger].join(" ")}>
                    <Card title={t`Відомості`}>
                        <DescriptionList
                            items={[
                                [t`Реєстраційний номер`, number],
                                [
                                    t`Підрозділ`,
                                    hasPermission(user, Permissions.structureView) ? (
                                        <Link key="unit" className={layout.link} to={`/structure/${document.unit.id}`}>
                                            {document.unit.name}
                                        </Link>
                                    ) : (
                                        document.unit.name
                                    ),
                                ],
                                [t`Автор`, <PersonName key="author" name={document.author.fullName} photoId={document.author.photoId} />],
                                [t`Створено`, formatDateTime(document.createdAt)],
                                [t`Надіслано на підпис`, document.submittedAt && formatDateTime(document.submittedAt)],
                                [rejected ? t`Відхилено` : t`Завершено`, document.completedAt && formatDateTime(document.completedAt)],
                                [t`Статус до архіву`, formerStatus],
                            ]}
                        />
                        {document.description && <p className={styles.description}>{document.description}</p>}
                        <Disclosure title={t`Технічні відомості`}>
                            <DescriptionList
                                items={[
                                    [
                                        t`Підпис`,
                                        document.signature.format === "CAdES"
                                            ? `${signatureName("CAdES", document.signature.level)} · ${t(packagingNames[document.signature.packaging])}`
                                            : signatureName(document.signature.format, document.signature.level),
                                    ],
                                    [
                                        "SHA-256",
                                        <span key="hash" className={[layout.mono, styles.hash].join(" ")}>
                                            {document.file.sha256}
                                        </span>,
                                    ],
                                ]}
                            />
                        </Disclosure>
                    </Card>
                </div>

                {document.signatures.length + document.annulledSignatures.length + document.refusals.length > 0 && (
                    <div className={[styles.cardWide, layout.stackLg].join(" ")}>
                        {document.signatures.length > 0 && <DocumentSignatures document={document} />}
                        {document.annulledSignatures.length > 0 && <AnnulledSignatures document={document} />}
                        {document.refusals.length > 0 && <DocumentRefusals document={document} />}
                    </div>
                )}

                <div className={[styles.cardWide, layout.stackLg].join(" ")}>
                    <DocumentComments documentId={document.id} />
                    <DocumentHistory documentId={document.id} />
                    <DocumentViews documentId={document.id} />
                </div>
            </div>

            {/* The window outlives the right to sign, which the signature ends: its result stays until it is closed. */}
            {(actions.canSign || signing) && (
                <Dialog
                    open={signing}
                    wide
                    locked={signingBusy}
                    onClose={closeSigning}
                    title={t`Підписання документа`}
                    description={`${t`№ ${number}`} · ${document.file.fileName}`}
                    actions={
                        signed && (
                            <>
                                <ButtonLink to="/documents?scope=AwaitingMe" variant="secondary">
                                    {t`До документів на підпис`}
                                </ButtonLink>
                                <Button onClick={closeSigning}>{t`Готово`}</Button>
                            </>
                        )
                    }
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
                            isPdf: document.file.isPdf,
                        }}
                        onSigned={() => {
                            setSigned(true);
                            void refreshDocuments(queryClient);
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
                        await refreshDocuments(queryClient);
                        toast(t`Документ відхилено`);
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
            title={t`Відмовити в підписанні?`}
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
