import { useEffect } from "react";
import { documentCardApi } from "@/features/documents/api/documentCardApi";

/**
 * Tells the server that the person opened the card of a document, once per opening. The author's own openings are not
 * sent: the server counts none of them. A record that fails is nobody's concern.
 * @param documentId The document.
 * @param own Whether the person is its author.
 */
export function useRecordedView(documentId: string, own: boolean): void {
    useEffect(() => {
        if (!own) {
            documentCardApi.recordView(documentId).catch(() => undefined);
        }
    }, [documentId, own]);
}
