import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowRight, Signature } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import { profileKeys } from "@/shared/session/profile";
import { SigningCancelledError, SigningClient, SigningError, type KeyOwner, type SignAlgorithm } from "@/shared/signing/client";
import { defaultAlgorithm } from "@/shared/signing/formats";
import { KeyPanel, OwnerCard } from "@/shared/signing/KeyPanel";
import { AlgorithmField } from "@/shared/signing/SignatureChoice";
import {
    confirmTaxNumber,
    fromBase64,
    statementText,
    TaxNumberStatementDeclined,
    TaxNumberStatementUnreadable,
    toBase64,
} from "@/shared/signing/taxNumberConfirmation";
import { TaxNumberStatement } from "@/shared/signing/TaxNumberStatement";
import { TaxNumberStatus } from "@/shared/signing/TaxNumberStatus";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Progress } from "@/shared/ui/Progress";
import { toast } from "@/shared/ui/Toast";
import { acquaintanceApi } from "@/features/documents/api/acquaintanceApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import styles from "./AcquaintanceSigningDialog.module.css";
import { keyIdleLimit } from "./SeveralSigning";

/** The name the statement is signed under (inside the signature it names nothing the server reads). */
const statementName = "odc-acquaintance.txt";

/**
 * Props of {@link AcquaintanceSigningDialog}.
 */
export interface AcquaintanceSigningDialogProps {
    /** The document. */
    readonly documentId: string;
    /** The round that asks. */
    readonly roundId: string;
    /** The registered SHA-256 of the file the person read. */
    readonly fileSha256: string;
    /** Whether the window is open. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * The window in which a person signs that they have read a document: a statement in words, never the document itself.
 * @param props The props.
 * @returns The window.
 */
export function AcquaintanceSigningDialog({ open, onClose, ...signing }: AcquaintanceSigningDialogProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);
    return (
        <Dialog
            open={open}
            wide
            locked={busy}
            onClose={onClose}
            title={t`Ознайомитися під підпис`}
            description={t`Ви підпишете заяву про те, що прочитали документ. Це не підпис самого документа й не згода з його змістом.`}
        >
            {open && <AcquaintanceSigning {...signing} onBusyChange={setBusy} onClose={onClose} />}
        </Dialog>
    );
}

/**
 * Props of {@link AcquaintanceSigning}.
 */
interface AcquaintanceSigningProps extends Omit<AcquaintanceSigningDialogProps, "open"> {
    /** Told when the window must not be closed, and when it may be again. */
    readonly onBusyChange: (busy: boolean) => void;
}

/** The statement of the server, as it is shown and signed. */
interface Statement {
    /** The server's proof of what it issued. */
    readonly token: string;
    /** The bytes the key signs. */
    readonly data: Uint8Array<ArrayBuffer>;
    /** The same bytes as text. */
    readonly text: string;
}

/**
 * Reads the key, shows the statement whole and signs exactly it. The key stays in the worker of this window and is released
 * after the signature, after {@link keyIdleLimit} without a movement, and when the window or the page is left.
 * @param props The props.
 * @returns The content of the window.
 */
function AcquaintanceSigning({ documentId, roundId, fileSha256, onBusyChange, onClose }: AcquaintanceSigningProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [client] = useState(() => new SigningClient());
    const [owner, setOwner] = useState<KeyOwner | null>(null);
    const [keyRound, setKeyRound] = useState(0);
    const [algorithm, setAlgorithm] = useState<SignAlgorithm>(defaultAlgorithm);
    const [binding, setBinding] = useState<{ readonly text: string; readonly answer: (agreed: boolean) => void } | null>(null);
    const [statement, setStatement] = useState<Statement | null>(null);
    const [agreed, setAgreed] = useState(false);
    const [running, setRunning] = useState(false);
    // Whether the window was left: what was started in it signs and sends nothing more.
    const gone = useRef(false);
    const shown = useRef<HTMLPreElement>(null);

    /**
     * Releases the key in the worker and forgets the statement it would sign.
     */
    function forget(): void {
        setOwner(null);
        setStatement(null);
        setAgreed(false);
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

    const release = useEffectEvent(forget);

    useEffect(() => {
        gone.current = false;
        // As a task: the first mount of a development double run must not start a worker that is ended at once.
        const timer = setTimeout(start, 0);
        window.addEventListener("pagehide", release);
        return () => {
            gone.current = true;
            clearTimeout(timer);
            window.removeEventListener("pagehide", release);
            release();
            client.dispose();
        };
    }, [client]);

    useEffect(() => {
        onBusyChange(running);
        return () => onBusyChange(false);
    }, [running, onBusyChange]);

    const expire = useEffectEvent(() => {
        binding?.answer(false);
        forget();
        toast(t`Ключ вивільнено, бо Ви довго нічого не робили. Щоб продовжити, зчитайте його ще раз.`, { tone: "info" });
    });

    // A key nobody uses is not kept: any movement of the person counts.
    const keyWaits = owner !== null;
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

    // The pressed button goes away with the key: the focus goes to the statement to be read.
    const reading = statement !== null;
    useEffect(() => {
        if (reading) {
            shown.current?.focus();
        }
    }, [reading]);

    /**
     * Shows the statement binding the taxpayer number and waits for the person's answer.
     * @param text The statement, exactly as it will be signed.
     * @returns Whether the person agreed to sign it.
     */
    function approveBinding(text: string): Promise<boolean> {
        return new Promise((resolve) => {
            setBinding({
                text,
                answer: (answer) => {
                    setBinding(null);
                    resolve(answer);
                },
            });
        });
    }

    /**
     * Tells why nothing was signed and, when the round was closed or the document changed, reads the card again.
     * @param failure The failure.
     */
    function showProblem(failure: unknown): void {
        if (gone.current || failure instanceof SigningCancelledError) {
            return;
        }

        if (failure instanceof TaxNumberStatementDeclined) {
            toast(t`Ви не підписали заяву про РНОКПП, тому ознайомлення не підтверджено.`, { tone: "warning" });
        } else if (failure instanceof TaxNumberStatementUnreadable) {
            toast(t`Заяву не вдалося показати саме такою, якою її буде підписано, тому її не підписано.`, { tone: "error" });
        } else {
            toast(
                describeError(
                    failure,
                    failure instanceof SigningError ? failure.message : t`Не вдалося підписати заяву. Спробуйте ще раз.`,
                ),
                {
                    tone: "error",
                },
            );
        }

        if (failure instanceof ApiError && failure.status === 409) {
            void refreshDocuments(queryClient);
        }
    }

    /**
     * Binds the taxpayer number when it is not bound yet, then asks for the statement of this acquaintance.
     */
    async function prepare(): Promise<void> {
        setRunning(true);
        try {
            const boundNow = await confirmTaxNumber(
                (challenge) => client.init().then(() => client.sign("CAdES", "Enveloped", "BES", algorithm, challenge, null)),
                approveBinding,
            );
            if (boundNow) {
                void queryClient.invalidateQueries({ queryKey: profileKeys.all });
            }

            const issued = await acquaintanceApi.statement(documentId, roundId, fileSha256);
            const data = fromBase64(issued.data);
            const text = statementText(data);
            if (!gone.current) {
                setStatement({ token: issued.token, data, text });
            }
        } catch (failure) {
            showProblem(failure);
        } finally {
            setRunning(false);
        }
    }

    /**
     * Signs the statement on the screen, releases the key and sends the signature.
     * @param issued The statement.
     */
    async function sign(issued: Statement): Promise<void> {
        setRunning(true);
        try {
            const signed = await client.sign(
                "CAdES",
                "Enveloped",
                "BES",
                algorithm,
                [{ name: statementName, data: issued.data.buffer }],
                null,
            );
            if (gone.current) {
                return;
            }

            // The key is not needed for the sending.
            forget();
            await acquaintanceApi.sign(documentId, roundId, issued.token, toBase64(signed.signature));
            toast(t`Ознайомлення підтверджено Вашим підписом`);
            onClose();
            await refreshDocuments(queryClient);
        } catch (failure) {
            showProblem(failure);
        } finally {
            setRunning(false);
        }
    }

    return (
        <div className={layout.stackLg}>
            <TaxNumberStatus target="document" />
            {owner ? (
                <OwnerCard owner={owner} onForget={forget} busy={running} />
            ) : running ? (
                // The key is released already and the signature is on its way.
                <Progress />
            ) : (
                <KeyPanel key={keyRound} client={client} onRead={setOwner} />
            )}
            {owner && !statement && (
                <>
                    <AlgorithmField value={algorithm} onChange={setAlgorithm} />
                    <DialogActions>
                        <Button iconEnd={ArrowRight} busy={running} onClick={() => void prepare()}>
                            {t`Перейти до заяви`}
                        </Button>
                    </DialogActions>
                </>
            )}
            {owner && statement && (
                <>
                    {/* A scrollable region takes the keyboard's focus. */}
                    <pre ref={shown} className={styles.statement} role="region" aria-label={t`Текст заяви про ознайомлення`} tabIndex={0}>
                        {statement.text}
                    </pre>
                    <Checkbox checked={agreed} disabled={running} onChange={(event) => setAgreed(event.target.checked)}>
                        {t`Заяву прочитано, підписую саме її`}
                    </Checkbox>
                    <DialogActions>
                        <Button icon={Signature} busy={running} disabled={!agreed} onClick={() => void sign(statement)}>
                            {t`Підписати заяву`}
                        </Button>
                    </DialogActions>
                </>
            )}
            {binding && <TaxNumberStatement key={binding.text} text={binding.text} onAnswer={binding.answer} />}
        </div>
    );
}
