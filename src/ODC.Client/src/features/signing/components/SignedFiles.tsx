import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type CSSProperties } from "react";
import { BadgeCheck, CircleAlert, Download, FileDown, FileSignature, FileText, Files, Trash2 } from "lucide-react";
import { describeError } from "@/shared/api/problem";
import type { SignedFileDto } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import { insideQuotes } from "@/shared/lib/quotes";
import { useViewParams } from "@/shared/lib/viewParams";
import { signatureName } from "@/shared/signing/formats";
import { deleteSignedFile, originalUrl, signatureUrl, signedFileKeys, signedFilesQuery } from "@/shared/signing/signedFiles";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { Dialog } from "@/shared/ui/Dialog";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import styles from "./SignedFiles.module.css";

/** How many signed files a page shows until the person chooses another size (10, 20, 50 or 100). */
const defaultPageSize = 10;

/** The view parameter of the page: the list stands under the signing tool, so its page links keep the scroll position. */
const pageParam = "filesPage";

/**
 * Why the server did not verify a kept signature, by the code it recorded.
 */
const reasons: Record<string, MessageDescriptor> = {
    signature_unverifiable: msg`сервер не перевіряє цей формат або підпис кількох файлів`,
    certificate_other_person: msg`сертифікат видано іншій особі`,
    certificate_untrusted: msg`видавця сертифіката немає в Довірчому списку`,
    certificate_expired: msg`сертифікат не діяв на час підпису`,
    certificate_revoked: msg`сертифікат скасовано`,
    certificate_status_unknown: msg`статус сертифіката невідомий`,
    certificate_not_qualified: msg`сертифікат не кваліфікований`,
    certificate_usage: msg`ключ не призначений для підпису`,
    signature_time: msg`час підпису не збігається з часом збереження`,
    signature_signers: msg`у файлі кілька нових підписів`,
    signature_chain: msg`ланцюжок сертифікатів не підтверджено`,
    signature_coverage: msg`підпис PDF охоплює не весь файл`,
    signature_timestamp_untrusted: msg`позначку часу документа видав надавач, якого немає в Довірчому списку`,
};

/**
 * The files the current user signed with the signing tool and keeps in the cabinet: the space they take, a search and a
 * grid with sorting, pages, the downloads and deleting.
 * @returns The section.
 */
export function SignedFiles() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const search = params.get("search") ?? undefined;
    const files = useQuery(
        signedFilesQuery({
            search,
            page: Math.max(1, Number(params.get(pageParam)) || 1),
            pageSize: Math.max(1, Number(params.get("pageSize")) || defaultPageSize),
            sortBy: params.get("sortBy") ?? undefined,
            descending: params.get("descending") === "true",
        }),
    );
    // The entry whose files are listed in the dialog: a signature may cover dozens of them.
    const [opened, setOpened] = useState<SignedFileDto | null>(null);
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

        next.delete(pageParam);
        setParams(next, { replace: true });
    }

    /**
     * Asks and deletes a signed file with everything it keeps.
     * @param file The signed file.
     */
    async function remove(file: SignedFileDto): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити підписаний файл?`,
            text: t`«${insideQuotes(file.title)}» буде видалено з кабінету разом із підписом. Збережені на пристрої копії залишаться.`,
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

    const columns: GridColumn<SignedFileDto>[] = [
        {
            key: "title",
            title: t`Файл`,
            sortKey: "title",
            primary: true,
            render: (file) => (
                <span className={styles.name}>
                    <span className={styles.title}>{file.title}</span>
                    <span className={styles.detail}>{file.signatureFileName}</span>
                </span>
            ),
        },
        { key: "format", title: t`Формат`, nowrap: true, render: (file) => signatureName(file.format, file.level) },
        {
            key: "check",
            title: t`Перевірка`,
            render: (file) => (
                <span className={styles.check}>
                    {file.check ? (
                        <Badge tone="success" icon={BadgeCheck}>
                            {t`Перевірено`}
                        </Badge>
                    ) : (
                        <Badge tone="warning" icon={CircleAlert}>
                            {t`Не перевірено`}
                        </Badge>
                    )}
                    <span className={styles.detail}>{file.check ? file.signerName : reasonOf(file.unverified)}</span>
                </span>
            ),
        },
        { key: "created", title: t`Збережено`, sortKey: "created", nowrap: true, render: (file) => formatDateTime(file.createdAt) },
        { key: "size", title: t`Розмір`, sortKey: "size", end: true, render: (file) => formatFileSize(file.totalSize) },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (file) => (
                <span className={styles.actions}>
                    <Button
                        variant="secondary"
                        size="sm"
                        icon={Download}
                        onClick={() => download(signatureUrl(file.id), file.signatureFileName)}
                    >
                        {t`Підпис`}
                    </Button>
                    <OriginalsButton
                        file={file}
                        onDownload={(original) => download(originalUrl(file.id, original.id), original.fileName)}
                        onList={() => setOpened(file)}
                    />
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
                </span>
            ),
        },
    ];

    const data = files.data;
    const used = data ? formatFileSize(data.usedBytes) : "";
    const quota = data ? formatFileSize(data.quotaBytes) : "";
    const share = data && data.quotaBytes > 0 ? Math.min(1, data.usedBytes / data.quotaBytes) : 0;

    return (
        <section className={styles.section} aria-labelledby="signed-files">
            <header className={styles.header}>
                <div className={styles.intro}>
                    <h2 id="signed-files" className={styles.heading}>
                        {t`Мої підписані файли`}
                    </h2>
                    <p className={styles.lead}>
                        {t`Копії, які Ви вирішили зберегти. Бачите їх лише Ви. Коли підете з організації, їх буде видалено.`}
                    </p>
                </div>
                {data && (
                    <div className={styles.usage}>
                        <span>{t`Використано ${used} з ${quota}`}</span>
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
            </header>

            {(search || (data?.files.totalCount ?? 0) > 0) && (
                <div className={styles.toolbar}>
                    <SearchInput value={search ?? ""} onSearch={find} placeholder={t`Назва підписаного файлу`} />
                </div>
            )}

            {files.isPending && <SkeletonTable rows={5} columns={4} />}

            {data && (
                <DataGrid
                    columns={columns}
                    result={data.files}
                    rowKey={(file) => file.id}
                    caption={t`Мої підписані файли`}
                    emptyIcon={FileSignature}
                    emptyTitle={search ? t`Нічого не знайдено` : t`Підписаних файлів ще немає`}
                    emptyText={
                        search ? t`Спробуйте іншу назву.` : t`Підпишіть файл і позначте «Зберегти копію в кабінеті» — він з'явиться тут.`
                    }
                    pageParam={pageParam}
                />
            )}

            <Dialog
                open={opened !== null}
                onClose={() => setOpened(null)}
                title={t`Підписані файли`}
                description={opened?.signatureFileName}
            >
                <List>
                    {opened?.originals.map((original) => (
                        <ListItem
                            key={original.id}
                            start={<Icon icon={FileText} />}
                            title={original.fileName}
                            meta={formatFileSize(original.size)}
                            end={
                                <Button
                                    variant="ghost"
                                    size="sm"
                                    icon={Download}
                                    iconOnly
                                    onClick={() => download(originalUrl(opened.id, original.id), original.fileName)}
                                >
                                    {t`Завантажити ${original.fileName}`}
                                </Button>
                            }
                        />
                    ))}
                </List>
            </Dialog>
        </section>
    );
}

/**
 * Props of {@link OriginalsButton}.
 */
interface OriginalsButtonProps {
    /** The signed file. */
    readonly file: SignedFileDto;
    /** Downloads one of the files kept beside the signature. */
    readonly onDownload: (original: SignedFileDto["originals"][number]) => void;
    /** Lists the files when there are several. */
    readonly onList: () => void;
}

/**
 * The files kept beside a detached signature: one downloads at once, several open a list; a signature that holds its
 * files has none.
 * @param props The props.
 * @returns The button, or nothing.
 */
function OriginalsButton({ file, onDownload, onList }: OriginalsButtonProps) {
    const { t } = useLingui();
    const [first] = file.originals;
    if (!first) {
        return null;
    }

    const count = file.originals.length;
    return count === 1 ? (
        <Button variant="ghost" size="sm" icon={FileDown} iconOnly onClick={() => onDownload(first)}>
            {t`Завантажити ${first.fileName}`}
        </Button>
    ) : (
        <Button variant="ghost" size="sm" icon={Files} iconOnly onClick={onList}>
            {t`Показати підписані файли (${count})`}
        </Button>
    );
}
