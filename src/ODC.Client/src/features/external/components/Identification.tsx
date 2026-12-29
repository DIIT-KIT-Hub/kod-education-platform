import { useLingui } from "@lingui/react/macro";
import { BadgeCheck, SlidersHorizontal } from "lucide-react";
import { useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { ExternalVisitDto } from "@/shared/api/schema";
import { SigningCancelledError, SigningError, type KeyOwner, type SignAlgorithm, type SigningClient } from "@/shared/signing/client";
import { useKeyIdleLimit } from "@/shared/signing/keyIdle";
import { KeyPanel, OwnerCard } from "@/shared/signing/KeyPanel";
import { AlgorithmField } from "@/shared/signing/SignatureChoice";
import { TaxNumberStatement } from "@/shared/signing/TaxNumberStatement";
import { TaxNumberStatementUnreadable } from "@/shared/signing/taxNumberConfirmation";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Disclosure } from "@/shared/ui/Disclosure";
import { toast } from "@/shared/ui/Toast";
import type { Presence } from "@/features/external/lib/presence";
import { endsVisit, proveIdentity } from "@/features/external/lib/visit";
import { PublicHeading } from "./PublicPage";

/**
 * What the steps of a visit share.
 */
export interface VisitStepProps {
    /** The worker client of the visit. */
    readonly client: SigningClient;
    /** The owner of the key the worker holds, or null without one. */
    readonly owner: KeyOwner | null;
    /** Called when a key was read or let go. */
    readonly onOwner: (owner: KeyOwner | null) => void;
    /** The algorithm of a DSTU 4145 key. */
    readonly algorithm: SignAlgorithm;
    /** Called with another algorithm. */
    readonly onAlgorithm: (algorithm: SignAlgorithm) => void;
    /** Called when the server says that the visit is over. */
    readonly onClosed: () => void;
    /** Whether the page is still open. */
    readonly presence: Presence;
    /** Whether the key is at work. */
    readonly busy: boolean;
    /** Called when the key begins its work and when it ended. */
    readonly onBusyChange: (busy: boolean) => void;
}

/**
 * Props of {@link Identification}.
 */
export interface IdentificationProps extends VisitStepProps {
    /** The visit: who invites and by what the key is recognized. */
    readonly visit: ExternalVisitDto;
    /** Called once the server recognized the key. */
    readonly onProven: () => Promise<void>;
}

/** The statement on the screen with what its answer goes to. */
interface PendingStatement {
    /** The text. */
    readonly text: string;
    /** Takes the answer. */
    readonly answer: (agreed: boolean) => void;
}

/**
 * The step before the document: the person shows by their key that the invitation is theirs. Whoever only read the letter
 * learns nothing of the document here.
 * @param props The props.
 * @returns The step.
 */
export function Identification({
    client,
    owner,
    onOwner,
    algorithm,
    onAlgorithm,
    onClosed,
    presence,
    busy,
    onBusyChange,
    visit,
    onProven,
}: IdentificationProps) {
    const { t } = useLingui();
    const [problem, setProblem] = useState<string | null>(null);
    const [statement, setStatement] = useState<PendingStatement | null>(null);
    const { organization } = visit;

    /**
     * Shows the statement and waits for the answer.
     * @param text The statement.
     * @returns Whether the person agreed to sign it.
     */
    function approve(text: string): Promise<boolean> {
        return new Promise((resolve) => {
            setStatement({
                text,
                answer: (agreed) => {
                    setStatement(null);
                    resolve(agreed);
                },
            });
        });
    }

    /**
     * Lets the key go, so that another one can be read.
     */
    function forget(): void {
        client.resetKey().catch(() => undefined);
        onOwner(null);
    }

    // The statement waits for the person, not for the key, whatever is under way: unanswered, it is not signed.
    useKeyIdleLimit(owner !== null && statement !== null, () => {
        statement?.answer(false);
        forget();
    });

    /**
     * Tells why the key did not prove who the person is.
     * @param failure The failure.
     */
    function explain(failure: unknown): void {
        if (failure instanceof SigningCancelledError) {
            return;
        }

        if (endsVisit(failure)) {
            onClosed();
        } else if (failure instanceof TaxNumberStatementUnreadable) {
            toast(t`Заяву не вдалося показати саме такою, якою її буде підписано, тому її не підписано.`, { tone: "error" });
        } else if (failure instanceof ApiError && (failure.status === 400 || failure.code === "too_many_attempts")) {
            // The key itself is not suitable, or too many of them were not: the reason stays on the page.
            setProblem(failure.message);
            forget();
        } else {
            toast(
                describeError(
                    failure,
                    failure instanceof SigningError ? failure.message : t`Не вдалося підтвердити особу. Спробуйте ще раз.`,
                ),
                {
                    tone: "error",
                },
            );
        }
    }

    /**
     * Signs the statement and sends it.
     */
    async function confirm(): Promise<void> {
        onBusyChange(true);
        setProblem(null);
        try {
            if (await proveIdentity(client, algorithm, approve, presence.begin())) {
                await onProven();
            }
        } catch (failure) {
            explain(failure);
        } finally {
            onBusyChange(false);
        }
    }

    return (
        <>
            <PublicHeading title={t`Підтвердьте особу`} focus>
                {t`${organization} запрошує Вас підписати документ. Щоб відкрити його, зчитайте свій ключ електронного підпису.`}
            </PublicHeading>

            <Card title={t`Ваш ключ`} subtitle={t`Ключ і пароль не залишають цей пристрій: підпис створюється у браузері.`}>
                <div className={layout.stack}>
                    {problem && (
                        <Alert tone="danger" title={t`Цим ключем особу не підтверджено`}>
                            {problem}
                        </Alert>
                    )}
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {visit.needsTaxNumber && visit.needsEdrpou
                            ? t`Кабінет порівняє РНОКПП і код ЄДРПОУ в сертифікаті ключа з тими, які вказав відправник.`
                            : visit.needsEdrpou
                              ? t`Кабінет порівняє код ЄДРПОУ в сертифікаті ключа з тим, який вказав відправник: потрібен ключ представника організації.`
                              : t`Кабінет порівняє РНОКПП у сертифікаті ключа з тим, який вказав відправник.`}
                    </p>
                    {owner ? (
                        <>
                            <OwnerCard owner={owner} busy={busy} onForget={forget} />
                            <Disclosure icon={SlidersHorizontal} title={t`Параметри підпису`}>
                                <AlgorithmField value={algorithm} onChange={onAlgorithm} />
                            </Disclosure>
                            <div>
                                <Button icon={BadgeCheck} busy={busy} onClick={() => void confirm()}>
                                    {t`Підтвердити особу`}
                                </Button>
                            </div>
                        </>
                    ) : (
                        <KeyPanel client={client} onRead={onOwner} />
                    )}
                </div>
            </Card>

            {statement && (
                <TaxNumberStatement
                    key={statement.text}
                    text={statement.text}
                    title={t`Підписати заяву для підтвердження особи?`}
                    description={t`Ваш ключ підписує цю заяву, щоб кабінет переконався, що запрошення надіслано саме Вам. Документ Ви підпишете окремо, коли прочитаєте його. Підписано буде саме цей текст.`}
                    onAnswer={statement.answer}
                />
            )}
        </>
    );
}
