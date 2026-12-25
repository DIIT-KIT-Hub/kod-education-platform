import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FolderInput } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { CaseFileListItemDto } from "@/shared/api/schema";
import { useReveal } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { toast } from "@/shared/ui/Toast";
import { caseFilingApi, refreshFiling } from "@/features/documents/api/caseFilingApi";
import { inTurn, isRefusalOfOne, type Progress } from "@/features/documents/lib/inTurn";
import { CaseSearch } from "./CaseSearch";
import { ProgressList } from "./ProgressList";

/**
 * Props of {@link FileIntoCaseDialog}.
 */
export interface FileIntoCaseDialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** The completed documents. */
    readonly documents: readonly { readonly id: string; readonly title: string; readonly registrationNumber: string | null }[];
    /** Told of the documents that were put into the case. */
    readonly onDone?: (ids: readonly string[]) => void;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Puts one or several completed documents into a case, one after another. Once all of them are there it closes; otherwise it
 * stays with the reason of every refusal.
 * @param props The props.
 * @returns The dialog.
 */
export function FileIntoCaseDialog({ open, documents, onDone, onClose }: FileIntoCaseDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [target, setTarget] = useState<CaseFileListItemDto | null>(null);
    const [progress, setProgress] = useState<Readonly<Record<string, Progress>>>({});
    const [running, setRunning] = useState(false);
    const [started, setStarted] = useState(false);
    const stopping = useRef(false);
    const result = useReveal(started);
    const left = documents.filter((item) => progress[item.id]?.state !== "done");
    const total = documents.length;
    const doneCount = total - left.length;

    // Leaving the page stops before the next document.
    useEffect(() => {
        stopping.current = false;
        return () => {
            stopping.current = true;
        };
    }, []);

    /**
     * Puts the documents that are not there yet into the case.
     * @param caseFile The case.
     */
    async function file(caseFile: CaseFileListItemDto): Promise<void> {
        stopping.current = false;
        setStarted(true);
        setRunning(true);
        setProgress((current) => Object.fromEntries(Object.entries(current).filter(([, { state }]) => state === "done")));
        const { done } = await inTurn(
            left.map((item) => item.id),
            {
                work: async (id) => {
                    await caseFilingApi.file(id, caseFile.id);
                },
                onProgress: (id, state) => setProgress((current) => ({ ...current, [id]: state })),
                describe: (failure) => describeError(failure, t`Не вдалося покласти документ до справи. Спробуйте ще раз.`),
                endsAll: (failure) => !isRefusalOfOne(failure),
                stopped: () => stopping.current,
            },
        );
        setRunning(false);
        if (done.length === 0) {
            return;
        }

        onDone?.(done);
        if (done.length === left.length) {
            const { index } = caseFile;
            toast(total === 1 ? t`Документ покладено до справи ${index}` : t`Документи покладено до справи ${index}`);
            onClose();
        }

        await refreshFiling(queryClient);
    }

    return (
        <Dialog
            open={open}
            wide
            locked={running}
            onClose={onClose}
            title={total === 1 ? t`Покласти документ до справи` : t`Покласти документи до справи`}
            description={t`Додатки переходять разом з основним документом. Строк зберігання визначає справа.`}
            actions={
                <>
                    {!running && (
                        <Button variant="secondary" onClick={onClose}>
                            {started ? t`Закрити` : t`Скасувати`}
                        </Button>
                    )}
                    <Button
                        icon={FolderInput}
                        busy={running}
                        disabled={target === null || left.length === 0}
                        onClick={() => target && void file(target)}
                    >
                        {started && !running ? t`Спробувати решту ще раз` : t`Покласти до справи`}
                    </Button>
                </>
            }
        >
            <div ref={result} className={layout.stack}>
                <p className={started ? undefined : layout.visuallyHidden} role="status">
                    {started && t`Покладено до справи: ${doneCount} з ${total}`}
                </p>
                {started ? (
                    <ProgressList asked="File" documents={documents} progress={progress} running={running} />
                ) : (
                    <CaseSearch filing chosenId={target?.id} onPick={setTarget} />
                )}
            </div>
        </Dialog>
    );
}
