import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, FileInput, RotateCw } from "lucide-react";
import { useState } from "react";
import { isGone } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import { formatDateTime, formatDay, formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import {
    documentImportApi,
    documentImportQuery,
    europeanEtsiReportUrl,
    europeanPdfReportUrl,
    importedFileUrl,
} from "@/features/documents/api/documentImportApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { VerificationProtocolLink } from "./DocumentPaperLinks";
import { ImportedSignatures } from "./ImportedSignatures";

/**
 * What the card of an imported document says instead of a route: that it was signed elsewhere, who brought it in and with
 * which file.
 * @param props The document.
 * @returns The note and the card of the received file.
 */
export function ImportNote({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const found = useQuery(documentImportQuery(documentId)).data;
    return (
        <>
            <Alert tone="outline" icon={FileInput} title={t`Імпортований документ`}>
                {t`Його підписали поза кабінетом, тому маршруту в нього немає. Змінити або підписати його тут не можна.`}
            </Alert>
            {found && (
                <Card
                    title={t`Отриманий файл`}
                    subtitle={t`Кабінет зберігає його без жодних змін.`}
                    actions={
                        <ButtonLink href={importedFileUrl(documentId)} download="" variant="secondary" icon={Download}>
                            {t`Завантажити з підписами`}
                        </ButtonLink>
                    }
                >
                    <DescriptionList
                        items={[
                            [t`Файл`, found.fileName],
                            [t`Розмір файлу`, formatFileSize(found.fileSize)],
                            [
                                t`Хто імпортував`,
                                <PersonName key="person" name={found.importedBy.fullName} photoId={found.importedBy.photoId} />,
                            ],
                            [t`Імпортовано`, formatDateTime(found.importedAt)],
                            [t`Дата документа`, found.documentDate && formatDay(found.documentDate)],
                            [
                                "SHA-256",
                                <span key="hash" className={layout.mono}>
                                    {found.fileSha256}
                                </span>,
                            ],
                        ]}
                    />
                </Card>
            )}
            {found?.europeanReports && (
                <Card
                    title={t`Звіти за списками довіри ЄС`}
                    subtitle={t`Їх склав засіб перевірки EU DSS англійською мовою. Це його висновки, а не висновки кабінету.`}
                    actions={
                        <>
                            <ButtonLink href={europeanPdfReportUrl(documentId)} download="" variant="secondary" icon={Download}>
                                {t`Звіт у PDF`}
                            </ButtonLink>
                            <ButtonLink href={europeanEtsiReportUrl(documentId)} download="" variant="secondary" icon={Download}>
                                {t`Звіт ETSI в XML`}
                            </ButtonLink>
                        </>
                    }
                >
                    <DescriptionList
                        items={[
                            [t`Коли перевірено`, formatDateTime(found.europeanReports.madeAt)],
                            [t`Списки довіри станом на`, formatDateTime(found.europeanReports.listsAt)],
                            [t`Розмір PDF`, formatFileSize(found.europeanReports.pdfSize)],
                            [t`Розмір XML`, formatFileSize(found.europeanReports.etsiSize)],
                        ]}
                    />
                </Card>
            )}
        </>
    );
}

/**
 * The signatures of an imported document with the verdicts of the last check, and the button that checks them again.
 * @param props The document.
 * @returns The card.
 */
export function ImportSignaturesCard({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const found = useQuery(documentImportQuery(documentId));
    const [checking, setChecking] = useState(false);
    if ((found.isError && !found.data) || isGone(found.error)) {
        // The reason of a failure is a toast (the query cache); a reload that merely failed keeps the card.
        return null;
    }

    const checked = found.data && formatDateTime(found.data.checkedAt);

    /**
     * Has the server check the signatures again and shows what it found.
     */
    async function recheck(): Promise<void> {
        setChecking(true);
        try {
            await documentImportApi.recheck(documentId);
            await refreshDocuments(queryClient);
            toast(t`Підписи перевірено знову`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося перевірити підписи. Попередні результати не змінилися.`), { tone: "error" });
        }

        setChecking(false);
    }

    return (
        <Card
            title={t`Підписи, зроблені поза кабінетом`}
            subtitle={checked && t`Результати перевірки ${checked}. Надалі вони можуть змінитися, наприклад, коли сертифікат відкличуть.`}
            actions={
                <>
                    {found.data?.canRecheck && (
                        <Button variant="secondary" icon={RotateCw} busy={checking} onClick={() => void recheck()}>
                            {t`Перевірити знову`}
                        </Button>
                    )}
                    <VerificationProtocolLink documentId={documentId} />
                </>
            }
        >
            {found.data ? <ImportedSignatures signatures={found.data.signatures} format={found.data.format} /> : <SkeletonList rows={2} />}
        </Card>
    );
}
