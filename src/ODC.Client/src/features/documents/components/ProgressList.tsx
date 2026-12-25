import { useLingui } from "@lingui/react/macro";
import { Check, X } from "lucide-react";
import { numberLabel } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import type { Progress } from "@/features/documents/lib/inTurn";
import type { AskedRole } from "@/features/documents/lib/selection";
import styles from "./SeveralDocuments.module.css";

/**
 * Props of {@link ProgressList}.
 */
export interface ProgressListProps {
    /** What is done with the documents. */
    readonly asked: AskedRole | "File" | "Seal";
    /** The documents, in their order. */
    readonly documents: readonly { readonly id: string; readonly title: string; readonly registrationNumber: string | null }[];
    /** How far each one is; one without an entry waits. */
    readonly progress: Readonly<Record<string, Progress>>;
    /** Whether the work goes on: a waiting document will still have its turn. */
    readonly running: boolean;
}

/**
 * The documents acted on one after another, each with its state and why it was refused.
 * @param props The props.
 * @returns The list.
 */
export function ProgressList({ asked, documents, progress, running }: ProgressListProps) {
    const { t } = useLingui();
    const words = {
        Sign: { running: t`Підписуємо…`, done: t`Підписано`, refused: t`Не підписано` },
        Seal: { running: t`Накладаємо печатку…`, done: t`Печатку накладено`, refused: t`Печатку не накладено` },
        Approve: { running: t`Погоджуємо…`, done: t`Погоджено`, refused: t`Не погоджено` },
        Acknowledge: { running: t`Підтверджуємо…`, done: t`Ознайомлено`, refused: t`Не підтверджено` },
        File: { running: t`Кладемо до справи…`, done: t`У справі`, refused: t`Не покладено` },
    }[asked];

    return (
        <ol className={styles.list}>
            {documents.map(({ id, title, registrationNumber: number }) => {
                const { state, message } = progress[id] ?? { state: "waiting", message: undefined };
                return (
                    <li key={id} className={styles.row}>
                        <div className={styles.about}>
                            <strong>{title}</strong>
                            <span className={[layout.textSm, layout.muted].join(" ")}>{t(numberLabel(number))}</span>
                            {message && <span className={styles.problem}>{message}</span>}
                        </div>
                        {state === "waiting" && <Badge tone="outline">{running ? t`Очікує` : t`Не розпочато`}</Badge>}
                        {state === "running" && <Badge dot>{words.running}</Badge>}
                        {state === "done" && (
                            <Badge tone="success" icon={Check}>
                                {words.done}
                            </Badge>
                        )}
                        {state === "refused" && (
                            <Badge tone="danger" icon={X}>
                                {words.refused}
                            </Badge>
                        )}
                    </li>
                );
            })}
        </ol>
    );
}
