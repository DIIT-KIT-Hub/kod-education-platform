import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import { documentKeys } from "./documentsApi";

/**
 * What is read: a file chosen in a form, or the saved file of a document.
 */
export type CaptureTarget =
    | {
          /** The file of the form of a received document, or of the editor. */
          readonly kind: "incoming" | "new";
          /** The chosen file. */
          readonly file: File;
      }
    | {
          /** The current file of a document that is on the server. */
          readonly kind: "saved";
          /** The document. */
          readonly documentId: string;
      };

/**
 * One reading of a file: the same file read anew is another one.
 */
export interface CaptureRequest {
    /** Tells the readings apart: a file has nothing in the key of a query that would. */
    readonly id: string;
    /** What is read. */
    readonly target: CaptureTarget;
}

/**
 * The data found in a file. Nothing of it is kept: neither on the server nor here once the form is closed. A failure is a
 * short line of the form ({@link CaptureStatus}), never a toast.
 * @param request The reading, or null while no file is chosen.
 * @param recognize Whether the words of a scan are recognized, which takes longer.
 * @returns The query.
 */
export function captureQuery(request: CaptureRequest | null, recognize: boolean) {
    return queryOptions({
        // Not a key of the documents: a change of a document must not have the file of an open form read again.
        queryKey: ["capture", request, recognize],
        queryFn: async ({ signal }) => (request ? await read(request.target, recognize, signal) : null),
        enabled: request !== null,
        retry: false,
        staleTime: Infinity,
        gcTime: 0,
        refetchOnWindowFocus: false,
        refetchOnReconnect: false,
        meta: { loadErrors: "quiet" },
    });
}

/**
 * Asks the server for the data of a file.
 * @param target What is read.
 * @param recognize Whether the words of a scan are recognized.
 * @param signal Cancels the request.
 * @returns What was found.
 */
function read(target: CaptureTarget, recognize: boolean, signal: AbortSignal) {
    switch (target.kind) {
        case "saved":
            return unwrap(
                api.GET("/api/v1/documents/{id}/capture", {
                    signal,
                    params: { path: { id: target.documentId }, query: { recognize } },
                }),
            );
        case "incoming":
            return unwrap(
                api.POST("/api/v1/incoming-documents/readings", {
                    signal,
                    body: { file: target.file, recognize },
                    bodySerializer: toFormData,
                }),
            );
        default:
            return unwrap(
                api.POST("/api/v1/documents/readings", {
                    signal,
                    body: { file: target.file, recognize },
                    bodySerializer: toFormData,
                }),
            );
    }
}

/**
 * What the cabinet could compare of a document without judging it. Whoever may not see it gets a refusal, and the card shows
 * nothing.
 * @param id The document.
 * @returns The query.
 */
export function documentChecksQuery(id: string) {
    return queryOptions({
        queryKey: [...documentKeys.all, "checks", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/checks", { signal, params: { path: { id } } })),
        meta: { loadErrors: "quiet" },
    });
}
