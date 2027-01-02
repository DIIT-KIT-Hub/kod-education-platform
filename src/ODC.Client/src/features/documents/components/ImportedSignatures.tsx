import { useLingui } from "@lingui/react/macro";
import { useRef, useState } from "react";
import type { ImportedSignatureDto, SignatureFormat } from "@/shared/api/schema";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { revealTop } from "@/shared/lib/reveal";
import { signatureName } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Pager } from "@/shared/ui/Pager";
import { importTimeSourceNames, reasonTexts, verdictTexts } from "@/features/documents/lib/importVerdicts";
import { EuropeanCheck } from "./EuropeanCheck";
import styles from "./ImportedSignatures.module.css";

/** How many signatures show at once: a file may hold a hundred. */
const pageSize = 10;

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
 * words, what it could not confirm. A long list is shown by pages.
 * @param props The props.
 * @returns The list.
 */
export function ImportedSignatures({ signatures, format }: ImportedSignaturesProps) {
    const { t } = useLingui();
    const list = useRef<HTMLOListElement>(null);
    const [chosen, setChosen] = useState(1);
    // Another check of the file may find fewer signatures.
    const page = Math.min(chosen, Math.max(1, Math.ceil(signatures.length / pageSize)));
    const first = (page - 1) * pageSize;
    return (
        <div className={layout.stack}>
            <ol ref={list} className={styles.list}>
                {signatures.slice(first, first + pageSize).map((signature, index) => {
                    const verdict = verdictTexts[signature.verdict];
                    const reason = reasonTexts[signature.reason];
                    const from = formatDate(signature.validFrom);
                    const to = formatDate(signature.validTo);
                    return (
                        <li key={`${first + index} ${signature.serialNumber}`} className={styles.signature}>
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
                                    [t`Строк дії сертифіката`, signature.validFrom && signature.validTo && `${from} — ${to}`],
                                    [
                                        t`Рівень підпису`,
                                        format && signature.level ? signatureName(format, signature.level) : signature.level,
                                    ],
                                ]}
                            />
                            {signature.european && <EuropeanCheck check={signature.european} />}
                        </li>
                    );
                })}
            </ol>
            <Pager
                page={page}
                pageSize={pageSize}
                totalCount={signatures.length}
                onPage={(next) => {
                    setChosen(next);
                    revealTop(list.current);
                }}
            />
        </div>
    );
}
