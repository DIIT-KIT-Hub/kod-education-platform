import { useLingui } from "@lingui/react/macro";
import { FileCheck, FileUp, Send } from "lucide-react";
import { useState } from "react";
import { formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { FileDrop } from "@/shared/ui/FileDrop";

/**
 * Why a signed file was not taken.
 */
export interface UploadProblem {
    /** What happened. */
    readonly title: string;
    /** The reason. */
    readonly text: string;
}

/**
 * Props of {@link SignedFileUpload}.
 */
export interface SignedFileUploadProps {
    /** Whether the file is a signed PDF; else it is an ASiC-E container. */
    readonly pdf: boolean;
    /** The largest file. */
    readonly maxBytes: number;
    /** The label of the button that sends the file. */
    readonly action: string;
    /** Whether the file is being sent. */
    readonly busy: boolean;
    /** Why the last file was not taken, if it was not. */
    readonly problem: UploadProblem | null;
    /** Called when another file was chosen: what was said of the former one no longer holds. */
    readonly onChoose: () => void;
    /** Sends the file. */
    readonly onSend: (file: File) => void;
}

/**
 * Takes a file the person signed in a program of their own. It stays chosen after a failure, so it can be sent again once
 * the cause is gone.
 * @param props The props.
 * @returns The fields.
 */
export function SignedFileUpload({ pdf, maxBytes, action, busy, problem, onChoose, onSend }: SignedFileUploadProps) {
    const { t } = useLingui();
    const [file, setFile] = useState<File | null>(null);
    const size = formatFileSize(maxBytes);
    const tooLarge = file !== null && file.size > maxBytes;
    const empty = file?.size === 0;

    return (
        <div className={layout.stack}>
            <FileDrop
                icon={file ? FileCheck : FileUp}
                title={file ? file.name : t`Виберіть підписаний файл або перетягніть його сюди`}
                hint={pdf ? t`Підписаний PDF, до ${size}` : t`Контейнер ASiC-E (.asice), до ${size}`}
                disabled={busy}
                compact={file !== null}
                {...(pdf ? { accept: ".pdf,application/pdf" } : {})}
                onFiles={([chosen]) => {
                    if (chosen) {
                        setFile(chosen);
                        onChoose();
                    }
                }}
            />
            {(tooLarge || empty) && (
                <Alert tone="danger" title={t`Цей файл не можна надіслати`}>
                    {empty ? t`Файл порожній. Виберіть інший.` : t`Файл більший за ${size}. Перевірте, чи це саме підписаний файл.`}
                </Alert>
            )}
            {problem && (
                <Alert tone="danger" title={problem.title}>
                    {problem.text}
                </Alert>
            )}
            <div>
                <Button icon={Send} busy={busy} disabled={file === null || tooLarge || empty} onClick={() => file && onSend(file)}>
                    {action}
                </Button>
            </div>
        </div>
    );
}
