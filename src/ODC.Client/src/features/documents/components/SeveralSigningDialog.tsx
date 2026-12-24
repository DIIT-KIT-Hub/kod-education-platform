import { useLingui } from "@lingui/react/macro";
import { useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { Dialog } from "@/shared/ui/Dialog";
import { SeveralSigning } from "./SeveralSigning";

/**
 * Props of {@link SeveralSigningDialog}.
 */
export interface SeveralSigningDialogProps {
    /** Whether the window is shown. */
    readonly open: boolean;
    /** The documents chosen in the register. */
    readonly items: readonly DocumentListItemDto[];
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
export function SeveralSigningDialog({ open, items, onDone, onClose }: SeveralSigningDialogProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);
    return (
        <Dialog open={open} wide locked={busy} onClose={onClose} title={t`Підписання кількох документів`}>
            {open && <SeveralSigning items={items} onBusyChange={setBusy} onDone={onDone} onClose={onClose} />}
        </Dialog>
    );
}
