import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueries, useQuery, useQueryClient } from "@tanstack/react-query";
import { Award, KeyRound, Signature, Square } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import { revealTop } from "@/shared/lib/reveal";
import { profileKeys, profileQuery } from "@/shared/session/profile";
import { internationalCertificate } from "@/shared/signing/certificates";
import { SigningCancelledError, SigningClient, SigningError, type KeyOwner, type SignAlgorithm } from "@/shared/signing/client";
import { DocumentNotSigned, signDocument, SigningTurn, type DocumentToSign } from "@/shared/signing/documentSignature";
import { defaultAlgorithm } from "@/shared/signing/formats";
import { InternationalKeyAlert } from "@/shared/signing/InternationalKeyAlert";
import { KeyPanel, OwnerCard } from "@/shared/signing/KeyPanel";
import { SealNote } from "@/shared/signing/SealNote";
import { AlgorithmField } from "@/shared/signing/SignatureChoice";
import { confirmTaxNumber, TaxNumberStatementDeclined, TaxNumberStatementUnreadable } from "@/shared/signing/taxNumberConfirmation";
import { TaxNumberStatement } from "@/shared/signing/TaxNumberStatement";
import { TaxNumberStatus } from "@/shared/signing/TaxNumberStatus";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DialogActions } from "@/shared/ui/Dialog";
import { toast } from "@/shared/ui/Toast";
import { Wizard } from "@/shared/ui/Wizard";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { reviewedDocumentQuery, reviewedKeys, type DocumentOnList } from "@/features/documents/api/severalDocumentsApi";
import { inTurn, isRefusalOfOne, type Progress } from "@/features/documents/lib/inTurn";
import { ProgressList } from "./ProgressList";
import styles from "./SeveralDocuments.module.css";
import { SigningReview } from "./SigningReview";

/** How long a key is held while the person does nothing and nothing is signed, in milliseconds. */
export const keyIdleLimit = 5 * 60_000;

/**
 * Props of {@link SeveralSigning}.
 */
export interface SeveralSigningProps {
    /** The documents, each main one followed by its annexes. */
    readonly items: readonly DocumentOnList[];
    /** Whether they are one document with its annexes: none may be taken off. */
    readonly fixed: boolean;
    /** Whether the seal of the organization is put on them instead of the person's signature. */
    readonly seal?: boolean;
    /** Told when the window must not be closed, and when it may be again. */
    readonly onBusyChange: (busy: boolean) => void;
    /** Told of the documents that were signed. */
    readonly onDone: (ids: readonly string[]) => void;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * Signs several documents with a key read once: the person looks through the list, reads the key, and the documents are
 * signed one after another, each by the steps and checks of a single one (`signDocument`). The key stays in the worker of
 * this window and is released once every document is signed, on an unexpected failure, after {@link keyIdleLimit} without
 * a movement, and when the window or the page is left.
 * @param props The props.
 * @returns The content of the window.
 */
export function SeveralSigning({ items, fixed, seal = false, onBusyChange, onDone, onClose }: SeveralSigningProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [client] = useState(() => new SigningClient());
    const [turn] = useState(() => new SigningTurn());
    const [documents, setDocuments] = useState(items);
    const [agreed, setAgreed] = useState(false);
    const [owner, setOwner] = useState<KeyOwner | null>(null);
    const [keyRound, setKeyRound] = useState(0);
    const [algorithm, setAlgorithm] = useState<SignAlgorithm>(defaultAlgorithm);
    const [statement, setStatement] = useState<{ readonly text: string; readonly answer: (agreed: boolean) => void } | null>(null);
    const [preparing, setPreparing] = useState(false);
    // The documents being signed as they were reviewed, or null while they are still reviewed.
    const [targets, setTargets] = useState<readonly DocumentToSign[] | null>(null);
    const [progress, setProgress] = useState<Readonly<Record<string, Progress>>>({});
    const [running, setRunning] = useState(false);
    const [stopAsked, setStopAsked] = useState(false);
    const stopping = useRef(false);
    // Every leaving of the window begins another visit: what the former one started signs and sends nothing more.
    const visit = useRef(0);
    const heading = useRef<HTMLHeadingElement>(null);
    const keyArea = useRef<HTMLDivElement>(null);

    const profile = useQuery(profileQuery);
    const cards = useQueries({ queries: documents.map((item) => reviewedDocumentQuery(item.id)) });
    const reviewed = documents.map((item, index) => ({ item, card: { data: cards[index]?.data, error: cards[index]?.error ?? null } }));
    const allReady =
        reviewed.length > 0 && reviewed.every(({ card }) => (seal ? card.data?.actions.canSeal : card.data?.actions.canSign) === true);
    // Documents for recipients in the EU need an ECDSA or RSA key: the round does not begin with another one.
    const abroad = reviewed.filter(({ card }) => card.data?.signature.international === true).length;
    const keyUnsuitable = owner !== null && abroad > 0 && internationalCertificate(owner) === null;
    // The server gives no turn to an account without a taxpayer number: the strip above the steps says so. The seal is the
    // organization's, so nobody's own number is asked for.
    const numberMissing = !seal && profile.data !== undefined && !profile.data.taxNumber;

    const total = documents.length;
    const doneCount = documents.filter((item) => progress[item.id]?.state === "done").length;
    const rest = (targets ?? []).filter((target) => progress[target.id]?.state !== "done");
    const current = documents.findIndex((item) => progress[item.id]?.state === "running");

    /**
     * Releases the key in the worker and clears the key form (also a key being read right now).
     */
    function forget(): void {
        setOwner(null);
        setKeyRound((value) => value + 1);
        client.resetKey().catch(() => undefined);
    }

    const start = useEffectEvent(() => {
        client.init().catch((failure: unknown) => {
            if (!(failure instanceof SigningCancelledError)) {
                toast(failure instanceof SigningError ? failure.message : t`Не вдалося завантажити бібліотеку підпису.`, { tone: "error" });
            }
        });
    });

    const leave = useEffectEvent(() => {
        visit.current++;
        turn.giveUp();
        forget();
    });

    useEffect(() => {
        // As a task: the first mount of a development double run must not start a worker that is ended at once.
        const timer = setTimeout(start, 0);
        window.addEventListener("pagehide", leave);
        return () => {
            clearTimeout(timer);
            window.removeEventListener("pagehide", leave);
            leave();
            client.dispose();
        };
    }, [client]);

    const locked = preparing || running;
    useEffect(() => {
        onBusyChange(locked);
    }, [locked, onBusyChange]);

    const expire = useEffectEvent(() => {
        statement?.answer(false);
        forget();
        toast(t`Ключ вивільнено, бо Ви довго нічого не робили. Щоб продовжити, зчитайте його ще раз.`, { tone: "info" });
    });

    // A key nobody uses is not kept: any movement of the person counts, and so does the signing itself.
    const keyWaits = owner !== null && !running;
    useEffect(() => {
        if (!keyWaits) {
            return;
        }

        let timer = setTimeout(expire, keyIdleLimit);
        const again = () => {
            clearTimeout(timer);
            timer = setTimeout(expire, keyIdleLimit);
        };
        window.addEventListener("pointerdown", again, true);
        window.addEventListener("keydown", again, true);
        return () => {
            clearTimeout(timer);
            window.removeEventListener("pointerdown", again, true);
            window.removeEventListener("keydown", again, true);
        };
    }, [keyWaits]);

    // The pressed button goes away with the steps: the focus goes to the heading of the list.
    const signing = targets !== null;
    useEffect(() => {
        if (signing) {
            heading.current?.focus({ preventScroll: true });
            revealTop(heading.current);
        }
    }, [signing]);

    // Stopping and its button end with the round: the focus goes to the outcome.
    useEffect(() => {
        if (signing && !running) {
            heading.current?.focus({ preventScroll: true });
        }
    }, [signing, running]);

    // The owner's card takes the place of the longer key form.
    const ownerShown = owner !== null;
    useEffect(() => {
        const area = keyArea.current;
        if (ownerShown && area) {
            area.focus({ preventScroll: true });
            revealTop(area);
        }
    }, [ownerShown]);

    /**
     * Shows the statement binding the taxpayer number whole and waits for the person's answer.
     * @param text The statement, exactly as it will be signed.
     * @returns Whether the person agreed to sign it.
     */
    function approveStatement(text: string): Promise<boolean> {
        return new Promise((resolve) => {
            setStatement({
                text,
                answer: (answer) => {
                    setStatement(null);
                    resolve(answer);
                },
            });
        });
    }

    /**
     * Tells why the taxpayer number was not bound, which keeps every document unsigned.
     * @param failure The failure.
     */
    function showConfirmationProblem(failure: unknown): void {
        if (failure instanceof SigningCancelledError) {
            return;
        }

        if (failure instanceof ApiError && (failure.code === "email_unconfirmed" || failure.code === "tax_number_required")) {
            void queryClient.invalidateQueries({ queryKey: profileKeys.all });
        }

        if (failure instanceof TaxNumberStatementDeclined) {
            toast(t`Ви не підписали заяву про РНОКПП, тому документи не підписано.`, { tone: "warning" });
        } else if (failure instanceof TaxNumberStatementUnreadable) {
            toast(t`Заяву про РНОКПП не вдалося показати саме такою, якою її буде підписано, тому її не підписано.`, { tone: "error" });
        } else {
            toast(describeError(failure, failure instanceof SigningError ? failure.message : t`Не вдалося підтвердити РНОКПП підписом.`), {
                tone: "error",
            });
        }
    }

    /**
     * Binds the taxpayer number when it is not bound yet (once, with the same key), then starts signing the reviewed
     * documents.
     */
    async function begin(): Promise<void> {
        const chosen = reviewed.flatMap(({ item, card }): DocumentToSign[] =>
            card.data
                ? [{ id: item.id, fileName: card.data.file.fileName, sha256: card.data.file.sha256, signature: card.data.signature, seal }]
                : [],
        );
        // Every precondition is checked again here instead of trusting the state of the buttons.
        if (!owner || !agreed || !allReady || numberMissing || keyUnsuitable || chosen.length !== documents.length) {
            toast(t`Не всі кроки завершено.`, { tone: "warning" });
            return;
        }

        const mine = visit.current;
        setPreparing(true);
        try {
            const boundNow =
                !seal &&
                (await confirmTaxNumber(
                    (challenge) => client.init().then(() => client.sign("CAdES", "Enveloped", "BES", algorithm, challenge, null)),
                    approveStatement,
                ));
            if (boundNow) {
                void queryClient.invalidateQueries({ queryKey: profileKeys.all });
            }
        } catch (failure) {
            if (mine === visit.current) {
                showConfirmationProblem(failure);
            }

            return;
        } finally {
            setPreparing(false);
        }

        if (mine === visit.current) {
            setTargets(chosen);
            void run(chosen);
        }
    }

    /**
     * Signs documents one after another. Once all are signed, or something unexpected happened, the key is released;
     * otherwise it waits for the person to try the rest again.
     * @param chosen The documents.
     */
    async function run(chosen: readonly DocumentToSign[]): Promise<void> {
        const mine = visit.current;
        const left = () => mine !== visit.current;
        stopping.current = false;
        setStopAsked(false);
        setRunning(true);
        setProgress((before) => Object.fromEntries(Object.entries(before).filter(([, { state }]) => state === "done")));
        const byId = new Map(chosen.map((target) => [target.id, target]));
        const { ended, done } = await inTurn([...byId.keys()], {
            work: async (id) => {
                const target = byId.get(id);
                if (target) {
                    await signDocument(client, target, algorithm, turn, left);
                }
            },
            onProgress: (id, state) => setProgress((before) => ({ ...before, [id]: state })),
            describe: describeRefusal,
            endsAll: (failure) =>
                failure instanceof SigningCancelledError ||
                !(isRefusalOfOne(failure) || failure instanceof SigningError || failure instanceof DocumentNotSigned),
            stopped: () => stopping.current || left(),
        });
        setRunning(false);
        if (done.length > 0) {
            onDone(done);
            void refreshDocuments(queryClient);
        }

        if (left()) {
            return;
        }

        if (ended !== null) {
            forget();
            toast(t`Підписання зупинено через неочікувану помилку, ключ вивільнено.`, { tone: "error" });
        } else if (done.length === chosen.length) {
            forget();
        }
    }

    /**
     * The words for a document that was not signed.
     * @param failure The failure.
     * @returns The message.
     */
    function describeRefusal(failure: unknown): string {
        if (failure instanceof SigningCancelledError) {
            return t`Підписання перервано.`;
        }

        const own = failure instanceof SigningError || failure instanceof DocumentNotSigned;
        return describeError(failure, own ? failure.message : t`Не вдалося зберегти підпис.`);
    }

    /**
     * Lets the documents follow the one being signed no more.
     */
    function stop(): void {
        stopping.current = true;
        setStopAsked(true);
    }

    /**
     * Returns to the review with the documents not signed yet: they are read again, since they may have changed.
     */
    function reviewRest(): void {
        const ids = rest.map((target) => target.id);
        void queryClient.resetQueries({ queryKey: reviewedKeys.all });
        setDocuments(documents.filter((item) => ids.includes(item.id)));
        setProgress({});
        setAgreed(false);
        setTargets(null);
    }

    const position = current + 1;
    const currentTitle = documents[current]?.title ?? "";
    const leftCount = rest.length;
    // Asked during the last document, a stop left nothing out.
    const stopped = !running && stopAsked && documents.some((item) => progress[item.id] === undefined);
    const stoppedText = seal ? t`Зупинено: печатку накладено на ${doneCount} з ${total}.` : t`Зупинено: підписано ${doneCount} з ${total}.`;
    const leftText = t`${plural(leftCount, {
        one: "Залишився # документ, його не змінено.",
        few: "Залишилися # документи, їх не змінено.",
        many: "Залишилося # документів, їх не змінено.",
        other: "Залишилося # документа, їх не змінено.",
    })}`;
    const doneText = seal ? t`Печатку накладено: ${doneCount} з ${total}` : t`Підписано: ${doneCount} з ${total}`;
    const summary = stopped ? `${stoppedText} ${leftText}` : doneText;
    const step = seal
        ? t`Накладаємо печатку на документ ${position} з ${total}: ${currentTitle}`
        : t`Підписуємо документ ${position} з ${total}: ${currentTitle}`;
    const announcement = running && current >= 0 ? step : summary;
    const finishText = seal ? t`Накласти печатку` : t`Підписати`;
    const label = fixed ? t`Підписання документа з додатками` : t`Підписання кількох документів`;

    return (
        <div className={layout.stackLg}>
            <p className={layout.visuallyHidden} role="status">
                {signing && announcement}
            </p>
            {signing ? (
                <>
                    <h3 ref={heading} className={styles.heading} tabIndex={-1}>
                        {summary}
                    </h3>
                    <ProgressList
                        asked={seal ? "Seal" : "Sign"}
                        documents={documents}
                        progress={progress}
                        running={running && !stopAsked}
                    />
                    <DialogActions>
                        {running && (
                            <Button variant="secondary" icon={Square} busy={stopAsked} onClick={stop}>
                                {stopAsked ? t`Зупиняємо після цього документа…` : t`Зупинити`}
                            </Button>
                        )}
                        {!running && rest.length > 0 && owner !== null && (
                            <Button variant="secondary" icon={seal ? Award : Signature} onClick={() => void run(rest)}>
                                {seal ? t`Накласти печатку на решту` : t`Підписати решту`}
                            </Button>
                        )}
                        {!running && rest.length > 0 && owner === null && (
                            <Button variant="secondary" icon={KeyRound} onClick={reviewRest}>
                                {t`Переглянути решту й зчитати ключ`}
                            </Button>
                        )}
                        {!running && <Button onClick={onClose}>{t`Готово`}</Button>}
                    </DialogActions>
                </>
            ) : (
                <>
                    {seal ? <SealNote /> : <TaxNumberStatus target="document" />}
                    <Wizard
                        label={seal ? t`Печатка на документі з додатками` : label}
                        finish={{ text: finishText, icon: seal ? Award : Signature, run: begin }}
                        steps={[
                            {
                                id: "review",
                                title: t`Перелік документів`,
                                content: (
                                    <SigningReview
                                        documents={reviewed}
                                        agreed={agreed}
                                        seal={seal}
                                        onAgree={setAgreed}
                                        onRemove={
                                            fixed ? undefined : (id) => setDocuments(documents.filter((item) => item.chosenId !== id))
                                        }
                                    />
                                ),
                                complete: allReady && agreed && !numberMissing,
                            },
                            {
                                id: "key",
                                title: seal ? t`Ключ і печатка` : t`Ключ і підпис`,
                                description: t`Ключ зчитується лише у Вашому браузері; пароль не передається на сервер.`,
                                content: (
                                    <div ref={keyArea} className={layout.stack} tabIndex={-1}>
                                        {owner ? (
                                            <OwnerCard owner={owner} onForget={forget} busy={preparing} />
                                        ) : (
                                            <KeyPanel key={keyRound} client={client} onRead={setOwner} />
                                        )}
                                        {keyUnsuitable && <InternationalKeyAlert several={abroad < total} />}
                                        {abroad < total && <AlgorithmField value={algorithm} onChange={setAlgorithm} />}
                                    </div>
                                ),
                                complete: owner !== null && !keyUnsuitable,
                                // The private key never outlives the step it is needed for.
                                onLeave: forget,
                            },
                        ]}
                    />
                </>
            )}
            {statement && <TaxNumberStatement key={statement.text} text={statement.text} onAnswer={statement.answer} />}
        </div>
    );
}
