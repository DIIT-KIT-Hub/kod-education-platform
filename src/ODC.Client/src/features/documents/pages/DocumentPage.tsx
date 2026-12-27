import { apiUrl } from "@/shared/api/organization";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
    Archive,
    ArchiveRestore,
    ArrowLeft,
    Award,
    BadgeCheck,
    Ban,
    BookOpenCheck,
    Download,
    Eye,
    FileText,
    FileX,
    Pencil,
    Send,
    Signature,
    Stamp,
    Trash2,
    Undo2,
} from "lucide-react";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { isGone, isRefusal } from "@/shared/api/loadErrors";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto } from "@/shared/api/schema";
import { ContractCard } from "@/shared/contracts/ContractCard";
import { documentStatusNames, numberLabel, packagingNames } from "@/shared/i18n/display";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { finallyDo } from "@/shared/lib/finallyDo";
import { insideQuotes } from "@/shared/lib/quotes";
import { viewTarget } from "@/shared/lib/viewParams";
import { readCheckedPdf } from "@/shared/pdf/checkedPdf";
import { previewKind } from "@/shared/preview/fileContent";
import { FilePreviewDialog } from "@/shared/preview/FilePreviewDialog";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { signatureName } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Dialog } from "@/shared/ui/Dialog";
import { Disclosure } from "@/shared/ui/Disclosure";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonList, SkeletonPage } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { annexesQuery } from "@/features/documents/api/annexesApi";
import { documentQuery, documentsApi, refreshAfterDeletion, refreshDocuments } from "@/features/documents/api/documentsApi";
import { ActingForNotice } from "@/features/documents/components/ActingForNotice";
import { AnnulDocument } from "@/features/documents/components/AnnulDocument";
import { AnnulmentNotes } from "@/features/documents/components/AnnulmentNotes";
import { AnnulledSignatures, DocumentRefusals, DocumentSignatures } from "@/features/documents/components/DocumentSignatures";
import { DecisionDialog } from "@/features/documents/components/DecisionDialog";
import { DocumentAcquaintance } from "@/features/documents/components/DocumentAcquaintance";
import { DocumentAnnexes } from "@/features/documents/components/DocumentAnnexes";
import { CompletedSupplement } from "@/features/documents/components/CompletedSupplement";
import { SignatureSheetLink } from "@/features/documents/components/DocumentPaperLinks";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
import { SigningRoute } from "@/features/documents/components/SigningRoute";
import { DocumentCase } from "@/features/documents/components/DocumentCase";
import { LongTermCopies } from "@/features/documents/components/LongTermCopies";
import { DocumentChecks } from "@/features/documents/components/DocumentChecks";
import { DocumentComments } from "@/features/documents/components/DocumentComments";
import { DocumentCounterparties } from "@/features/documents/components/DocumentCounterparties";
import { DocumentHistory } from "@/features/documents/components/DocumentHistory";
import { DocumentLinks } from "@/features/documents/components/DocumentLinks";
import { DocumentOwnDetails } from "@/features/documents/components/DocumentOwnDetails";
import { DocumentRegistration } from "@/features/documents/components/DocumentRegistration";
import { DocumentResolutions } from "@/features/documents/components/DocumentResolutions";
import { DocumentViews } from "@/features/documents/components/DocumentViews";
import { ImportNote, ImportSignaturesCard } from "@/features/documents/components/ImportNote";
import { SeveralSigningDialog } from "@/features/documents/components/SeveralSigningDialog";
import { TextStatus } from "@/features/documents/components/TextStatus";
import { useRecordedView } from "@/features/documents/hooks/useRecordedView";
import { markOpened } from "@/features/documents/lib/openedFiles";
import { usesKey } from "@/features/documents/lib/route";
import { describeConditions } from "@/features/documents/lib/stageConditions";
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
 * Loads the signing wizard. A reader of a card never needs it, so it is no part of the page: whoever the document waits
 * for gets it while they read, anybody else when the window opens.
 * @returns The module of the wizard.
 */
function loadWizard() {
    return import("@/shared/signing/SigningWizard");
}

/** The signing wizard, loaded when it is first needed. */
const SigningWizard = lazy(() => loadWizard().then((module) => ({ default: module.SigningWizard })));

/** A change of the document that is under way: its button is busy and the others wait. */
type RunningAction = "submit" | "withdraw" | "archive" | "restore" | "delete" | "acknowledge";

/**
 * A document: its file and signed versions, details, signatures and the route, with the actions the user may take (sign,
 * reject, approve, decline, acknowledge, edit, submit, withdraw, archive, restore, delete).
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

    // A reload that failed (no connection, a busy server) keeps the document already shown; only one that is gone or out of
    // reach leaves the page.
    if (document.data === undefined || isGone(document.error)) {
        return (
            <>
                <PageHeader title={t`Документ`} breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Документ` }]} />
                {isRefusal(document.error) && (
                    <Card>
                        <EmptyState
                            icon={FileX}
                            title={t`Документ не знайдено`}
                            text={t`Документ не існує, або у Вас немає до нього доступу.`}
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

    // A link leads from one document to another: nothing begun on the first (a comment, a window) goes along.
    return <DocumentView key={document.data.id} document={document.data} />;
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
    const viewable = previewKind(document.file.fileName, document.file.isPdf) !== null;
    const [signing, setSigning] = useState(false);
    // Whether the window was opened for the seal of the organization: the card asks for nothing more once it is put.
    const [sealing, setSealing] = useState(false);
    const [signingBusy, setSigningBusy] = useState(false);
    const [signingRound, setSigningRound] = useState(0);
    // The window is built when it is first opened: until then the page holds nothing of the signing code.
    const [signingShown, setSigningShown] = useState(false);
    // The signature was stored: the window stays with the wizard's result until the person closes it.
    const [signed, setSigned] = useState(false);
    // The decision whose words are being asked for.
    const [deciding, setDeciding] = useState<"reject" | "approve" | "decline" | null>(null);
    const [running, setRunning] = useState<RunningAction | null>(null);
    // The same at once: a second click may come before the buttons are drawn as disabled.
    const underWay = useRef(false);
    const actions = document.actions;
    const main = document.mainDocument;
    const hasAnnexes = document.annexCount > 0;
    const annexes = useQuery({ ...annexesQuery(document.id), enabled: hasAnnexes });
    const annexesToSign = annexes.data?.filter((annex) => annex.canSign).length ?? 0;
    // A document is signed with its annexes from its own card; an annex leads there.
    const canSign = !main && (actions.canSign || annexesToSign > 0);
    const partlySigned = canSign && annexes.isSuccess && (!actions.canSign || annexesToSign < annexes.data.length);
    const annexesToSeal = annexes.data?.filter((annex) => annex.canSeal).length ?? 0;
    const canSeal = !main && (actions.canSeal || annexesToSeal > 0);
    const fileUrl = apiUrl(`/api/v1/documents/${document.id}/file`);
    const number = document.registrationNumber;
    const mainTitle = insideQuotes(main?.title ?? "");
    const formerStatus = document.archivedFrom ? t(documentStatusNames[document.archivedFrom]) : undefined;
    const rejected = document.status === "Rejected";
    const isImported = document.origin === "Imported";
    // The act of annulment has rules of its own: refused or withdrawn, it is over, and its document stays in force.
    const isAct = document.annuls !== null;
    const participants = document.stages.flatMap((stage) => stage.participants);
    const refusal = participants.find((participant) => participant.status === "Rejected");
    // A route without a signer asks for approvals and acknowledgements only: nothing about it is called signing.
    const isSigned = participants.length === 0 || participants.some((participant) => usesKey(participant.role));
    const signatureText =
        document.signature.format === "CAdES"
            ? `${signatureName("CAdES", document.signature.level)} · ${t(packagingNames[document.signature.packaging])}`
            : signatureName(document.signature.format, document.signature.level);
    const othersDecide = participants.some((participant) => participant.role === "Approve" || participant.role === "Acknowledge");
    const awaitsKey = !hasAnnexes && !main && (actions.canSign || actions.canSeal);

    useEffect(() => {
        if (awaitsKey) {
            // The document waits for this person's key: the wizard is fetched while they read. A failure shows when the
            // window opens.
            loadWizard().catch(() => undefined);
        }
    }, [awaitsKey]);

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
            await finallyDo(work, () => {
                underWay.current = false;
                setRunning(null);
            });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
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
     * Sends a decision with its words, closes its dialog and reads the document again. A refusal of the server that says the
     * document has changed meanwhile shows it as it is now.
     * @param call The call.
     * @param done The notification.
     */
    async function decide(call: () => Promise<unknown>, done: string): Promise<void> {
        try {
            await call();
        } catch (failure) {
            if (failure instanceof ApiError && failure.status === 409) {
                setDeciding(null);
                void refreshDocuments(queryClient);
            }

            throw failure;
        }

        setDeciding(null);
        toast(done);
        await refreshDocuments(queryClient);
    }

    /**
     * Sends the document as the card shows it. When it or an annex has changed meanwhile, the server refuses, and the card shows
     * it as it is now.
     */
    async function submitAsShown(): Promise<void> {
        try {
            await documentsApi.submit(document.id, document.revision, document.annexRevisions);
        } catch (failure) {
            if (failure instanceof ApiError && failure.status === 409) {
                void refreshDocuments(queryClient);
            }

            throw failure;
        }
    }

    /**
     * Sends the document along its route. One with conditional stages is sent after a question that names their rules: the card
     * does not hold everything they ask of, so the server decides which of them stay.
     */
    async function submit(): Promise<void> {
        const rules = [
            ...document.stages.map((stage) => stage.conditions),
            ...document.skippedStages.map((stage) => stage.reasons.map(({ condition }) => condition)),
        ]
            .filter((conditions) => conditions.length > 0)
            .map((conditions) => describeConditions(conditions, t))
            .join("; ");
        const agreed =
            rules === "" ||
            (await confirm({
                title: t`Надіслати документ?`,
                text: t`Деякі етапи маршруту є лише для документів, що відповідають умовам: ${rules}. Інакше етап буде пропущено. Чи буде етап у маршруті, видно під час редагування документа.`,
                confirmText: t`Надіслати`,
            }));
        if (agreed) {
            await change("submit", submitAsShown, isSigned ? t`Документ надіслано на підпис` : t`Документ надіслано за маршрутом`);
        }
    }

    /**
     * Confirms that the person has read the document, after a question.
     */
    async function acknowledge(): Promise<void> {
        const agreed = await confirm({
            title: t`Підтвердити ознайомлення?`,
            text: hasAnnexes
                ? t`Автор побачить, що Ви ознайомилися з документом і всіма його додатками. Скасувати підтвердження не можна.`
                : t`Автор побачить, що Ви ознайомилися з документом. Скасувати підтвердження не можна.`,
            confirmText: t`Підтвердити ознайомлення`,
        });
        if (agreed) {
            await run("acknowledge", () =>
                decide(() => documentsApi.acknowledge(document.id, document.submittedAt), t`Ознайомлення підтверджено`),
            );
        }
    }

    /**
     * Takes the document back from its route after a confirmation.
     */
    async function withdraw(): Promise<void> {
        const agreed = await confirm({
            title: isAct ? t`Відкликати акт про анулювання?` : t`Відкликати документ?`,
            text: isAct
                ? t`Документ, якого стосується акт, залишиться чинним. Щоб анулювати його, анулювання доведеться розпочати знову.`
                : t`Учасники маршруту більше не бачитимуть його серед документів, що очікують на них. Після змін надішліть документ знову.`,
            confirmText: t`Відкликати`,
        });
        if (agreed) {
            await change(
                "withdraw",
                () => documentsApi.setStatus(document.id, "Draft"),
                isAct ? t`Акт про анулювання відкликано` : t`Документ повернуто в чернетки`,
            );
        }
    }

    /**
     * Deletes the document after a confirmation and leaves its card.
     */
    async function remove(): Promise<void> {
        const agreed = await confirm({
            title: t`Видалити документ?`,
            text: hasAnnexes
                ? t`Документ і всі його додатки буде видалено разом із файлами. Відновити їх не можна.`
                : t`Документ і його файл буде видалено. Відновити їх не можна.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        await run("delete", async () => {
            await documentsApi.remove(document.id);
            await refreshAfterDeletion(queryClient, document.id);
            toast(t`Документ видалено`);
            const registry = viewTarget(`/documents?scope=${document.author.id === user.id ? "Authored" : "Accessible"}`);
            await navigate(registry.to, { replace: true, state: registry.state });
        });
    }

    /**
     * Opens the signing window with a fresh wizard.
     * @param seal Whether the seal of the organization is put instead of the person's signature.
     */
    function openSigning(seal: boolean): void {
        if (seal !== sealing) {
            // A wizard that was shown for the other kind of key starts anew: it keeps nothing of that step.
            setSealing(seal);
            setSigningRound((value) => value + 1);
        }

        setSigningShown(true);
        setSigning(true);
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
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t(numberLabel(number)) }]}
                actions={
                    <>
                        {canSign && (
                            <Button icon={Signature} disabled={running !== null} onClick={() => openSigning(false)}>
                                {partlySigned ? t`Підписати решту` : t`Підписати`}
                            </Button>
                        )}
                        {canSeal && (
                            <Button icon={Award} disabled={running !== null} onClick={() => openSigning(true)}>
                                {t`Накласти печатку`}
                            </Button>
                        )}
                        {main && actions.canSign && (
                            <ButtonLink to={`/documents/${main.id}`} icon={Signature}>
                                {t`Підписати разом із документом`}
                            </ButtonLink>
                        )}
                        {main && actions.canSeal && (
                            <ButtonLink to={`/documents/${main.id}`} icon={Award}>
                                {t`Накласти печатку разом із документом`}
                            </ButtonLink>
                        )}
                        {actions.canReject && (
                            <Button variant="secondary" icon={Ban} disabled={running !== null} onClick={() => setDeciding("reject")}>
                                {t`Відмовити`}
                            </Button>
                        )}
                        {actions.canApprove && (
                            <>
                                <Button icon={Stamp} disabled={running !== null} onClick={() => setDeciding("approve")}>
                                    {t`Погодити`}
                                </Button>
                                <Button variant="secondary" icon={Ban} disabled={running !== null} onClick={() => setDeciding("decline")}>
                                    {t`Відхилити`}
                                </Button>
                            </>
                        )}
                        {actions.canAcknowledge && (
                            <Button
                                icon={BookOpenCheck}
                                busy={running === "acknowledge"}
                                disabled={running !== null}
                                onClick={() => void acknowledge()}
                            >
                                {t`Підтвердити ознайомлення`}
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
                                onClick={() => void submit()}
                            >
                                {isSigned ? t`Надіслати на підпис` : t`Надіслати за маршрутом`}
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
                        <SignatureSheetLink document={document} />
                        {actions.canAnnul && <AnnulDocument document={document} disabled={running !== null} />}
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
                    <Badge>{document.type.name}</Badge>
                    {main && (
                        <Link className={layout.link} to={`/documents/${main.id}`}>
                            {t`Додаток до «${mainTitle}»`}
                        </Link>
                    )}
                </div>
            </PageHeader>

            <div className={styles.card}>
                <div className={[layout.stackLg, layout.stagger].join(" ")}>
                    <AnnulmentNotes document={document} />
                    {isImported && <ImportNote documentId={document.id} />}
                    {document.actingFor && <ActingForNotice actingFor={document.actingFor} />}
                    {canSign && !partlySigned && (
                        <Alert tone="inverse" icon={Signature} title={t`Документ очікує Вашого підпису`}>
                            {hasAnnexes
                                ? t`Перевірте файл і додатки та натисніть «Підписати». Ключ потрібно зчитати один раз для всіх.`
                                : t`Перевірте файл і натисніть «Підписати». Ключ і пароль використовуються лише у Вашому браузері.`}
                        </Alert>
                    )}

                    {canSeal && (
                        <Alert tone="inverse" icon={Award} title={t`Документ очікує на печатку організації`}>
                            {t`Перевірте файл і натисніть «Накласти печатку». Потрібен ключ електронної печатки організації, а не Ваш особистий.`}
                        </Alert>
                    )}

                    {partlySigned && (
                        <Alert tone="inverse" icon={Signature} title={t`Ви підписали не все`}>
                            {t`Маршрут піде далі, коли Ви підпишете документ і всі його додатки. Натисніть «Підписати решту».`}
                        </Alert>
                    )}

                    {main && actions.canSign && (
                        <Alert tone="inverse" icon={Signature} title={t`Додаток очікує Вашого підпису`}>
                            {t`Його підписують разом з основним документом.`}
                        </Alert>
                    )}

                    {main && actions.canSeal && (
                        <Alert tone="inverse" icon={Award} title={t`Додаток очікує на печатку організації`}>
                            {t`Печатку накладають разом з основним документом.`}
                        </Alert>
                    )}

                    {actions.canApprove && (
                        <Alert tone="inverse" icon={Stamp} title={t`Документ очікує Вашого погодження`}>
                            {t`Перегляньте файл і натисніть «Погодити» або «Відхилити». Підпис і ключ для цього не потрібні.`}
                        </Alert>
                    )}

                    {actions.canAcknowledge && (
                        <Alert tone="inverse" icon={BookOpenCheck} title={t`Ознайомтеся з документом`}>
                            {t`Прочитайте файл і натисніть «Підтвердити ознайомлення». Підпис і ключ для цього не потрібні.`}
                        </Alert>
                    )}

                    {rejected && (
                        <Alert tone="danger" icon={Ban} title={t`Документ відхилено`}>
                            {refusal && (
                                <p className={styles.refusal}>
                                    {[refusal.actedBy ?? refusal.fullName, refusal.comment].filter(Boolean).join(": ")}
                                </p>
                            )}
                            {actions.canEdit && (
                                <p>
                                    {isSigned
                                        ? t`Виправте документ або надішліть його без змін. Хто вже підписав цей файл, не підписуватиме знову.`
                                        : t`Виправте документ або надішліть його без змін.`}
                                    {othersDecide && ` ${t`Погодження та ознайомлення потрібно буде підтвердити ще раз.`}`}
                                </p>
                            )}
                        </Alert>
                    )}

                    <CompletedSupplement document={document} />

                    <DocumentAcquaintance document={document} />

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
                                {!viewable && (
                                    <span
                                        className={[layout.textSm, layout.muted].join(" ")}
                                    >{t`Перегляд цього формату недоступний — завантажте файл`}</span>
                                )}
                            </span>
                            <span className={styles.fileActions}>
                                {viewable && (
                                    <Button variant="secondary" size="sm" icon={Eye} onClick={() => setReading(true)}>
                                        {t`Переглянути`}
                                    </Button>
                                )}
                                <ButtonLink
                                    href={fileUrl}
                                    download=""
                                    variant="secondary"
                                    size="sm"
                                    icon={Download}
                                    onFollow={() => markOpened(user.id, document.id, document.file.sha256)}
                                >
                                    {t`Завантажити`}
                                </ButtonLink>
                            </span>
                        </div>
                        <FilePreviewDialog
                            open={reading}
                            onClose={() => setReading(false)}
                            fileName={document.file.fileName}
                            isPdf={document.file.isPdf}
                            downloadUrl={fileUrl}
                            load={async (signal) => {
                                const bytes = await readCheckedPdf(fileUrl, document.file.sha256, signal);
                                markOpened(user.id, document.id, document.file.sha256);
                                return bytes;
                            }}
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

                    {hasAnnexes && <DocumentAnnexes documentId={document.id} />}
                </div>

                {!isImported && (
                    <div className={styles.cardRoute}>
                        <SigningRoute document={document} />
                    </div>
                )}

                <div className={[layout.stackLg, layout.stagger].join(" ")}>
                    <DocumentRegistration documentId={document.id} />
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
                                [t`Надіслано`, document.submittedAt && formatDateTime(document.submittedAt)],
                                [rejected ? t`Відхилено` : t`Завершено`, document.completedAt && formatDateTime(document.completedAt)],
                                [t`Статус до архіву`, formerStatus],
                            ]}
                        />
                        {document.description && <p className={styles.description}>{document.description}</p>}
                        <DocumentCounterparties counterparties={document.counterparties} />
                        <DocumentOwnDetails fields={document.fields} tags={document.tags} />
                        <Disclosure title={t`Технічні відомості`}>
                            <DescriptionList
                                items={[
                                    [t`Підпис`, isSigned && !isImported ? signatureText : null],
                                    [t`Профіль`, isSigned && document.signature.international ? t`для ЄС` : null],
                                    [
                                        "SHA-256",
                                        <span key="hash" className={[layout.mono, styles.hash].join(" ")}>
                                            {document.file.sha256}
                                        </span>,
                                    ],
                                    [
                                        t`Пошук у тексті`,
                                        document.file.textStatus && (
                                            <TextStatus
                                                key="text"
                                                status={document.file.textStatus}
                                                truncated={document.file.isTextTruncated === true}
                                            />
                                        ),
                                    ],
                                ]}
                            />
                        </Disclosure>
                    </Card>
                </div>

                {isImported && (
                    <div className={styles.cardWide}>
                        <ImportSignaturesCard documentId={document.id} />
                    </div>
                )}

                {document.signatures.length + document.annulledSignatures.length + document.refusals.length > 0 && (
                    <div className={[styles.cardWide, layout.stackLg].join(" ")}>
                        {document.signatures.length > 0 && <DocumentSignatures document={document} />}
                        {document.annulledSignatures.length > 0 && <AnnulledSignatures document={document} />}
                        {document.refusals.length > 0 && <DocumentRefusals document={document} />}
                    </div>
                )}

                <div className={[styles.cardWide, layout.stackLg].join(" ")}>
                    {document.isContract && !main && <ContractCard documentId={document.id} />}
                    {!main && <DocumentResolutions documentId={document.id} />}
                    <DocumentCase document={{ id: document.id, title: document.title, registrationNumber: document.registrationNumber }} />
                    {(document.signatures.length > 0 || isImported) && <LongTermCopies document={document} />}
                    <DocumentChecks documentId={document.id} />
                    <DocumentLinks documentId={document.id} />
                    <DocumentComments documentId={document.id} />
                    <DocumentHistory documentId={document.id} />
                    <DocumentViews documentId={document.id} />
                </div>
            </div>

            {/* The window outlives the right to sign, which the signature ends: its result stays until it is closed. */}
            {hasAnnexes && (
                <SeveralSigningDialog
                    fixed
                    seal={sealing}
                    open={signing}
                    items={[document]}
                    onDone={() => undefined}
                    onClose={() => setSigning(false)}
                />
            )}
            {!hasAnnexes && !main && signingShown && (actions.canSign || actions.canSeal || signing) && (
                <Dialog
                    open={signing}
                    wide
                    locked={signingBusy}
                    onClose={closeSigning}
                    title={sealing ? t`Накладання печатки` : t`Підписання документа`}
                    description={`${t(numberLabel(number))} · ${document.file.fileName}`}
                    actions={
                        signed && (
                            <>
                                <ButtonLink to="/documents?scope=AwaitingMe" variant="secondary">
                                    {t`До документів, що очікують на мене`}
                                </ButtonLink>
                                <Button onClick={closeSigning}>{t`Готово`}</Button>
                            </>
                        )
                    }
                >
                    <Suspense fallback={<SkeletonList rows={3} />}>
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
                                seal: sealing,
                            }}
                            onSigned={() => {
                                setSigned(true);
                                void refreshDocuments(queryClient);
                            }}
                        />
                    </Suspense>
                </Dialog>
            )}

            {actions.canReject && (
                <DecisionDialog
                    refusal
                    open={deciding === "reject"}
                    title={actions.canSeal ? t`Відмовити в накладанні печатки?` : t`Відмовити в підписанні?`}
                    description={
                        isAct
                            ? t`Акт не набуде чинності, а документ, якого він стосується, залишиться чинним. Автор побачить причину.`
                            : t`Автор побачить причину й зможе виправити документ.`
                    }
                    action={t`Відмовити`}
                    icon={Ban}
                    onClose={() => setDeciding(null)}
                    onDecide={(reason) => decide(() => documentsApi.reject(document.id, reason), t`Документ відхилено`)}
                />
            )}

            {actions.canApprove && (
                <>
                    <DecisionDialog
                        open={deciding === "approve"}
                        title={t`Погодити документ?`}
                        description={
                            hasAnnexes
                                ? t`Ви погодите документ і всі його додатки. Рішення побачать усі, кому він доступний. Скасувати його не можна.`
                                : t`Рішення побачать усі, кому доступний документ. Скасувати його не можна.`
                        }
                        action={t`Погодити`}
                        icon={Stamp}
                        onClose={() => setDeciding(null)}
                        onDecide={(comment) =>
                            decide(() => documentsApi.approve(document.id, document.submittedAt, comment), t`Документ погоджено`)
                        }
                    />
                    <DecisionDialog
                        refusal
                        open={deciding === "decline"}
                        title={t`Відхилити документ?`}
                        description={
                            isAct
                                ? t`Акт не набуде чинності, а документ, якого він стосується, залишиться чинним. Автор побачить причину.`
                                : t`Документ повернеться до автора. Він побачить причину й зможе виправити документ.`
                        }
                        action={t`Відхилити`}
                        icon={Ban}
                        onClose={() => setDeciding(null)}
                        onDecide={(reason) =>
                            decide(() => documentsApi.declineApproval(document.id, document.submittedAt, reason), t`Документ відхилено`)
                        }
                    />
                </>
            )}
        </>
    );
}
