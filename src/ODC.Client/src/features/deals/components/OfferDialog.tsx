import { useLingui } from "@lingui/react/macro";
import { FileUp } from "lucide-react";
import { useState } from "react";
import { formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { FileDrop } from "@/shared/ui/FileDrop";
import { dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { offerAccept, offerProblem } from "@/features/deals/lib/deals";

/**
 * Props of {@link OfferDialog}.
 */
export interface OfferDialogProps {
    /** The deal. */
    readonly roomId: string;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Offers a file to whoever leads the deal. It is no document until they accept it.
 * @param props The props.
 * @returns The dialog.
 */
export function OfferDialog({ roomId, onClose }: OfferDialogProps) {
    const { t } = useLingui();
    const run = useDealChange();
    const [file, setFile] = useState<File | null>(null);
    const [saving, setSaving] = useState(false);
    const problem = file && offerProblem(file);

    /**
     * Sends the file.
     */
    async function save(): Promise<void> {
        if (!file || problem || saving) {
            return;
        }

        setSaving(true);
        const saved = await run(() => dealsApi.offer(roomId, file), t`Файл запропоновано`);
        setSaving(false);
        if (saved) {
            onClose();
        }
    }

    return (
        <Dialog
            open
            onClose={onClose}
            locked={saving}
            title={t`Запропонувати файл`}
            description={t`Файл побачать лише Ви та ведучі угоди. Якщо ведучий його прийме, з файлу створять документ.`}
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={FileUp} busy={saving} disabled={!file || problem !== null} onClick={() => void save()}>
                        {t`Запропонувати файл`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                <FileDrop
                    icon={FileUp}
                    title={file ? `${file.name} · ${formatFileSize(file.size)}` : t`Оберіть файл або перетягніть його сюди`}
                    hint={t`PDF, документ Office, зображення або архів ZIP, до 25 МБ`}
                    accept={offerAccept}
                    disabled={saving}
                    onFiles={(files) => setFile(files[0] ?? file)}
                />
                {problem && (
                    <Alert tone="danger" title={t`Цей файл не можна запропонувати`}>
                        {t(problem)}
                    </Alert>
                )}
            </div>
        </Dialog>
    );
}
