import { useLingui } from "@lingui/react/macro";
import { Flame } from "lucide-react";
import { useState, type SubmitEvent } from "react";
import { describeError } from "@/shared/api/problem";
import type { DestructionActDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";

/**
 * Props of {@link ExecuteActDialog}.
 */
export interface ExecuteActDialogProps {
    /** The approved act. */
    readonly act: DestructionActDto;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Closes it without destroying anything. */
    readonly onClose: () => void;
    /** Begins the destruction; a failure keeps the dialog open. */
    readonly onExecute: (number: string) => Promise<void>;
}

/**
 * The last question before the documents of an act are destroyed: the person types the number of the act.
 * @param props The props.
 * @returns The dialog.
 */
export function ExecuteActDialog({ act, open, onClose, onExecute }: ExecuteActDialogProps) {
    const { t } = useLingui();
    const [typed, setTyped] = useState("");
    const [wrong, setWrong] = useState(false);
    const [busy, setBusy] = useState(false);
    const { name } = act;
    const cases = act.cases.length;
    const documents = act.cases.reduce((sum, item) => sum + item.documentCount, 0);

    /**
     * Closes the window and forgets the number: the next opening asks for it again.
     */
    function close(): void {
        setTyped("");
        setWrong(false);
        onClose();
    }

    /**
     * Begins the destruction once the number is right.
     * @param event The submit event.
     */
    async function submit(event: SubmitEvent<HTMLFormElement>): Promise<void> {
        event.preventDefault();
        const number = typed.trim();
        setWrong(number !== name);
        if (number !== name) {
            event.currentTarget.querySelector("input")?.focus();
            return;
        }

        setBusy(true);
        try {
            await onExecute(number);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося почати знищення. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <Dialog open={open} onClose={close} locked={busy} title={t`Знищити документи за актом?`}>
            <form className={layout.stack} noValidate onSubmit={(event) => void submit(event)}>
                <Alert tone="danger" icon={Flame}>
                    {t`Буде знищено справ: ${cases}, документів: ${documents}. Файли, підписи й тексти документів видаляться назавжди. Зупинити знищення не можна.`}
                </Alert>
                <Field
                    label={t`Введіть номер акта: ${name}`}
                    required
                    error={wrong ? t`Номер не збігається. Введіть його так, як показано.` : undefined}
                >
                    {(ids) => (
                        <TextInput
                            {...ids}
                            className={layout.mono}
                            value={typed}
                            autoComplete="off"
                            onChange={(event) => {
                                setTyped(event.target.value);
                                setWrong(false);
                            }}
                        />
                    )}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={busy} onClick={close}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant="danger" icon={Flame} busy={busy}>
                        {t`Знищити назавжди`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
