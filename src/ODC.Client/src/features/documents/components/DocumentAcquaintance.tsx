import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { BookOpenCheck, Check, ClipboardList, Signature } from "lucide-react";
import { lazy, Suspense, useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { AcquaintanceRoundDto, DocumentDetailsDto, MyAcquaintanceDto } from "@/shared/api/schema";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { toast } from "@/shared/ui/Toast";
import { acquaintanceApi, documentAcquaintanceQuery } from "@/features/documents/api/acquaintanceApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { useOpened } from "@/features/documents/lib/openedFiles";
import { AcquaintanceBar } from "./AcquaintanceBar";
import styles from "./DocumentAcquaintance.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";
import { RoundBadges } from "./RoundBadges";
import { StartAcquaintanceDialog } from "./StartAcquaintanceDialog";

/** The window of an acquaintance under a signature: it reads a key, so its code is loaded when it first opens. */
const AcquaintanceSigningDialog = lazy(() =>
    import("./AcquaintanceSigningDialog").then((module) => ({ default: module.AcquaintanceSigningDialog })),
);

/**
 * The acquaintance with a completed document on its card: the request to the person themselves, and the rounds with their
 * progress for whoever keeps them. An annex is read with its main document, and a document on its route has no rounds.
 * @param props The document.
 * @returns The sections, or nothing when there is nothing to say.
 */
export function DocumentAcquaintance({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();
    const status = document.archivedFrom ?? document.status;
    const completed = !document.mainDocument && (status === "Signed" || status === "Approved");
    const acquaintance = useQuery({ ...documentAcquaintanceQuery(document.id), enabled: completed });
    const [starting, setStarting] = useState(false);

    // While it is read nothing is promised, and the reason of a failure is a toast (the query cache).
    if (!completed || !acquaintance.data) {
        return null;
    }

    const { canStart, canKeep, mine, rounds } = acquaintance.data;
    return (
        <>
            {mine.map((asked) => (
                <MyAcquaintance key={asked.roundId} document={document} asked={asked} />
            ))}
            {(canStart || (canKeep && rounds.length > 0)) && (
                <Card
                    title={t`Ознайомлення працівників`}
                    actions={
                        canStart && (
                            <Button variant="secondary" size="sm" icon={BookOpenCheck} onClick={() => setStarting(true)}>
                                {t`Ознайомити`}
                            </Button>
                        )
                    }
                >
                    {rounds.length === 0 ? (
                        <p className={[layout.textSm, layout.muted].join(" ")}>
                            {t`Надішліть документ тим, хто має його прочитати, і стежте, хто вже ознайомився.`}
                        </p>
                    ) : (
                        <PagedItems items={rounds}>
                            {(shown) => (
                                <ul className={styles.rounds}>
                                    {shown.map((round) => (
                                        <Round key={round.id} documentId={document.id} round={round} />
                                    ))}
                                </ul>
                            )}
                        </PagedItems>
                    )}
                    {canStart && <StartAcquaintanceDialog documentId={document.id} open={starting} onClose={() => setStarting(false)} />}
                </Card>
            )}
        </>
    );
}

/**
 * Props of {@link MyAcquaintance}.
 */
interface MyAcquaintanceProps {
    /** The document. */
    readonly document: DocumentDetailsDto;
    /** What the round asks of the person. */
    readonly asked: MyAcquaintanceDto;
}

/**
 * What a round asks of the person: to read the file and confirm it. The confirmation is offered once the file was opened or
 * downloaded in this tab.
 * @param props The props.
 * @returns The strip.
 */
function MyAcquaintance({ document, asked }: MyAcquaintanceProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const user = useCurrentUser();
    const opened = useOpened(user.id, document.id, document.file.sha256);
    const [saving, setSaving] = useState(false);
    const [signing, setSigning] = useState(false);
    // The signing window is built when it is first opened.
    const [signingShown, setSigningShown] = useState(false);
    const { fullName: starter } = asked.startedBy;

    if (asked.acknowledgedAt) {
        return (
            <Alert tone="outline" icon={Check} title={t`Ви ознайомилися з документом`}>
                {formatDateTime(asked.acknowledgedAt)}
            </Alert>
        );
    }

    // A round that was closed asks nothing any more: a confirmation would only be refused.
    if (asked.state === "Closed") {
        return null;
    }

    /**
     * Opens the window that confirms the acquaintance with a signature.
     */
    function openSigning(): void {
        setSigningShown(true);
        setSigning(true);
    }

    /**
     * Confirms the acquaintance after a question.
     */
    async function acknowledge(): Promise<void> {
        const agreed = await confirm({
            title: t`Підтвердити ознайомлення?`,
            text: t`У листі ознайомлення з'являться Ваше ім'я та час. Скасувати підтвердження не можна.`,
            confirmText: t`Підтвердити ознайомлення`,
        });
        if (!agreed) {
            return;
        }

        setSaving(true);
        try {
            await acquaintanceApi.confirm(document.id, asked.roundId, document.file.sha256);
            toast(t`Ознайомлення підтверджено`);
            await refreshDocuments(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося підтвердити ознайомлення. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                // The round was closed or the document changed: the card shows it as it is now.
                await refreshDocuments(queryClient);
            }
        } finally {
            setSaving(false);
        }
    }

    return (
        <>
            <Alert tone="inverse" icon={BookOpenCheck} title={t`Вас просять ознайомитися з документом`}>
                <div className={layout.stackSm}>
                    <p>{t`Просить: ${starter}`}</p>
                    {asked.note && <p className={styles.note}>{asked.note}</p>}
                    {asked.requiresSignature && (
                        <p>{t`Ви підпишете заяву про те, що прочитали документ. Це не підпис самого документа й не згода з його змістом.`}</p>
                    )}
                    {!opened && <p>{t`Спочатку відкрийте або завантажте файл документа.`}</p>}
                    <div className={layout.cluster}>
                        <Button
                            variant="secondary"
                            icon={asked.requiresSignature ? Signature : BookOpenCheck}
                            disabled={!opened}
                            busy={saving}
                            onClick={() => (asked.requiresSignature ? openSigning() : void acknowledge())}
                        >
                            {asked.requiresSignature ? t`Ознайомитися під підпис` : t`Ознайомитися`}
                        </Button>
                        {asked.dueAt && <DeadlineBadge dueAt={asked.dueAt} />}
                    </div>
                </div>
            </Alert>
            {asked.requiresSignature && signingShown && (
                <Suspense fallback={null}>
                    <AcquaintanceSigningDialog
                        documentId={document.id}
                        roundId={asked.roundId}
                        fileSha256={document.file.sha256}
                        open={signing}
                        onClose={() => setSigning(false)}
                    />
                </Suspense>
            )}
        </>
    );
}

/**
 * Props of {@link Round}.
 */
interface RoundProps {
    /** The document. */
    readonly documentId: string;
    /** The round. */
    readonly round: AcquaintanceRoundDto;
}

/**
 * A round on the card: how far it is and the way to its sheet.
 * @param props The props.
 * @returns The row.
 */
function Round({ documentId, round }: RoundProps) {
    const { t } = useLingui();
    const day = formatDay(round.startedAt);
    const starter = round.startedBy.fullName;
    return (
        <li className={styles.round}>
            <AcquaintanceBar acknowledged={round.acknowledged} recipients={round.recipients} />
            <div className={styles.foot}>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t`Розпочато ${day}, ${starter}`}</span>
                <span className={layout.cluster}>
                    <RoundBadges round={round} />
                    <ButtonLink to={`/documents/${documentId}/acquaintance/${round.id}`} variant="secondary" size="sm" icon={ClipboardList}>
                        {t`Лист ознайомлення`}
                    </ButtonLink>
                </span>
            </div>
        </li>
    );
}
