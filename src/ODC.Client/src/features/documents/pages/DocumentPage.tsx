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
    Check,
    Download,
    Eye,
    FileText,
    FileX,
    Hourglass,
    Pencil,
    Send,
    ShieldAlert,
    Signature,
    Trash2,
    Undo2,
    Users,
    X,
    type LucideIcon,
} from "lucide-react";
import { useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto, DocumentSignerItemDto, SignerStatus } from "@/shared/api/schema";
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
import { Timeline, TimelineItem, type TimelineState } from "@/shared/ui/Timeline";
import { toast } from "@/shared/ui/Toast";
import { documentKeys, documentQuery, documentsApi, refreshDocuments } from "@/features/documents/api/documentsApi";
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

/** The marks of the signers of a parallel route, whose numbers would show an order that does not exist. */
const signerIcons: Record<SignerStatus, LucideIcon> = { Pending: Hourglass, Signed: Check, Rejected: X };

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
    const parallel = document.signingMode === "Parallel";
    const rejected = document.status === "Rejected";
    const refusal = document.signers.find((signer) => signer.status === "Rejected");
    const signedCount = document.signers.filter((signer) => signer.status === "Signed").length;
    const signersCount = document.signers.length;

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

    /**
     * Whether the document waits for this signer now: anyone who has not signed, or only the next one of a sequential route.
     * @param signer The signer.
     * @returns True on their turn.
     */
    const isTurnOf = (signer: DocumentSignerItemDto): boolean =>
        document.status === "InSigning" &&
        signer.status === "Pending" &&
        (parallel || !document.signers.some((other) => other.status === "Pending" && other.order < signer.order));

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
                            <Button icon={Signature} disabled={running !== null} onClick={() => setSigning(true)}>
                                {t`Підписати`}
                            </Button>
                        )}
                        {actions.canReject && (
                            <Button variant="secondary" icon={Ban} disabled={running !== null} onClick={() => setRejecting(true)}>
                                {t`Відмовити`}
                            </Button>
                        )}
                        {/* A refused document is corrected first: sending the same file again is the second choice. */}
                        {actions.canEdit && (
                            <ButtonLink to={`/documents/${document.id}/edit`} variant={rejected ? "primary" : "secondary"} icon={Pencil}>
                                {t`Редагувати`}
                            </ButtonLink>
                        )}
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
                                        t`Документ переміщено в архів. Він на вкладці «Архів».`,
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
                    <Card
                        title={t`Маршрут підписання`}
                        subtitle={
                            document.status === "Draft" || signersCount === 0
                                ? t(signingModeNames[document.signingMode])
                                : `${t(signingModeNames[document.signingMode])} · ${t`підписали ${signedCount} з ${signersCount}`}`
                        }
                    >
                        {signersCount === 0 ? (
                            <EmptyState
                                icon={Users}
                                title={t`Підписантів не додано`}
                                text={actions.canEdit ? t`Відредагуйте документ, щоб додати їх і надіслати його на підпис.` : undefined}
                            />
                        ) : (
                            <Timeline unordered={parallel}>
                                {document.signers.map((signer) => (
                                    <TimelineItem
                                        key={signer.userId}
                                        state={stateOf(signer)}
                                        marker={parallel ? <Icon icon={signerIcons[signer.status]} size="sm" /> : signer.order}
                                    >
                                        <PersonName name={signer.fullName} photoId={signer.photoId} meta={signer.position ?? undefined} />
                                        <span className={[layout.textSm, layout.muted].join(" ")}>
                                            {statusOf(signer)}
                                            {signer.decidedAt && ` · ${formatDateTime(signer.decidedAt)}`}
                                        </span>
                                        {/* While the document is rejected, the reason stands at the top of the card. */}
                                        {signer.comment && !rejected && (
                                            <Alert tone="outline" icon={Ban}>
                                                {signer.comment}
                                            </Alert>
                                        )}
                                    </TimelineItem>
                                ))}
                            </Timeline>
                        )}
                    </Card>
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

                    {document.signatures.length > 0 && (
                        <Card title={t`Підписи`} subtitle={t`Електронні підписи, накладені на документ`}>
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
                            {hasPermission(user, Permissions.signingUse) && (
                                <p className={[layout.textXs, layout.muted].join(" ")}>
                                    <Trans>
                                        Перевірити будь-який підпис можна на сторінці{" "}
                                        <Link className={layout.link} to="/signing/verify">
                                            «Перевірка підпису»
                                        </Link>
                                        .
                                    </Trans>
                                </p>
                            )}
                        </Card>
                    )}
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
