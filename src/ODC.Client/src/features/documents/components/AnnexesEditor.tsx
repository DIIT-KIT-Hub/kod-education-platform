import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Paperclip, Pencil } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { AnnexDto, DocumentTypeOptionDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { formatFileSize } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { FileDrop } from "@/shared/ui/FileDrop";
import { Progress } from "@/shared/ui/Progress";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { annexesApi, annexesQuery, maxAnnexes } from "@/features/documents/api/annexesApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { fittingFiles, moved, titleOfFile } from "@/features/documents/lib/annexes";
import { AnnexButtons } from "./AnnexButtons";
import { AnnexDialog } from "./AnnexDialog";
import styles from "./Annexes.module.css";

/**
 * Props of {@link AnnexesEditor}.
 */
export interface AnnexesEditorProps {
    /** The main document. */
    readonly documentId: string;
    /** The types of documents of the organization. */
    readonly types: readonly DocumentTypeOptionDto[];
    /** The accepted file types. */
    readonly accept: string;
    /** Whether the document itself is being saved. */
    readonly disabled: boolean;
    /** Told when a change of the annexes begins and ends: the document is not sent meanwhile. */
    readonly onBusyChange: (busy: boolean) => void;
}

/**
 * The window opened for an annex; a closed one keeps its place, so the focus returns to the page.
 */
interface Opened {
    /** The annex. */
    readonly annex: AnnexDto;
    /** Whether the window is shown. */
    readonly shown: boolean;
    /** Its number: every opening starts anew. */
    readonly round: number;
}

/**
 * The annexes of a saved document in its editor. Every change goes to the server at once, apart from the form around it.
 * @param props The props.
 * @returns The section of the editor.
 */
export function AnnexesEditor({ documentId, types, accept, disabled, onBusyChange }: AnnexesEditorProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const annexes = useQuery(annexesQuery(documentId));
    const [busy, setBusy] = useState(false);
    const [opened, setOpened] = useState<Opened | null>(null);
    const items = annexes.data ?? [];
    const blocked = busy || disabled;

    /**
     * Makes a change and reads the annexes again, after a failure too: a part of it may have been made.
     * @param work The change.
     * @param failed The words for a failure without its own.
     */
    async function run(work: () => Promise<unknown>, failed: string): Promise<void> {
        setBusy(true);
        onBusyChange(true);
        try {
            await work();
        } catch (failure) {
            toast(describeError(failure, failed), { tone: "error" });
        }

        await refreshDocuments(queryClient);
        setBusy(false);
        onBusyChange(false);
    }

    /**
     * Adds the chosen files one after another, each as an annex.
     * @param files The files.
     */
    async function add(files: readonly File[]): Promise<void> {
        const { files: fitting, problem } = fittingFiles(files, accept, items.length);
        if (problem) {
            toast(t(problem), { tone: "warning" });
        }

        if (fitting.length === 0) {
            return;
        }

        await run(
            async () => {
                for (const file of fitting) {
                    await annexesApi.add(documentId, titleOfFile(file.name), file);
                }

                toast(fitting.length === 1 ? t`Додаток додано` : t`Додатки додано`);
            },
            t`Не вдалося додати додаток. Спробуйте ще раз.`,
        );
    }

    /**
     * Opens the window of an annex anew with what the server has now; one that is gone closes it.
     * @param id The annex.
     */
    async function reopen(id: string): Promise<void> {
        await refreshDocuments(queryClient);
        // A reading that failed is told by the query itself, and the window stays with what was entered.
        const state = queryClient.getQueryState(annexesQuery(documentId).queryKey);
        if (state?.status !== "success" || state.isInvalidated) {
            return;
        }

        const annex = state.data?.find((item) => item.id === id);
        if (annex) {
            setOpened((previous) => ({ annex, shown: true, round: (previous?.round ?? 0) + 1 }));
        } else {
            toast(t`Цього додатка вже немає в документі.`, { tone: "warning" });
            setOpened((previous) => previous && { ...previous, shown: false });
        }
    }

    /**
     * Takes an annex off after a confirmation.
     * @param annex The annex.
     */
    async function remove(annex: AnnexDto): Promise<void> {
        const title = insideQuotes(annex.title);
        const agreed = await confirm({
            title: t`Прибрати додаток?`,
            text: annex.canBeDeleted
                ? t`Додаток «${title}» і його файл буде видалено. Відновити їх не можна.`
                : t`Додаток «${title}» має підписи, тому не зникне, а стане окремим документом.`,
            confirmText: t`Прибрати`,
            danger: true,
        });
        if (agreed) {
            await run(
                async () => {
                    await annexesApi.remove(documentId, annex.id);
                    toast(t`Додаток прибрано`);
                },
                t`Не вдалося прибрати додаток. Спробуйте ще раз.`,
            );
        }
    }

    return (
        <Card title={t`Додатки`} subtitle={t`Файли, які проходять маршрут разом із документом. Зміни додатків зберігаються одразу.`}>
            {annexes.isPending && <SkeletonList rows={2} />}
            {items.length > 0 && (
                <ol className={styles.list}>
                    {items.map((annex, index) => {
                        const { title, registrationNumber } = annex;
                        return (
                            <li key={annex.id} className={styles.annex}>
                                <span className={styles.text}>
                                    <span className={styles.title}>{title}</span>
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {t(numberLabel(registrationNumber))} · {annex.type.name}
                                    </span>
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {annex.file.fileName} · {formatFileSize(annex.file.size)}
                                    </span>
                                </span>
                                <span className={styles.actions}>
                                    <Button
                                        variant="ghost"
                                        iconOnly
                                        icon={Pencil}
                                        disabled={blocked}
                                        onClick={() => setOpened((previous) => ({ annex, shown: true, round: (previous?.round ?? 0) + 1 }))}
                                    >
                                        {t`Змінити додаток: ${title}`}
                                    </Button>
                                    <AnnexButtons
                                        title={title}
                                        index={index}
                                        count={items.length}
                                        disabled={blocked}
                                        fixed={annex.isReceived}
                                        onMove={(by) =>
                                            void run(
                                                () =>
                                                    annexesApi.reorder(
                                                        documentId,
                                                        moved(items, index, by).map((item) => item.id),
                                                    ),
                                                t`Не вдалося змінити порядок додатків. Спробуйте ще раз.`,
                                            )
                                        }
                                        onRemove={() => void remove(annex)}
                                    />
                                </span>
                            </li>
                        );
                    })}
                </ol>
            )}
            {annexes.isSuccess && items.length < maxAnnexes && (
                <FileDrop
                    compact
                    multiple
                    icon={Paperclip}
                    accept={accept}
                    disabled={blocked}
                    title={t`Додати додатки`}
                    hint={t`Кожен файл стане окремим додатком · до 25 МБ`}
                    onFiles={(files) => void add(files)}
                />
            )}
            {busy && <Progress />}
            {opened && (
                <AnnexDialog
                    key={opened.round}
                    documentId={documentId}
                    annex={opened.annex}
                    types={types}
                    accept={accept}
                    open={opened.shown}
                    onSaved={() => refreshDocuments(queryClient)}
                    onReload={() => reopen(opened.annex.id)}
                    onClose={() => setOpened((previous) => previous && { ...previous, shown: false })}
                />
            )}
        </Card>
    );
}
