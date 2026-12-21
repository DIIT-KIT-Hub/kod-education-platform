import { Dialog } from "@/shared/ui/Dialog";
import { PdfViewer, type PdfViewerProps } from "./PdfViewer";

/**
 * Props of {@link PdfDialog}.
 */
export interface PdfDialogProps extends PdfViewerProps {
    /** Whether the window is shown. The file is read when it opens and let go of when it closes. */
    readonly open: boolean;
    /** Called when the person closes it. */
    readonly onClose: () => void;
}

/**
 * A window for reading a PDF inside the cabinet, as large as the screen allows.
 * @param props The props.
 * @returns The dialog.
 */
export function PdfDialog({ open, onClose, ...viewer }: PdfDialogProps) {
    return (
        // The dialog stays in the page while it is closed, so closing gives the focus back; the name is not read out then.
        <Dialog open={open} onClose={onClose} full title={open ? viewer.fileName : ""}>
            {open && <PdfViewer {...viewer} />}
        </Dialog>
    );
}
