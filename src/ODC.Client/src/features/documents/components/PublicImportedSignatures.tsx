import { useLingui } from "@lingui/react/macro";
import type { PublicImportedSignatureDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { importTimeSourceNames, reasonTexts, verdictTexts } from "@/features/documents/lib/importVerdicts";
import styles from "./ImportedSignatures.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * The signatures of an imported document on the public page.
 * @param props The signatures.
 * @returns The card.
 */
export function PublicImportedSignatures({ signatures }: { readonly signatures: readonly PublicImportedSignatureDto[] }) {
    const { t } = useLingui();
    return (
        <Card title={t`Підписи, зроблені поза кабінетом`}>
            <PagedItems items={signatures}>
                {(shown, offset) => (
                    <ol start={offset + 1} className={styles.list}>
                        {shown.map((signature, index) => {
                            const verdict = verdictTexts[signature.verdict];
                            const reason = reasonTexts[signature.reason];
                            return (
                                <li key={`${offset + index} ${signature.certificateSerialNumber}`} className={styles.signature}>
                                    <h3 className={styles.name}>{signature.signerName}</h3>
                                    <Badge tone={verdict.tone}>{t(verdict.title)}</Badge>
                                    <p className={[layout.textSm, layout.muted].join(" ")}>{t(reason ?? verdict.text)}</p>
                                    <DescriptionList
                                        items={[
                                            [t`Час підписання`, signature.signedAt && formatDateTime(signature.signedAt)],
                                            [t`Звідки відомий час`, t(importTimeSourceNames[signature.timeSource])],
                                            [t`Сертифікат видав`, signature.certificateIssuer],
                                            [
                                                t`Серійний номер`,
                                                <span key="serial" className={layout.mono}>
                                                    {signature.certificateSerialNumber}
                                                </span>,
                                            ],
                                            [t`Рівень підпису`, signature.level],
                                        ]}
                                    />
                                </li>
                            );
                        })}
                    </ol>
                )}
            </PagedItems>
        </Card>
    );
}
