import { useLingui } from "@lingui/react/macro";
import { Download, Eye, FileText, Info } from "lucide-react";
import { useState } from "react";
import { apiUrl } from "@/shared/api/organization";
import type { DocumentFileInfoDto } from "@/shared/api/schema";
import { formatFileSize } from "@/shared/i18n/format";
import { readCheckedPdf } from "@/shared/pdf/checkedPdf";
import { FilePreviewDialog } from "@/shared/preview/FilePreviewDialog";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import styles from "@/features/documents/pages/documents.module.css";

/**
 * Props of {@link ComposedFile}.
 */
export interface ComposedFileProps {
    /** The document. */
    readonly documentId: string;
    /** The file the cabinet made. */
    readonly file: DocumentFileInfoDto;
    /** Whether the form was changed since, so the file no longer shows what it holds. */
    readonly outdated: boolean;
    /** Opens the file to read at once: it was made just now. */
    readonly showAtOnce: boolean;
}

/**
 * The file the cabinet made from a template or a text: read here when it is a PDF; a .docx is downloaded, with the reason.
 * @param props The props.
 * @returns The row of the file.
 */
export function ComposedFile({ documentId, file, outdated, showAtOnce }: ComposedFileProps) {
    const { t } = useLingui();
    const [reading, setReading] = useState(showAtOnce && file.isPdf);
    const url = apiUrl(`/api/v1/documents/${documentId}/file`);
    const size = formatFileSize(file.size);

    return (
        <>
            <div className={styles.file}>
                <span className={styles.fileIcon}>
                    <Icon icon={FileText} />
                </span>
                <span className={styles.fileText}>
                    <span className={styles.fileName}>{file.fileName}</span>
                    <span className={[layout.textSm, layout.muted].join(" ")}>
                        {outdated ? t`Без останніх змін · ${size}` : t`Сформовано в кабінеті · ${size}`}
                    </span>
                </span>
                <span className={styles.fileActions}>
                    {file.isPdf && (
                        <Button variant="secondary" size="sm" icon={Eye} onClick={() => setReading(true)}>
                            {t`Переглянути`}
                        </Button>
                    )}
                    <ButtonLink href={url} download="" variant="secondary" size="sm" icon={Download}>
                        {t`Завантажити`}
                    </ButtonLink>
                </span>
            </div>
            {!file.isPdf && (
                <Alert tone="outline" icon={Info} title={t`Файл сформовано у форматі DOCX`}>
                    {t`У кабінеті не налаштовано перетворення на PDF. Завантажте файл і перегляньте його у своїй програмі, перш ніж надсилати документ.`}
                </Alert>
            )}
            <FilePreviewDialog
                open={reading}
                onClose={() => setReading(false)}
                fileName={file.fileName}
                isPdf={file.isPdf}
                downloadUrl={url}
                load={(signal) => readCheckedPdf(url, file.sha256, signal)}
            />
        </>
    );
}
