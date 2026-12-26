import { useLingui } from "@lingui/react/macro";
import { Signature } from "lucide-react";
import { useState } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog } from "@/shared/ui/Dialog";
import styles from "./Signing.module.css";

/**
 * Props of {@link TaxNumberStatement}.
 */
export interface TaxNumberStatementProps {
    /** The statement the key is about to sign, exactly as it will be signed. */
    readonly text: string;
    /** The heading of another statement than the one of the taxpayer number (a person without an account proves who they are). */
    readonly title?: string;
    /** What that statement is for. */
    readonly description?: string;
    /** Called with the person's answer: `true` to sign the statement, `false` to sign nothing. */
    readonly onAnswer: (agreed: boolean) => void;
}

/**
 * Shows the statement that binds the person's taxpayer number (РНОКПП) to their account, whole, before their key signs
 * it (reviews R2-W02, R3-W06, R6-W01: the key signed it unseen). It is signed only after the person ticked that they read
 * it and pressed «Підписати заяву»; closing the window signs nothing. Mount it with the text as its `key`, so every
 * statement starts unticked.
 * @param props The props.
 * @returns The dialog.
 */
export function TaxNumberStatement({ text, title, description, onAnswer }: TaxNumberStatementProps) {
    const { t } = useLingui();
    const [read, setRead] = useState(false);
    const [answered, setAnswered] = useState(false);

    /**
     * Gives the answer once: the dialog closes with it.
     * @param agreed Whether the person agreed to sign the statement.
     */
    function answer(agreed: boolean): void {
        if (!answered) {
            setAnswered(true);
            onAnswer(agreed);
        }
    }

    return (
        <Dialog
            open={!answered}
            onClose={() => answer(false)}
            wide
            title={title ?? t`Підписати заяву про РНОКПП?`}
            description={
                description ??
                t`Перед першим підписом у кабінеті Ваш ключ один раз підписує цю заяву: так кабінет переконується, що РНОКПП у Вашому обліковому записі належить Вам. Підписано буде саме цей текст.`
            }
            actions={
                <>
                    <Button variant="secondary" onClick={() => answer(false)}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={Signature} disabled={!read} onClick={() => answer(true)}>
                        {t`Підписати заяву`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                {/* The statement may be longer than its frame: the keyboard scrolls it. */}
                <pre className={styles.statement} role="region" aria-label={t`Текст заяви`} tabIndex={0}>
                    {text}
                </pre>
                <Checkbox checked={read} onChange={(event) => setRead(event.target.checked)}>
                    {t`Заяву прочитано, підписую саме її`}
                </Checkbox>
            </div>
        </Dialog>
    );
}
