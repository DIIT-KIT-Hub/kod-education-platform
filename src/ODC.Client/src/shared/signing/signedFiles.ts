import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { apiUrl } from "@/shared/api/organization";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type { SignFormat, SignLevel, SignPackaging } from "./client";

/**
 * The search, the order and the page of the list of signed files.
 */
export interface SignedFileFilters {
    readonly search?: string | undefined;
    readonly page: number;
    readonly pageSize: number;
    /** `title`, `format`, `check`, `created` or `size`; newest first without one. */
    readonly sortBy?: string | undefined;
    readonly descending?: boolean | undefined;
}

/**
 * The keys of the signed files' queries (a new or deleted file refreshes all of them).
 */
export const signedFileKeys = {
    all: ["signed-files"] as const,
    list: (filters: SignedFileFilters) => ["signed-files", filters] as const,
    limits: ["signed-files", "limits"] as const,
};

/**
 * The current user's space for signed files and the limits of one save, as the server enforces them (read before the
 * user chooses to keep a copy, so nothing is uploaded that would be refused for its size).
 * @returns The query.
 */
export function signedFileLimitsQuery() {
    return queryOptions({
        queryKey: signedFileKeys.limits,
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/signing/files/limits", { signal })),
    });
}

/**
 * A page of the current user's signed files with the space they take.
 * @param filters The search, the order and the page.
 * @returns The query.
 */
export function signedFilesQuery(filters: SignedFileFilters) {
    return queryOptions({
        queryKey: signedFileKeys.list(filters),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/signing/files", {
                    signal,
                    params: {
                        query: {
                            Search: filters.search,
                            Page: filters.page,
                            PageSize: filters.pageSize,
                            SortBy: filters.sortBy,
                            Descending: filters.sortBy ? filters.descending : undefined,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * Keeps a copy of a signature the signing tool made, with the files it signed, when the user chose to: the server
 * verifies it against the files as the user's (refusing what it cannot verify), reads the certificate and the time from
 * the signature itself and keeps the files only beside a detached signature.
 * @param signature The signature file.
 * @param files The signed files.
 * @param meta The format, packaging and level.
 * @returns The identifier of the kept file.
 */
export async function saveSignedFile(
    signature: File,
    files: readonly File[],
    meta: { readonly format: SignFormat; readonly packaging: SignPackaging; readonly level: SignLevel },
): Promise<string> {
    const created = await unwrap(
        api.POST("/api/v1/signing/files", {
            body: { format: meta.format, packaging: meta.packaging, level: meta.level, signature, files: [...files] },
            bodySerializer: toFormData,
        }),
    );
    return created.id;
}

/**
 * Deletes one of the current user's signed files.
 * @param id The signed file.
 */
export async function deleteSignedFile(id: string): Promise<void> {
    await unwrap(api.DELETE("/api/v1/signing/files/{id}", { params: { path: { id } } }));
}

/**
 * The address of the signature file of a signed file.
 * @param id The signed file.
 * @returns The address.
 */
export function signatureUrl(id: string): string {
    return apiUrl(`/api/v1/signing/files/${id}/signature`);
}

/**
 * The address of a signed file kept beside a detached signature.
 * @param id The signed file.
 * @param originalId The kept file.
 * @returns The address.
 */
export function originalUrl(id: string, originalId: string): string {
    return apiUrl(`/api/v1/signing/files/${id}/originals/${originalId}`);
}
