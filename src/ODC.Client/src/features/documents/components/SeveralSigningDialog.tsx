import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Info, RotateCw, TriangleAlert } from "lucide-react";
import { lazy, Suspense, useState } from "react";
import { loadErrorMessage } from "@/shared/api/loadErrors";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { fittingDocuments, signingListQuery, type ChosenDocument } from "@/features/documents/api/severalDocumentsApi";
import { maxSelected } from "@/features/documents/lib/selection";
import type { SeveralSigningProps } from "./SeveralSigning";

/**
 * The list to read, the key and the signing itself: loaded when the window first opens, so neither the register nor a card
 * holds the signing code for whoever only reads.
 */
const SeveralSigning = lazy(() => import("./SeveralSigning").then((module) => ({ default: module.SeveralSigning })));

/**
 * Props of {@link SeveralSigningDialog}.
 */
export interface SeveralSigningDialogProps {
    /** Whether the window is shown. */
    readonly open: boolean;
    /** The chosen documents; each is signed with its annexes. */
    readonly items: readonly ChosenDocument[];
    /** Whether it is one document with its annexes, opened from its card: none may be taken off. */
    readonly fixed?: boolean;
    /** Whether the seal of the organization is put on them instead of the person's signature. */
    readonly seal?: boolean;
    /** Told of the documents that were signed. */
    readonly onDone: (ids: readonly string[]) => void;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * The window that signs several documents with a key read once. Closing it takes its content away, which ends the worker
 * and every key it held.
 * @param props The props.
 * @returns The window.
 */
export function SeveralSigningDialog({ open, items, fixed = false, seal = false, onDone, onClose }: SeveralSigningDialogProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);
    const title = fixed ? t`Підписання документа з додатками` : t`Підписання кількох документів`;
    return (
        <Dialog open={open} wide locked={busy} onClose={onClose} title={seal ? t`Печатка на документі з додатками` : title}>
            {open && (
                <Suspense fallback={<SkeletonList rows={3} />}>
                    {items.some((item) => item.annexCount > 0) ? (
                        <WithAnnexes chosen={items} fixed={fixed} seal={seal} onBusyChange={setBusy} onDone={onDone} onClose={onClose} />
                    ) : (
                        <SeveralSigning
                            items={items.map((item) => ({ ...item, chosenId: item.id }))}
                            fixed={fixed}
                            seal={seal}
                            onBusyChange={setBusy}
                            onDone={onDone}
                            onClose={onClose}
                        />
                    )}
                </Suspense>
            )}
        </Dialog>
    );
}

/**
 * Props of {@link WithAnnexes}.
 */
interface WithAnnexesProps extends Omit<SeveralSigningProps, "items"> {
    /** The chosen documents. */
    readonly chosen: readonly ChosenDocument[];
}

/**
 * Finds the annexes of the chosen documents, then signs them all together.
 * @param props The props.
 * @returns The content of the window.
 */
function WithAnnexes({ chosen, ...signing }: WithAnnexesProps) {
    const { t } = useLingui();
    // The register behind the window changes as the documents are signed: the list stays the one it was opened for.
    const [fitting] = useState(() => fittingDocuments(chosen));
    const [leftOut] = useState(chosen.length - fitting.length);
    const list = useQuery(signingListQuery(fitting, signing.seal));
    const most = maxSelected;

    if (list.isPending) {
        return <SkeletonList rows={3} />;
    }

    if (list.isError) {
        return (
            <Alert tone="danger" icon={TriangleAlert} title={t`Не вдалося завантажити перелік додатків`}>
                <div className={layout.stack}>
                    <p>{loadErrorMessage(list.error)}</p>
                    <div className={layout.cluster}>
                        <Button variant="secondary" size="sm" icon={RotateCw} busy={list.isFetching} onClick={() => void list.refetch()}>
                            {t`Спробувати ще раз`}
                        </Button>
                    </div>
                </div>
            </Alert>
        );
    }

    if (list.data.length === 0) {
        return (
            <p>{signing.seal ? t`Документ і його додатки вже не очікують на печатку.` : t`Ці документи вже не очікують на Ваш підпис.`}</p>
        );
    }

    return (
        <div className={layout.stackLg}>
            {leftOut > 0 && (
                <Alert tone="outline" icon={Info} title={t`Частина документів лишилася на наступний раз`}>
                    {t`Разом із додатками за один раз можна підписати не більше ${most} документів. Не вміщено: ${leftOut}.`}
                </Alert>
            )}
            <SeveralSigning items={list.data} {...signing} />
        </div>
    );
}
