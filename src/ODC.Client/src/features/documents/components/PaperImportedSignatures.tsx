import { useLingui } from "@lingui/react/macro";
import type { ImportedSignatureDto } from "@/shared/api/schema";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { importTimeSourceNames, reasonTexts, verdictTexts } from "@/features/documents/lib/importVerdicts";
import { PaperBlock, PaperBlocks, PaperFacts, PaperSection } from "./PaperPage";

/**
 * The signatures of an imported document on a printed page, with the verdicts of the last check.
 * @param props The signatures.
 * @returns The section.
 */
export function PaperImportedSignatures({ signatures }: { readonly signatures: readonly ImportedSignatureDto[] }) {
    const { t } = useLingui();
    return (
        <PaperSection title={t`Підписи, зроблені поза кабінетом`}>
            <p>{t`Документ підписали в іншому сервісі й імпортували до кабінету. Нижче — що сервер зміг підтвердити під час останньої перевірки.`}</p>
            <PaperBlocks>
                {signatures.map((signature, index) => {
                    const verdict = verdictTexts[signature.verdict];
                    const reason = reasonTexts[signature.reason];
                    const from = formatDate(signature.validFrom);
                    const to = formatDate(signature.validTo);
                    return (
                        <PaperBlock key={`${index} ${signature.serialNumber}`} title={signature.signerName}>
                            <PaperFacts
                                facts={[
                                    [t`Результат перевірки`, t(verdict.title)],
                                    [t`Пояснення`, t(reason ?? verdict.text)],
                                    [t`Вид`, signature.isSeal ? t`Печатка` : null],
                                    [t`Організація в сертифікаті`, signature.organization],
                                    [t`Час підписання`, signature.signedAt && formatDateTime(signature.signedAt)],
                                    [t`Звідки відомий час`, t(importTimeSourceNames[signature.timeSource])],
                                    [t`Сертифікат видав`, signature.issuer],
                                    [t`Серійний номер`, signature.serialNumber, true],
                                    [t`Строк дії сертифіката`, signature.validFrom && signature.validTo && `${from} — ${to}`],
                                    [t`Рівень підпису`, signature.level],
                                ]}
                            />
                        </PaperBlock>
                    );
                })}
            </PaperBlocks>
        </PaperSection>
    );
}
