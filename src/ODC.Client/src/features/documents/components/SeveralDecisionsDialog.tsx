import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { BookOpenCheck, Square, Stamp } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { useReveal } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { acquaintanceApi } from "@/features/documents/api/acquaintanceApi";
import { documentsApi, refreshDocuments } from "@/features/documents/api/documentsApi";
import { inTurn, isRefusalOfOne, type Progress } from "@/features/documents/lib/inTurn";
import { askingRound, type AskedRole } from "@/features/documents/lib/selection";
import { ProgressList } from "./ProgressList";
import styles from "./SeveralDocuments.module.css";

/** The longest comment (matches DocumentSigner.CommentMaxLength). */
const maxLength = 1000;

/**
 * Props of {@link SeveralDecisionsDialog}.
 */
export interface SeveralDecisionsDialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** What is decided. */
    readonly role: Exclude<AskedRole, "Sign">;
    /** The documents as the register showed them: a decision names the sending the person saw. */
    readonly items: readonly DocumentListItemDto[];
    /** Told of the documents that were decided on. */
    readonly onDone: (ids: readonly string[]) => void;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Approves or acknowledges several documents: one question that lists them all, then a decision on each, one after
 * another, and what became of every one. The person may stop: the document under way is finished, the others stay
 * untouched and chosen.
 * @param props The props.
 * @returns The dialog.
 */
export function SeveralDecisionsDialog({ open, role, items, onDone, onClose }: SeveralDecisionsDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [comment, setComment] = useState("");
    const [progress, setProgress] = useState<Readonly<Record<string, Progress>>>({});
    const [running, setRunning] = useState(false);
    const [started, setStarted] = useState(false);
    const [stopAsked, setStopAsked] = useState(false);
    const stopping = useRef(false);
    const summary = useRef<HTMLParagraphElement>(null);
    const result = useReveal(started);
    const approving = role === "Approve";
    const left = items.filter((item) => progress[item.id]?.state !== "done");
    const doneCount = items.length - left.length;
    const total = items.length;
    const leftCount = left.length;
    const finished = started && !running;
    // Asked during the last document, a stop left nothing out.
    const stopped = finished && stopAsked && items.some((item) => progress[item.id] === undefined);

    // Leaving the page stops before the next document.
    useEffect(() => {
        stopping.current = false;
        return () => {
            stopping.current = true;
        };
    }, []);

    // The pressed button goes away with the round: the focus goes to its outcome.
    useEffect(() => {
        if (finished) {
            summary.current?.focus({ preventScroll: true });
        }
    }, [finished]);

    /**
     * Lets the documents follow the one under way no more.
     */
    function stop(): void {
        stopping.current = true;
        setStopAsked(true);
    }

    /**
     * Decides on the documents not decided on yet.
     */
    async function decide(): Promise<void> {
        stopping.current = false;
        setStopAsked(false);
        setStarted(true);
        setRunning(true);
        setProgress((current) => Object.fromEntries(Object.entries(current).filter(([, { state }]) => state === "done")));
        const { done } = await inTurn(
            left.map((item) => item.id),
            {
                work: async (id) => {
                    const item = left.find((other) => other.id === id);
                    const round = item ? askingRound(item) : null;
                    const submittedAt = item?.submittedAt ?? null;
                    if (approving) {
                        await documentsApi.approve(id, submittedAt, comment.trim());
                    } else if (round) {
                        await acquaintanceApi.confirm(id, round.roundId, round.fileSha256);
                    } else {
                        await documentsApi.acknowledge(id, submittedAt);
                    }
                },
                onProgress: (id, state) => setProgress((current) => ({ ...current, [id]: state })),
                describe: (failure) => describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`),
                endsAll: (failure) => !isRefusalOfOne(failure),
                stopped: () => stopping.current,
            },
        );
        setRunning(false);
        if (done.length > 0) {
            onDone(done);
        }

        // Also when all were refused: the register shows them as they were before somebody changed them.
        void refreshDocuments(queryClient);
    }

    const doneText = approving ? t`Погоджено: ${doneCount} з ${total}` : t`Ознайомлено: ${doneCount} з ${total}`;
    const stoppedText = approving ? t`Зупинено: погоджено ${doneCount} з ${total}.` : t`Зупинено: ознайомлено ${doneCount} з ${total}.`;
    const leftText = t`${plural(leftCount, {
        one: "Залишився # документ, його не змінено.",
        few: "Залишилися # документи, їх не змінено.",
        many: "Залишилося # документів, їх не змінено.",
        other: "Залишилося # документа, їх не змінено.",
    })}`;
    const icon = approving ? Stamp : BookOpenCheck;

    return (
        <Dialog
            open={open}
            wide
            locked={running}
            onClose={onClose}
            title={approving ? t`Погодити вибрані документи?` : t`Підтвердити ознайомлення з вибраними документами?`}
            description={
                approving
                    ? t`Рішення побачать усі, кому доступний документ. Скасувати його не можна.`
                    : t`Автор кожного документа побачить, що Ви з ним ознайомилися. Скасувати підтвердження не можна.`
            }
            actions={
                finished ? (
                    <>
                        {left.length > 0 && (
                            <Button variant="secondary" icon={icon} onClick={() => void decide()}>
                                {approving ? t`Погодити решту` : t`Підтвердити решту`}
                            </Button>
                        )}
                        <Button onClick={onClose}>{t`Готово`}</Button>
                    </>
                ) : (
                    <>
                        {running ? (
                            <Button variant="secondary" icon={Square} busy={stopAsked} onClick={stop}>
                                {stopAsked ? t`Зупиняємо після цього документа…` : t`Зупинити`}
                            </Button>
                        ) : (
                            <Button variant="secondary" onClick={onClose}>{t`Скасувати`}</Button>
                        )}
                        <Button icon={icon} busy={running} onClick={() => void decide()}>
                            {approving ? t`Погодити` : t`Підтвердити ознайомлення`}
                        </Button>
                    </>
                )
            }
        >
            <div ref={result} className={layout.stack}>
                <p ref={summary} className={started ? styles.heading : layout.visuallyHidden} role="status" tabIndex={-1}>
                    {started && (stopped ? `${stoppedText} ${leftText}` : doneText)}
                </p>
                {started ? (
                    <ProgressList asked={role} documents={items} progress={progress} running={running && !stopAsked} />
                ) : (
                    <>
                        <ul className={styles.list}>
                            {items.map(({ id, title, registrationNumber: number }) => (
                                <li key={id} className={styles.row}>
                                    <div className={styles.about}>
                                        <strong>{title}</strong>
                                        <span className={[layout.textSm, layout.muted].join(" ")}>{t(numberLabel(number))}</span>
                                    </div>
                                </li>
                            ))}
                        </ul>
                        {approving && (
                            <Field label={t`Коментар (необов'язково)`} hint={t`Його буде додано до кожного документа.`}>
                                {(control) => (
                                    <Textarea
                                        {...control}
                                        value={comment}
                                        maxLength={maxLength}
                                        onChange={(event) => setComment(event.currentTarget.value)}
                                    />
                                )}
                            </Field>
                        )}
                    </>
                )}
            </div>
        </Dialog>
    );
}
