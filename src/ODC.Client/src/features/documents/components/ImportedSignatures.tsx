import { useLingui } from "@lingui/react/macro";
import type { ImportedSignatureDto, SignatureFormat } from "@/shared/api/schema";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { signatureName } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { importTimeSourceNames, reasonTexts, verdictTexts } from "@/features/documents/lib/importVerdicts";
import styles from "./ImportedSignatures.module.css";

/**
 * Props of {@link ImportedSignatures}.
 */
export interface ImportedSignaturesProps {
    /** The signatures in the order of the file. */
    readonly signatures: readonly ImportedSignatureDto[];
    /** The format of the signatures. */
    readonly format: SignatureFormat | null;
}

/**
 * The signatures of a file signed outside the cabinet: whom each certificate names, the verdict of the server and, in plain
 * words, what it could not confirm.
 * @param props The props.
 * @returns The list.
 */
export function ImportedSignatures({ signatures, format }: ImportedSignaturesProps) {
    const { t } = useLingui();
    return (
        <ol className={styles.list}>
            {signatures.map((signature, index) => {
                const verdict = verdictTexts[signature.verdict];
                const reason = reasonTexts[signature.reason];
                const from = formatDate(signature.validFrom);
                const to = formatDate(signature.validTo);
                return (
                    <li key={`${index} ${signature.serialNumber}`} className={styles.signature}>
                        <span className={styles.head}>
                            <span className={styles.name}>{signature.signerName}</span>
                            <Badge tone={verdict.tone}>{t(verdict.title)}</Badge>
                            {signature.isSeal && <Badge tone="outline">{t`Печатка`}</Badge>}
                        </span>
                        <p className={[layout.textSm, layout.muted].join(" ")}>{t(reason ?? verdict.text)}</p>
                        <DescriptionList
                            items={[
                                [t`Організація в сертифікаті`, signature.organization],
                                [t`РНОКПП або код`, signature.taxId],
                                [t`Час підписання`, signature.signedAt && formatDateTime(signature.signedAt)],
                                [t`Звідки відомий час`, t(importTimeSourceNames[signature.timeSource])],
                                [t`Сертифікат видав`, signature.issuer],
                                [
                                    t`Серійний номер`,
                                    <span key="serial" className={layout.mono}>
                                        {signature.serialNumber}
                                    </span>,
                                ],
                                [t`Сертифікат дійсний`, signature.validFrom && signature.validTo && `${from} — ${to}`],
                                [t`Рівень підпису`, format && signature.level ? signatureName(format, signature.level) : signature.level],
                            ]}
                        />
                    </li>
                );
            })}
        </ol>
    );
}
