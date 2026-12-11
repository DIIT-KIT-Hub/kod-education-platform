import { useLingui } from "@lingui/react/macro";
import { Download, FileText } from "lucide-react";
import { useState } from "react";
import { formatDate } from "@/shared/i18n/format";
import { saveBlob } from "@/shared/lib/download";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { toast } from "@/shared/ui/Toast";
import { protocolDocument, protocolFileName, signatureRows, type ProtocolInput } from "./signatureRows";
import styles from "./Signing.module.css";

/**
 * Props of {@link SignatureReport}.
 */
export interface SignatureReportProps {
    /** The verification of the signed file and the files it covers. */
    readonly input: ProtocolInput;
}

/**
 * What the verification of a signed file tells, as Дія shows it after signing and checking: every signer with the
 * time and what confirms it, the certificate, the algorithm, the type of signature and container and the level; and
 * «Протокол створення та перевірки…» as a PDF made in the browser (`<name>_Validation_Report.pdf`).
 * @param props The props.
 * @returns The report.
 */
export function SignatureReport({ input }: SignatureReportProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);
    const { result } = input;
    const dataName = input.dataFiles.length === 1 ? (input.dataFiles[0]?.name ?? input.signatureFile.name) : input.signatureFile.name;
    const fileName = protocolFileName(dataName);

    /**
     * Writes the protocol and offers it for download.
     */
    async function download(): Promise<void> {
        setBusy(true);
        try {
            // The writer and its fonts load only when a protocol is asked for.
            const { buildTextPdf } = await import("./pdfWriter");
            const pdf = await buildTextPdf(protocolDocument(input));
            saveBlob(new Blob([pdf], { type: "application/pdf" }), fileName);
        } catch {
            toast(t`Не вдалося створити протокол.`, { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className={styles.report}>
            {result.signatures.map((signature, index) => (
                <section key={index} className={styles.reportSigner} aria-label={signature.signer.fullName || signature.signer.commonName}>
                    <DescriptionList
                        items={signatureRows(result, signature, index).map((row) => [
                            row.label,
                            row.warning ? <span className={styles.reportWarning}>{row.value}</span> : row.value,
                        ])}
                    />
                </section>
            ))}
            <button
                type="button"
                className={styles.reportProtocol}
                aria-label={t`Завантажити протокол ${fileName}`}
                aria-busy={busy}
                disabled={busy}
                onClick={() => void download()}
            >
                <FileText aria-hidden className={styles.certificateIcon} />
                <span className={styles.certificateText}>
                    <span className={styles.certificateUsage}>
                        {t`Протокол створення та перевірки кваліфікованого та удосконаленого електронного підпису від ${formatDate(input.createdAt.toISOString())}`}
                    </span>
                    <span className={styles.certificateFile}>{fileName}</span>
                </span>
                <Download aria-hidden className={styles.certificateIcon} />
            </button>
        </div>
    );
}
