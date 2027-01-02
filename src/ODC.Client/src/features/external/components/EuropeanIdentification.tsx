import { useLingui } from "@lingui/react/macro";
import { Download } from "lucide-react";
import { useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { ExternalChallengeDto } from "@/shared/api/schema";
import { formatClock } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { toast } from "@/shared/ui/Toast";
import { externalSigningApi } from "@/features/external/api/externalSigningApi";
import { maxStatementBytes, saveStatement, sendStatement } from "@/features/external/lib/signedElsewhere";
import { endsVisit } from "@/features/external/lib/visit";
import { PublicHeading } from "./PublicPage";
import styles from "./PublicPage.module.css";
import { SignedFileUpload, type UploadProblem } from "./SignedFileUpload";

/**
 * Props of {@link EuropeanIdentification}.
 */
export interface EuropeanIdentificationProps {
    /** The organization that invites. */
    readonly organization: string;
    /** Called once the server recognized the certificate. */
    readonly onProven: () => Promise<void>;
    /** Called when the server says that the visit is over. */
    readonly onClosed: () => void;
}

/**
 * The step before the document for a person whose key was issued in the EU: the browser cannot use such a key, so they
 * download a statement, sign it in a program of their own and send it back.
 * @param props The props.
 * @returns The step.
 */
export function EuropeanIdentification({ organization, onProven, onClosed }: EuropeanIdentificationProps) {
    const { t } = useLingui();
    const [statement, setStatement] = useState<ExternalChallengeDto | null>(null);
    const [busy, setBusy] = useState<"download" | "send" | null>(null);
    const [problem, setProblem] = useState<UploadProblem | null>(null);
    const until = statement ? formatClock(statement.expiresAt) : "";
    const pdf = statement?.format === "PAdES";

    /**
     * Asks for a statement and saves it. A new one replaces the former.
     */
    async function download(): Promise<void> {
        setBusy("download");
        setProblem(null);
        try {
            const next = await externalSigningApi.challenge();
            saveStatement(next);
            setStatement(next);
        } catch (failure) {
            if (endsVisit(failure)) {
                onClosed();
            } else {
                toast(describeError(failure, t`Не вдалося завантажити заяву. Спробуйте ще раз.`), { tone: "error" });
            }
        }

        setBusy(null);
    }

    /**
     * Sends the signed statement.
     * @param signed The statement it was made from.
     * @param file The signed file.
     */
    async function send(signed: ExternalChallengeDto, file: File): Promise<void> {
        setBusy("send");
        setProblem(null);
        try {
            await sendStatement(signed, file);
            await onProven();
        } catch (failure) {
            if (endsVisit(failure)) {
                onClosed();
            } else {
                setProblem({
                    title:
                        failure instanceof ApiError && failure.status === 503
                            ? t`Зараз не вдалося перевірити підпис`
                            : t`Особу не підтверджено`,
                    text: describeError(failure, t`Не вдалося надіслати файл. Виберіть його ще раз і спробуйте знову.`),
                });
            }
        }

        setBusy(null);
    }

    return (
        <>
            <PublicHeading title={t`Підтвердьте особу`} focus>
                {t`${organization} запрошує Вас підписати документ. Щоб відкрити його, підпишіть коротку заяву своїм ключем, виданим у ЄС.`}
            </PublicHeading>

            <Card
                title={t`Заява для підтвердження особи`}
                subtitle={t`Ви підписуєте у своїй програмі, тому Ваш ключ і пароль до кабінету не потрапляють.`}
            >
                <div className={layout.stack}>
                    <ol className={styles.list}>
                        <li>{t`Завантажте файл із заявою.`}</li>
                        <li>{t`Підпишіть саме цей файл у своїй програмі кваліфікованим сертифікатом.`}</li>
                        <li>{t`Поверніться на цю сторінку й надішліть підписаний файл.`}</li>
                    </ol>
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Кабінет порівняє ідентифікатор у сертифікаті з тим, який вказав відправник. Документ Ви підпишете окремо, коли прочитаєте його.`}
                    </p>
                    <div>
                        <Button
                            icon={Download}
                            variant={statement ? "secondary" : "primary"}
                            busy={busy === "download"}
                            disabled={busy === "send"}
                            onClick={() => void download()}
                        >
                            {statement ? t`Завантажити нову заяву` : t`Завантажити заяву`}
                        </Button>
                    </div>
                    {statement && (
                        <>
                            <p role="status">
                                {t`Заяву завантажено. Надішліть її підписаною до ${until} за київським часом. Якщо не встигнете, завантажте нову.`}
                            </p>
                            <p>
                                {pdf
                                    ? t`Створіть у цьому PDF невидимий підпис у форматі PAdES: без позначки на сторінці та без інших змін у файлі.`
                                    : t`Підпишіть цей текстовий файл у контейнері ASiC-E з підписом XAdES. Не змінюйте сам файл і його назву.`}
                            </p>
                            <SignedFileUpload
                                key={statement.challenge}
                                pdf={pdf}
                                maxBytes={maxStatementBytes}
                                action={t`Надіслати підписану заяву`}
                                busy={busy === "send"}
                                problem={problem}
                                onChoose={() => setProblem(null)}
                                onSend={(file) => void send(statement, file)}
                            />
                        </>
                    )}
                </div>
            </Card>
        </>
    );
}
