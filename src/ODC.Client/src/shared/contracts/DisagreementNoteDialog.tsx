import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { contractsApi, refreshContracts } from "./contractsApi";
import { disagreementNoteLimit } from "./disagreements";

/**
 * Props of {@link DisagreementNoteDialog}.
 */
export interface DisagreementNoteDialogProps {
    /** The document of the contract. */
    readonly documentId: string;
    /** The saved note, or null. */
    readonly note: string | null;
    /** When the shown card was changed. */
    readonly shownChangedAt: string;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * Changes the note on the disagreements. It is mounted for one change, so every opening begins with the saved note.
 * @param props The props.
 * @returns The window.
 */
export function DisagreementNoteDialog({ documentId, note, shownChangedAt, onClose }: DisagreementNoteDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [text, setText] = useState(note ?? "");
    const [saving, setSaving] = useState(false);

    /**
     * Saves the note; an empty one is removed. When the card has changed meanwhile, the page shows it as it is now.
     */
    async function save(): Promise<void> {
        if (saving) {
            return;
        }

        setSaving(true);
        try {
            await contractsApi.noteDisagreements(documentId, { note: text.trim() || null, shownChangedAt });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти нотатку. Спробуйте ще раз.`), { tone: "error" });
            setSaving(false);
            if (failure instanceof ApiError && failure.status === 409) {
                onClose();
                await refreshContracts(queryClient);
            }

            return;
        }

        onClose();
        toast(t`Нотатку збережено`);
        await refreshContracts(queryClient);
    }

    return (
        <Dialog
            open
            locked={saving}
            onClose={onClose}
            title={t`Нотатка про розбіжності`}
            description={t`Її бачать ті, хто веде договір. Учасники маршруту її не бачать.`}
        >
            <form
                className={layout.stack}
                noValidate
                onSubmit={(event) => {
                    event.preventDefault();
                    void save();
                }}
            >
                <Field label={t`Нотатка`}>
                    {(ids) => (
                        <Textarea {...ids} maxLength={disagreementNoteLimit} value={text} onChange={(event) => setText(event.target.value)} />
                    )}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Save} busy={saving}>
                        {t`Зберегти нотатку`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
