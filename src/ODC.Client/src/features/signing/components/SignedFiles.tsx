import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { CSSProperties } from "react";
import { Archive, BadgeCheck, CircleAlert, Download, FileSignature, FileText, Trash2 } from "lucide-react";
import { describeError } from "@/shared/api/problem";
import type { SignedFileDto } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import { useViewParams } from "@/shared/lib/viewParams";
import { signatureName } from "@/shared/signing/formats";
import { deleteSignedFile, originalUrl, signatureUrl, signedFileKeys, signedFilesQuery } from "@/shared/signing/signedFiles";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { Pagination } from "@/shared/ui/Pagination";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import styles from "./SignedFiles.module.css";

/** How many signed files a page shows (two or three whole rows of the grid). */
const pageSize = 12;

/**
 * Why the server did not verify a kept signature, by the code it recorded.
 */
const reasons: Record<string, MessageDescriptor> = {
    signature_unverifiable: msg`сервер не перевіряє цей формат або підпис кількох файлів`,
    certificate_other_person: msg`сертифікат видано іншій особі`,
    certificate_untrusted: msg`сертифікат не з довіреного переліку`,
    certificate_expired: msg`сертифікат не діяв на час підпису`,
    certificate_revoked: msg`сертифікат відкликано`,
    certificate_status_unknown: msg`статус сертифіката невідомий`,
    certificate_not_qualified: msg`сертифікат не кваліфікований`,
    certificate_usage: msg`ключ не призначений для підпису`,
    signature_time: msg`час підпису не збігається з часом збереження`,
    signature_signers: msg`у файлі кілька нових підписів`,
    signature_chain: msg`ланцюжок сертифікатів не підтверджено`,
    signature_coverage: msg`підпис PDF охоплює не весь файл`,
    signature_timestamp_untrusted: msg`позначку часу документа видав не довірений надавач`,
};

/**
 * The files the current user signed with the signing tool and keeps in the cabinet: the space they take, a search, the
 * downloads and deleting.
 * @returns The card.
 */
export function SignedFiles() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const search = params.get("search") ?? undefined;
    const page = Math.max(1, Number(params.get("page")) || 1);
    const files = useQuery(signedFilesQuery({ search, page, pageSize }));
    const queries = useQueryClient();
    const removal = useMutation({
        mutationFn: deleteSignedFile,
        onSuccess: () => {
            toast(t`Файл видалено.`, { tone: "success" });
            void queries.invalidateQueries({ queryKey: signedFileKeys.all });
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити файл.`), { tone: "error" }),
    });

    /**
     * Searches by the names of the signed files and goes back to the first page.
     * @param value The search text.
     */
    function find(value: string): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set("search", value);
        } else {
            next.delete("search");
        }

        next.delete("page");
        setParams(next, { replace: true });
    }

    /**
     * Asks and deletes a signed file with everything it keeps.
     * @param file The signed file.
     */
    async function remove(file: SignedFileDto): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити підписаний файл?`,
            text: t`«${file.title}» буде видалено з кабінету разом із підписом. Збережені на пристрої копії залишаться.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (confirmed) {
            removal.mutate(file.id);
        }
    }

    /**
     * Downloads a file and reports a failure.
     * @param url The address.
     * @param name The name to save under when the server gives none.
     */
    function download(url: string, name: string): void {
        downloadFile(url, name).catch((failure: unknown) =>
            toast(describeError(failure, t`Не вдалося завантажити файл.`), { tone: "error" }),
        );
    }

    /**
     * Explains why the server did not verify a signature.
     * @param code The code it recorded.
     * @returns The reason.
     */
    function reasonOf(code: string | null): string {
        const reason = code ? reasons[code] : undefined;
        return reason ? t(reason) : (code ?? "");
    }

    const data = files.data;
    const used = data ? formatFileSize(data.usedBytes) : "";
    const quota = data ? formatFileSize(data.quotaBytes) : "";
    const share = data && data.quotaBytes > 0 ? Math.min(1, data.usedBytes / data.quotaBytes) : 0;

    return (
        <Card
            className={styles.card}
            title={t`Мої підписані файли`}
            subtitle={t`Копії підписів, які Ви вирішили зберегти, після перевірки сервером. Їх бачите лише Ви; після виходу з організації їх буде видалено.`}
        >
            {data && (
                <div className={styles.usage}>
                    <div className={styles.usageText}>
                        <Icon icon={Archive} />
                        <span>{t`Використано ${used} з ${quota}`}</span>
                    </div>
                    <div
                        className={styles.meter}
                        role="meter"
                        aria-label={t`Місце для підписаних файлів`}
                        aria-valuemin={0}
                        aria-valuemax={100}
                        aria-valuenow={Math.round(share * 100)}
                        data-full={share >= 0.9 || undefined}
                    >
                        <span style={{ "--_share": share.toFixed(3) } as CSSProperties} />
                    </div>
                </div>
            )}

            {(search || (data?.files.totalCount ?? 0) > 0) && (
                <div className={styles.toolbar}>
                    <SearchInput value={search ?? ""} onSearch={find} placeholder={t`Назва підписаного файлу`} />
                </div>
            )}

            {files.isPending && <SkeletonText lines={3} />}

            {data && data.files.items.length === 0 && (
                <EmptyState
                    icon={FileSignature}
                    title={search ? t`Нічого не знайдено` : t`Підписаних файлів ще немає`}
                    text={search ? t`Спробуйте іншу назву.` : t`Підпишіть файл вище — він з’явиться тут.`}
                />
            )}

            {data && data.files.items.length > 0 && (
                <ul className={styles.list}>
                    {data.files.items.map((file) => (
                        <li key={file.id} className={styles.item}>
                            <span className={styles.icon} aria-hidden="true">
                                <Icon icon={FileText} />
                            </span>
                            <div className={styles.body}>
                                <p className={styles.title}>{file.title}</p>
                                <p className={styles.meta}>
                                    {[
                                        signatureName(file.format, file.level),
                                        formatDateTime(file.createdAt),
                                        formatFileSize(file.totalSize),
                                    ]
                                        .filter(Boolean)
                                        .join(" · ")}
                                </p>
                                {file.check ? (
                                    <Badge tone="outline" icon={BadgeCheck} className={styles.check}>
                                        {file.signerName ? t`Перевірено сервером: ${file.signerName}` : t`Перевірено сервером`}
                                    </Badge>
                                ) : (
                                    <Badge tone="dashed" icon={CircleAlert} className={styles.check}>
                                        {t`Не перевірено сервером: ${reasonOf(file.unverified)}`}
                                    </Badge>
                                )}
                                <div className={styles.downloads}>
                                    <Button
                                        variant="secondary"
                                        size="sm"
                                        icon={Download}
                                        onClick={() => download(signatureUrl(file.id), file.signatureFileName)}
                                    >
                                        {t`Підпис`}
                                    </Button>
                                    {file.originals.map((original) => (
                                        <Button
                                            key={original.id}
                                            variant="ghost"
                                            size="sm"
                                            icon={Download}
                                            onClick={() => download(originalUrl(file.id, original.id), original.fileName)}
                                        >
                                            <span className={styles.original}>{original.fileName}</span>
                                        </Button>
                                    ))}
                                </div>
                            </div>
                            <div className={styles.actions}>
                                <Button
                                    variant="ghost"
                                    size="sm"
                                    icon={Trash2}
                                    iconOnly
                                    busy={removal.isPending && removal.variables === file.id}
                                    onClick={() => void remove(file)}
                                >
                                    {t`Видалити`}
                                </Button>
                            </div>
                        </li>
                    ))}
                </ul>
            )}

            {data && data.files.totalCount > pageSize && (
                <Pagination page={data.files.page} pageSize={pageSize} totalCount={data.files.totalCount} pageSizes={null} />
            )}
        </Card>
    );
}
