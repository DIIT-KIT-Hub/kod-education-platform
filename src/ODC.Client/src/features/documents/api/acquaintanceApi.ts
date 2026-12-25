import { keepPreviousData, queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { AcquaintanceEntryState, AcquaintanceRecipientDto, RegisterFormat, StartAcquaintanceRequestDto } from "@/shared/api/schema";
import { downloadAnswer } from "@/shared/lib/download";

/** The shortest text the recipients are looked for by (the server's rule). */
export const minRecipientTerm = 2;

/**
 * The keys of the acquaintance. They begin like every other key of the documents, so a change of the document (and a live
 * notification about one) reads them again too.
 */
export const acquaintanceKeys = {
    document: (id: string) => ["documents", "acquaintance", id] as const,
    sheet: (id: string, roundId: string) => ["documents", "acquaintance", id, "sheet", roundId] as const,
};

/**
 * What the sheet of a round shows of its people.
 */
export interface SheetFilters {
    /** The unit, if one is chosen. */
    readonly unitId?: string | undefined;
    /** The state, if one is chosen. */
    readonly state?: AcquaintanceEntryState | undefined;
}

/**
 * The acquaintance of a document: what is asked of the person themselves, and the rounds for whoever keeps them.
 * @param id The document.
 * @returns The query.
 */
export function documentAcquaintanceQuery(id: string) {
    return queryOptions({
        queryKey: acquaintanceKeys.document(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/acquaintance", { signal, params: { path: { id } } })),
    });
}

/**
 * Finds units, positions, groups and people a document may be sent to.
 * @param term A part of the name.
 * @returns The query.
 */
export function acquaintanceRecipientsQuery(term: string) {
    return queryOptions({
        queryKey: ["acquaintance-recipients", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/acquaintance-recipients", { signal, params: { query: { term } } })),
        enabled: term.length >= minRecipientTerm,
        staleTime: 60_000,
    });
}

/**
 * Counts the people a choice of recipients comes to.
 * @param id The document.
 * @param recipients The choice.
 * @param requiresSignature Whether the acknowledgement is signed: an earlier one without a signature does not count then.
 * @returns The query.
 */
export function recipientCountQuery(id: string, recipients: readonly AcquaintanceRecipientDto[], requiresSignature: boolean) {
    return queryOptions({
        queryKey: ["documents", "acquaintance-count", id, recipients, requiresSignature],
        queryFn: ({ signal }) =>
            unwrap(
                api.POST("/api/v1/documents/{id}/acquaintance/recipient-counts", {
                    signal,
                    params: { path: { id } },
                    body: { recipients: [...recipients], requiresSignature },
                }),
            ),
        enabled: recipients.length > 0,
        placeholderData: keepPreviousData,
    });
}

/**
 * The head of the sheet of a round: the document, the numbers and the units of its people.
 * @param id The document.
 * @param roundId The round.
 * @returns The query.
 */
export function acquaintanceSheetQuery(id: string, roundId: string) {
    return queryOptions({
        queryKey: acquaintanceKeys.sheet(id, roundId),
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/documents/{id}/acquaintance/rounds/{roundId}", { signal, params: { path: { id, roundId } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * A page of the people of a round.
 * @param id The document.
 * @param roundId The round.
 * @param filters The unit and the state.
 * @param page The page.
 * @returns The query.
 */
export function acquaintanceEntriesQuery(id: string, roundId: string, filters: SheetFilters, page: number) {
    return queryOptions({
        queryKey: [...acquaintanceKeys.sheet(id, roundId), "entries", filters, page],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/documents/{id}/acquaintance/rounds/{roundId}/entries", {
                    signal,
                    params: { path: { id, roundId }, query: { ...filters, page } },
                }),
            ),
        placeholderData: keepPreviousData,
    });
}

/**
 * The address of the signed statement of a person.
 * @param id The document.
 * @param roundId The round.
 * @param entryId The person's place in the round.
 * @returns The address of the file.
 */
export function acquaintanceSignatureUrl(id: string, roundId: string, entryId: string): string {
    return apiUrl(`/api/v1/documents/${id}/acquaintance/rounds/${roundId}/entries/${entryId}/signature`);
}

/**
 * The changes of the acquaintance.
 */
export const acquaintanceApi = {
    /** Confirms that the person has read the file they were shown. */
    confirm: (id: string, roundId: string, fileSha256: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/acquaintance", { params: { path: { id } }, body: { roundId, fileSha256 } })),
    /** Asks for the statement the person signs. */
    statement: (id: string, roundId: string, fileSha256: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/acquaintance/statement", { params: { path: { id } }, body: { roundId, fileSha256 } })),
    /** Sends the signed statement. */
    sign: (id: string, roundId: string, token: string, signature: string) =>
        unwrap(
            api.POST("/api/v1/documents/{id}/acquaintance/signature", { params: { path: { id } }, body: { roundId, token, signature } }),
        ),
    /** Starts a round. */
    start: (id: string, body: StartAcquaintanceRequestDto) =>
        unwrap(api.POST("/api/v1/documents/{id}/acquaintance/rounds", { params: { path: { id } }, body })),
    /** Adds the people who joined the chosen units, positions and groups since. */
    addNewEmployees: (id: string, roundId: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/acquaintance/rounds/{roundId}/recipients", { params: { path: { id, roundId } } })),
    /** Reminds whoever has not acknowledged the document. */
    remind: (id: string, roundId: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/acquaintance/rounds/{roundId}/reminders", { params: { path: { id, roundId } } })),
    /** Closes a round. */
    close: (id: string, roundId: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/acquaintance/rounds/{roundId}/closure", { params: { path: { id, roundId } } })),
    /** Saves the whole sheet with its filters to a file and returns the file's name. */
    exportSheet: (id: string, roundId: string, filters: SheetFilters, format: RegisterFormat): Promise<string> =>
        downloadAnswer(
            api.POST("/api/v1/documents/{id}/acquaintance/rounds/{roundId}/exports", {
                params: { path: { id, roundId } },
                body: { format, ...filters },
                parseAs: "blob",
            }),
            `acquaintance.${format.toLowerCase()}`,
        ),
};
