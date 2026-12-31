import { queryOptions } from "@tanstack/react-query";
import { orders } from "@/shared/api/requestKey";
import { api } from "@/shared/api/client";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { JobDto } from "@/shared/api/schema";

/**
 * The keys of the protocol and of the public code of a document. They begin like every other key of the documents, so a
 * change of the document reads them again too.
 */
export const documentVerificationKeys = {
    protocol: (id: string) => ["documents", "verification", id] as const,
    code: (id: string) => ["documents", "verification-code", id] as const,
};

/**
 * The verification protocol of a document: what the server established about every signature when it received it.
 * @param id The document.
 * @returns The query.
 */
export function documentVerificationQuery(id: string) {
    return queryOptions({
        queryKey: documentVerificationKeys.protocol(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/verification", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The public verification code of a document and what the person may do with it. Read anew by every opening: a code
 * revoked elsewhere must not be printed.
 * @param id The document.
 * @returns The query.
 */
export function verificationCodeQuery(id: string) {
    return queryOptions({
        queryKey: documentVerificationKeys.code(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/verification-code", { signal, params: { path: { id } } })),
        staleTime: 0,
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * What anybody learns of a document by its public code. A question counts towards the limit of the visitor's address, so
 * it is asked once, not at every return to the tab.
 * @param code The end of the public address (the organization's code and the document's one).
 * @returns The query.
 */
export function publicVerificationQuery(code: string) {
    return queryOptions({
        queryKey: ["verification", code],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/verification/{code}", { signal, params: { path: { code } } })),
        enabled: code !== "",
        refetchOnWindowFocus: false,
        refetchOnReconnect: false,
        // The page shows every failure itself, a refusal and a server that does not answer alike.
        meta: { loadErrors: "quiet" },
    });
}

/**
 * The address of the QR code's picture. The moment of the code's creation makes the picture of a new code another one for
 * the browser.
 * @param id The document.
 * @param createdAt When the code was created.
 * @returns The address.
 */
export function qrCodeUrl(id: string, createdAt: string | null): string {
    return `${apiUrl(`/api/v1/documents/${id}/verification-code/qr`)}?v=${encodeURIComponent(createdAt ?? "")}`;
}

/**
 * The changes of the public code.
 */
export const documentVerificationApi = {
    createCode: (id: string) => unwrap(api.POST("/api/v1/documents/{id}/verification-code", { params: { path: { id } } })),
    revokeCode: (id: string) => unwrap(api.DELETE("/api/v1/documents/{id}/verification-code", { params: { path: { id } } })),
};

/**
 * Orders the sheet of signatures of a document as a PDF.
 * @param id The document.
 * @returns The job that makes the file.
 */
export function orderSignatureSheet(id: string): Promise<JobDto> {
    return unwrap(api.POST("/api/v1/documents/{id}/sheet.pdf", { headers: orders, params: { path: { id } } }));
}

/**
 * Orders the verification protocol of a document as a PDF.
 * @param id The document.
 * @returns The job that makes the file.
 */
export function orderVerificationProtocol(id: string): Promise<JobDto> {
    return unwrap(api.POST("/api/v1/documents/{id}/protocol.pdf", { headers: orders, params: { path: { id } } }));
}
