import { useLingui } from "@lingui/react/macro";
import type { VerificationAnnexDto } from "@/shared/api/schema";
import { formatFileSize } from "@/shared/i18n/format";
import { PaperBlock, PaperBlocks, PaperFacts, PaperSection } from "./PaperPage";

/**
 * The annexes on a printed page of their main document: the file each one is, by its SHA-256, and where it is verified.
 * @param props The annexes.
 * @returns The section, or nothing for a document without any.
 */
export function PaperAnnexes({ annexes }: { readonly annexes: readonly VerificationAnnexDto[] }) {
    const { t } = useLingui();
    if (annexes.length === 0) {
        return null;
    }

    return (
        <PaperSection title={t`Додатки`}>
            <PaperBlocks>
                {annexes.map((annex) => (
                    <PaperBlock key={annex.id} title={annex.title}>
                        <PaperFacts
                            facts={[
                                [t`Реєстраційний номер`, annex.registrationNumber],
                                [t`Файл`, annex.file.fileName],
                                [t`Розмір файлу`, formatFileSize(annex.file.size)],
                                ["SHA-256", annex.file.sha256, true],
                                [t`Чинних підписів`, annex.signatureCount],
                                [t`Адреса перевірки`, annex.verificationAddress, true],
                            ]}
                        />
                    </PaperBlock>
                ))}
            </PaperBlocks>
        </PaperSection>
    );
}
