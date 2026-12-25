import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { BookOpenCheck } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { AcquaintanceCountDto } from "@/shared/api/schema";
import { formatNumber, kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { acquaintanceApi, recipientCountQuery } from "@/features/documents/api/acquaintanceApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { recipientsBody, type ChosenRecipient } from "@/features/documents/lib/recipients";
import { RecipientsField } from "./RecipientsField";

/** The longest note (matches AcquaintanceRound.NoteMaxLength). */
const maxNote = 500;

/**
 * Props of {@link StartAcquaintanceDialog}.
 */
export interface StartAcquaintanceDialogProps {
    /** The document. */
    readonly documentId: string;
    /** Whether the window is open. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * Sends a completed document to be read: who reads it (with the number of people the choice comes to), until when, a note,
 * and whether everybody signs their acknowledgement.
 * @param props The props.
 * @returns The window.
 */
export function StartAcquaintanceDialog({ documentId, open, onClose }: StartAcquaintanceDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [recipients, setRecipients] = useState<readonly ChosenRecipient[]>([]);
    const [dueDay, setDueDay] = useState("");
    const [note, setNote] = useState("");
    const [requiresSignature, setRequiresSignature] = useState(false);
    const [saving, setSaving] = useState(false);
    const count = useQuery(recipientCountQuery(documentId, recipientsBody(recipients), requiresSignature));
    // The numbers of the former choice stay on the screen while the new one is counted, but allow nothing.
    const counted = recipients.length > 0 && !count.isPlaceholderData ? count.data : undefined;
    const ready = counted !== undefined && counted.count > 0 && counted.count <= counted.limit;

    /**
     * Closes the window and forgets what was entered in it.
     */
    function close(): void {
        setRecipients([]);
        setDueDay("");
        setNote("");
        setRequiresSignature(false);
        onClose();
    }

    /**
     * Starts the round.
     */
    async function start(): Promise<void> {
        if (!ready || saving) {
            return;
        }

        setSaving(true);
        try {
            await acquaintanceApi.start(documentId, {
                recipients: recipientsBody(recipients),
                dueDay: dueDay || null,
                note: note.trim() || null,
                requiresSignature,
            });
            toast(t`Документ надіслано на ознайомлення`);
            close();
            await refreshDocuments(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося надіслати документ на ознайомлення. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setSaving(false);
        }
    }

    return (
        <Dialog
            open={open}
            wide
            locked={saving}
            onClose={close}
            title={t`Ознайомити з документом`}
            description={t`Вибрані працівники побачать цей документ із додатками й підтвердять, що прочитали його.`}
            actions={
                <>
                    <Button variant="ghost" disabled={saving} onClick={close}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={BookOpenCheck} busy={saving} disabled={!ready} onClick={() => void start()}>
                        {t`Надіслати на ознайомлення`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                <RecipientsField value={recipients} onChange={setRecipients} disabled={saving} />
                <div role="status">{recipients.length > 0 && count.data && <Count count={count.data} />}</div>
                <Field label={t`Ознайомитися до (необов'язково)`} hint={t`Кабінет нагадає тим, хто не встиг.`}>
                    {(control) => <DatePicker {...control} value={dueDay} onChange={setDueDay} min={kyivDay(new Date())} />}
                </Field>
                <Field label={t`Примітка (необов'язково)`} hint={t`Її побачить кожен, кого просять ознайомитися.`}>
                    {(control) => (
                        <Textarea {...control} value={note} maxLength={maxNote} onChange={(event) => setNote(event.currentTarget.value)} />
                    )}
                </Field>
                <Checkbox
                    checked={requiresSignature}
                    disabled={saving}
                    hint={t`Кожен підпише заяву про ознайомлення своїм кваліфікованим підписом. Сам документ при цьому не підписують.`}
                    onChange={(event) => setRequiresSignature(event.target.checked)}
                >
                    {t`Ознайомлення під підпис`}
                </Checkbox>
            </div>
        </Dialog>
    );
}

/**
 * How many people a choice comes to, and who is left out of it.
 * @param props The numbers.
 * @returns The lines.
 */
function Count({ count }: { readonly count: AcquaintanceCountDto }) {
    const { t } = useLingui();
    const people = formatNumber(count.count);
    const limit = formatNumber(count.limit);
    const acknowledged = formatNumber(count.acknowledged);
    const withoutAccess = formatNumber(count.withoutAccess);
    return (
        <div className={layout.stackSm}>
            <p className={layout.strong}>{t`Буде запрошено працівників: ${people}`}</p>
            {count.count > count.limit && <p>{t`За один раз можна запросити не більше ${limit}. Зменште перелік.`}</p>}
            {count.acknowledged > 0 && (
                <p className={[layout.textSm, layout.muted].join(" ")}>{t`Уже ознайомилися з цим файлом: ${acknowledged}`}</p>
            )}
            {count.withoutAccess > 0 && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Не мають дозволу переглядати документи: ${withoutAccess}`}
                </p>
            )}
        </div>
    );
}
