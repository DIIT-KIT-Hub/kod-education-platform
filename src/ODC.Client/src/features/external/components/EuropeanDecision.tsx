import { useLingui } from "@lingui/react/macro";
import { CircleX, Download, Hourglass, Signature, X } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { SigningSessionDto } from "@/shared/api/schema";
import { SigningCancelledError } from "@/shared/signing/client";
import { asLevel, levelsOf, signatureName } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { toast } from "@/shared/ui/Toast";
import { externalSigningApi } from "@/features/external/api/externalSigningApi";
import type { Presence } from "@/features/external/lib/presence";
import { fileToSign, isOutdated, maxSignedDocumentBytes, sendSignedDocument } from "@/features/external/lib/signedElsewhere";
import { endsVisit, waitForTurn } from "@/features/external/lib/visit";
import styles from "./PublicPage.module.css";
import { RefusalDialog } from "./RefusalDialog";
import { SignedFileUpload, type UploadProblem } from "./SignedFileUpload";

/** How often the turn is renewed while the person signs in another program: well within the ten minutes it lasts. */
const renewalPause = 4 * 60_000;

/** The turn the page holds. */
interface HeldTurn {
    /** The session of the file the person was given. */
    readonly session: SigningSessionDto;
    /** Whether the turn was given up since. */
    readonly left: () => boolean;
}

/**
 * Props of {@link EuropeanDecision}.
 */
export interface EuropeanDecisionProps {
    /** Whether the page is still open. */
    readonly presence: Presence;
    /** Reads the document again; answers with the failure, or null. */
    readonly onChanged: () => Promise<Error | null>;
    /** Called once the person refused to sign. */
    readonly onRefused: () => void;
    /** Called when the server says that the visit is over. */
    readonly onClosed: () => void;
}

/**
 * The signature or the refusal of a person whose key was issued in the EU: they take the turn, download the file, sign it in
 * a program of their own and send it back. The turn is renewed while the page is open.
 * @param props The props.
 * @returns The card.
 */
export function EuropeanDecision({ presence, onChanged, onRefused, onClosed }: EuropeanDecisionProps) {
    const { t } = useLingui();
    const [turn, setTurn] = useState<HeldTurn | null>(null);
    const [starting, setStarting] = useState(false);
    const [waiting, setWaiting] = useState(false);
    const [sending, setSending] = useState(false);
    const [outdated, setOutdated] = useState(false);
    const [problem, setProblem] = useState<UploadProblem | null>(null);
    const [refusing, setRefusing] = useState(false);

    /**
     * Takes the turn, waiting for it while another signer holds it.
     */
    async function start(): Promise<void> {
        setStarting(true);
        setProblem(null);
        setOutdated(false);
        const left = presence.begin();
        try {
            const session = await waitForTurn(left, setWaiting);
            if (left()) {
                externalSigningApi.giveUpTurn().catch(() => undefined);
            } else {
                presence.begin(() => {
                    externalSigningApi.giveUpTurn().catch(() => undefined);
                    setTurn(null);
                });
                setTurn({ session, left });
            }
        } catch (failure) {
            if (endsVisit(failure)) {
                onClosed();
            } else if (!(failure instanceof SigningCancelledError)) {
                toast(describeError(failure, t`Не вдалося почати підписання. Спробуйте ще раз.`), { tone: "error" });
                await onChanged();
            }
        }

        setWaiting(false);
        setStarting(false);
    }

    /**
     * Lets the turn go, or stops waiting for it.
     */
    function putOff(): void {
        presence.leave();
        setWaiting(false);
        setOutdated(false);
        setProblem(null);
    }

    /**
     * Goes on with the newest signed version: what was downloaded before lacks the signature of another person.
     * @param held The turn.
     * @param session The new session.
     */
    function startOver(held: HeldTurn, session: SigningSessionDto): void {
        setTurn({ ...held, session });
        setOutdated(true);
        setProblem(null);
    }

    const renew = useEffectEvent(async (held: HeldTurn): Promise<void> => {
        try {
            const session = await externalSigningApi.takeTurn();
            if (held.left()) {
                externalSigningApi.giveUpTurn().catch(() => undefined);
            } else if (isOutdated(held.session, session)) {
                startOver(held, session);
            }
        } catch (failure) {
            // Anything else is told when the file is sent: the turn is asked for again then.
            if (endsVisit(failure)) {
                onClosed();
            }
        }
    });

    useEffect(() => {
        if (!turn || sending) {
            return undefined;
        }

        const timer = window.setInterval(() => void renew(turn), renewalPause);
        return () => window.clearInterval(timer);
    }, [turn, sending]);

    // Whatever takes the card away lets the turn go, so nobody waits for it in vain.
    useEffect(() => () => presence.leave(), [presence]);

    /**
     * Sends the signed file.
     * @param held The turn.
     * @param file The file.
     */
    async function send(held: HeldTurn, file: File): Promise<void> {
        setSending(true);
        setProblem(null);
        try {
            const newer = await sendSignedDocument(held.session, file);
            if (newer) {
                startOver(held, newer);
            } else {
                // The stored signature ended the turn on the server: there is nothing to give up.
                presence.begin();
                setTurn(null);
                if (await onChanged()) {
                    toast(t`Ваш підпис збережено, але сторінку не вдалося оновити. Оновіть її, щоб завантажити підписаний файл.`, {
                        tone: "error",
                    });
                }
            }
        } catch (failure) {
            if (endsVisit(failure)) {
                onClosed();
            } else if (failure instanceof ApiError && failure.status === 409 && failure.code !== "signing_turn") {
                // The document itself is another one by now, so the file signed here is of no use.
                toast(failure.message, { tone: "error" });
                putOff();
                await onChanged();
            } else {
                setProblem({
                    title:
                        failure instanceof ApiError && failure.status === 503
                            ? t`Зараз не вдалося перевірити підпис`
                            : t`Підписаний файл не прийнято`,
                    text: describeError(failure, t`Не вдалося надіслати файл. Виберіть його ще раз і спробуйте знову.`),
                });
            }
        }

        setSending(false);
    }

    return (
        <Card title={t`Ваш підпис`} subtitle={t`Прочитайте документ, перш ніж підписувати.`}>
            <div className={layout.stack}>
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Ви підписуєте файл у своїй програмі та надсилаєте його сюди. Ваш ключ і пароль до кабінету не потрапляють.`}
                </p>
                {outdated && (
                    <Alert icon={Hourglass} title={t`Тим часом документ підписав інший підписант`}>
                        {t`Завантажте файл ще раз і додайте свій підпис до нього. Файл, завантажений раніше, уже не підійде.`}
                    </Alert>
                )}
                {waiting && (
                    <Alert icon={Hourglass} title={t`Зараз документ підписує інший підписант`}>
                        {t`Не закривайте сторінку: підписання продовжиться, щойно він завершить.`}
                    </Alert>
                )}
                {turn && (
                    <>
                        <FileSteps session={turn.session} />
                        <SignedFileUpload
                            key={turn.session.baseSignatureId ?? "first"}
                            pdf={turn.session.profile.format === "PAdES"}
                            maxBytes={maxSignedDocumentBytes}
                            action={t`Надіслати підписаний файл`}
                            busy={sending}
                            problem={problem}
                            onChoose={() => setProblem(null)}
                            onSend={(file) => void send(turn, file)}
                        />
                    </>
                )}
                <div className={layout.cluster}>
                    {!turn && (
                        <Button icon={Signature} busy={starting} onClick={() => void start()}>
                            {t`Почати підписання`}
                        </Button>
                    )}
                    {(turn !== null || waiting) && (
                        <Button variant="secondary" icon={X} disabled={sending} onClick={putOff}>
                            {t`Підписати пізніше`}
                        </Button>
                    )}
                    <Button variant="dangerQuiet" icon={CircleX} disabled={starting || sending} onClick={() => setRefusing(true)}>
                        {t`Відмовитися від підпису`}
                    </Button>
                </div>
            </div>
            <RefusalDialog open={refusing} onClose={() => setRefusing(false)} onRefused={onRefused} onClosed={onClosed} />
        </Card>
    );
}

/**
 * Props of {@link FileSteps}.
 */
interface FileStepsProps {
    /** The signing session: which file is signed and how. */
    readonly session: SigningSessionDto;
}

/**
 * The file to sign and what the signature must be. It takes the focus as it appears: the button that led here is gone.
 * @param props The props.
 * @returns The steps.
 */
function FileSteps({ session }: FileStepsProps) {
    const { t } = useLingui();
    const steps = useRef<HTMLOListElement>(null);
    const { format, international } = session.profile;
    const level = asLevel(format, session.profile.level, international);
    const title = levelsOf(format, level).find((item) => item.id === level)?.title;
    const levelName = title ? t(title) : level;
    const name = signatureName(format, level);

    useEffect(() => {
        steps.current?.focus();
    }, []);

    return (
        <>
            <ol ref={steps} tabIndex={-1} className={styles.list}>
                <li>
                    <div className={layout.stack}>
                        <span>
                            {session.baseSignatureId
                                ? t`Завантажте файл, у якому вже є підписи інших людей. Ваш підпис буде додано до них.`
                                : t`Завантажте файл, який потрібно підписати.`}
                        </span>
                        <div>
                            <ButtonLink href={fileToSign(session)} download="" icon={Download}>
                                {t`Завантажити файл для підписання`}
                            </ButtonLink>
                        </div>
                    </div>
                </li>
                <li>
                    <div className={layout.stack}>
                        <span>{t`Підпишіть саме цей файл у своїй програмі. Вимоги до підпису:`}</span>
                        <ul className={styles.list}>
                            <li>{t`Формат: ${name}.`}</li>
                            <li>{t`Рівень, не нижчий за такий: ${levelName}.`}</li>
                            <li>{t`Кваліфікований сертифікат із тим самим ідентифікатором особи, що й для заяви, і кваліфікована позначка часу.`}</li>
                            <li>{t`Додайте один підпис і нічого іншого у файлі не змінюйте.`}</li>
                            {format === "PAdES" && <li>{t`Підпис має бути невидимим: без позначки на сторінці.`}</li>}
                        </ul>
                    </div>
                </li>
                <li>{t`Поверніться на цю сторінку й надішліть підписаний файл.`}</li>
            </ol>
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Не закривайте цю сторінку, поки підписуєте: інші підписанти чекають, доки Ви завершите.`}
            </p>
        </>
    );
}
