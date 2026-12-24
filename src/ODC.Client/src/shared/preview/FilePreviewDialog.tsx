import { PdfDialog } from "@/shared/pdf/PdfDialog";
import { Dialog } from "@/shared/ui/Dialog";
import { previewKind } from "./fileContent";
import { FilePreview } from "./FilePreview";

/**
 * Props of {@link FilePreviewDialog}.
 */
export interface FilePreviewDialogProps {
    /** Whether the window is shown. The file is read when it opens and let go of when it closes. */
    readonly open: boolean;
    /** Called when the person closes it. */
    readonly onClose: () => void;
    /** The name of the file: with {@link isPdf} it decides how the file is shown. */
    readonly fileName: string;
    /** Whether the server registered the file as a PDF. */
    readonly isPdf: boolean;
    /**
     * Gives the bytes to show. The caller has checked them against the registered SHA-256, so what is read is what is
     * signed. They are left as they are.
     */
    readonly load: (signal: AbortSignal) => Promise<ArrayBuffer>;
    /** The address the same file is downloaded from. */
    readonly downloadUrl: string;
}

/**
 * A window for reading a document's file inside the cabinet: a PDF, an image or a text. Nothing in the file is active.
 * @param props The props.
 * @returns The dialog, or nothing for a file that can only be downloaded (see `previewKind`).
 */
export function FilePreviewDialog({ open, onClose, isPdf, ...viewer }: FilePreviewDialogProps) {
    const kind = previewKind(viewer.fileName, isPdf);
    if (kind === null) {
        return null;
    }

    if (kind === "pdf") {
        return <PdfDialog open={open} onClose={onClose} {...viewer} />;
    }

    return (
        // The dialog stays in the page while it is closed, so closing gives the focus back; the name is not read out then.
        <Dialog open={open} onClose={onClose} full title={open ? viewer.fileName : ""}>
            {open && <FilePreview kind={kind} {...viewer} />}
        </Dialog>
    );
}
