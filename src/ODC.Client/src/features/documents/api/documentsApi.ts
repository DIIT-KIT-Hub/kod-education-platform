import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { dashboardQuery } from "@/shared/api/dashboard";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type {
    AnnexRevisionDto,
    DocumentFieldInputDto,
    DocumentOrigin,
    DocumentScope,
    DocumentStatus,
    ParticipantRole,
    SignatureProfileDto,
} from "@/shared/api/schema";
import { stagesBody, withoutConditions, withoutInvited, type RouteStages } from "@/features/documents/lib/route";
import type { RouteDraft } from "@/features/documents/lib/savedRoutes";

/**
 * The filters, sorting and paging of the document registry (from the address).
 */
export interface DocumentFilters {
    readonly scope: DocumentScope;
    readonly status?: DocumentStatus | undefined;
    /** The type of the documents. */
    readonly typeId?: string | undefined;
    /** The tags a document must have, all of them. */
    readonly tags?: readonly string[] | undefined;
    readonly signedThisMonth?: true | undefined;
    /** The first Kyiv day of registration (`yyyy-MM-dd`). */
    readonly createdFrom?: string | undefined;
    /** The last Kyiv day of registration. */
    readonly createdTo?: string | undefined;
    /** The author. */
    readonly authorId?: string | undefined;
    /** The unit, with those under it. */
    readonly unitId?: string | undefined;
    /** A person on the route. */
    readonly participantId?: string | undefined;
    /** A counterparty the document names. */
    readonly counterpartyId?: string | undefined;
    /** The case the document lies in. */
    readonly caseFileId?: string | undefined;
    /** Only the documents that wait for somebody whose deadline has passed. */
    readonly overdue?: true | undefined;
    /** Only the documents with a resolution that waits for the user's report. */
    readonly withMyResolutions?: true | undefined;
    /** Whether the annexes are rows of their own; otherwise the row of their main document counts them. */
    readonly showAnnexes?: true | undefined;
    /** Whether the documents were made in the cabinet or signed elsewhere and brought in. */
    readonly origin?: DocumentOrigin | undefined;
    /** The documents to leave out, such as the one a picker is opened from (at most 50). */
    readonly exclude?: readonly string[] | undefined;
    readonly search?: string | undefined;
    /** Whether the words are looked for in the texts of the files too. */
    readonly content?: true | undefined;
    readonly page: number;
    readonly pageSize: number;
    readonly sortBy?: string | undefined;
    readonly descending: boolean;
}

/**
 * The keys of the document queries (invalidated after changes).
 */
export const documentKeys = {
    all: ["documents"] as const,
    list: (filters: DocumentFilters) => ["documents", "list", filters] as const,
    details: (id: string) => ["documents", "details", id] as const,
    edit: (id: string) => ["documents", "edit", id] as const,
};

/**
 * Reads the documents again after a change of one: its card, the lists and the figures of the home page, which count them.
 * @param queryClient The query cache.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshDocuments(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: documentKeys.all }),
        queryClient.invalidateQueries({ queryKey: dashboardQuery.queryKey }),
    ]);
}

/**
 * Reads the documents again after one was deleted. What was read of that one is not asked for again: its card is still on the
 * screen, and the server would answer that there is no such document.
 * @param queryClient The query cache.
 * @param id The deleted document.
 * @returns Settles once what is on the screen is fresh.
 */
export async function refreshAfterDeletion(queryClient: QueryClient, id: string): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: documentKeys.all, predicate: ({ queryKey }) => !queryKey.includes(id) }),
        queryClient.invalidateQueries({
            queryKey: documentKeys.all,
            predicate: ({ queryKey }) => queryKey.includes(id),
            refetchType: "none",
        }),
        queryClient.invalidateQueries({ queryKey: dashboardQuery.queryKey }),
    ]);
}

/**
 * A page of the registry.
 * @param filters The filters.
 * @returns The query.
 */
export function documentListQuery(filters: DocumentFilters) {
    return queryOptions({
        queryKey: documentKeys.list(filters),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/documents", {
                    signal,
                    params: {
                        query: {
                            Scope: filters.scope,
                            Status: filters.status,
                            TypeId: filters.typeId,
                            Tags: filters.tags && [...filters.tags],
                            SignedThisMonth: filters.signedThisMonth,
                            CreatedFrom: filters.createdFrom,
                            CreatedTo: filters.createdTo,
                            AuthorId: filters.authorId,
                            UnitId: filters.unitId,
                            ParticipantId: filters.participantId,
                            CounterpartyId: filters.counterpartyId,
                            CaseFileId: filters.caseFileId,
                            Overdue: filters.overdue,
                            WithMyResolutions: filters.withMyResolutions,
                            ShowAnnexes: filters.showAnnexes,
                            Origin: filters.origin,
                            Exclude: filters.exclude && [...filters.exclude],
                            Search: filters.search,
                            Content: filters.content,
                            Page: filters.page,
                            PageSize: filters.pageSize,
                            SortBy: filters.sortBy,
                            Descending: filters.descending,
                        },
                    },
                }),
            ),
        // The rows stay while a filter or the page changes; those of another section would stand under the wrong heading.
        placeholderData: (previous, query) => (query?.queryKey[2].scope === filters.scope ? previous : undefined),
    });
}

/**
 * A document with its route, signatures and the actions the user may take.
 * @param id The document.
 * @returns The query.
 */
export function documentQuery(id: string) {
    return queryOptions({
        queryKey: documentKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}", { signal, params: { path: { id } } })),
    });
}

/**
 * A document as the editor shows it.
 * @param id The document.
 * @returns The query.
 */
export function documentEditQuery(id: string) {
    return queryOptions({
        queryKey: documentKeys.edit(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/{id}/edit", { signal, params: { path: { id } } })),
        staleTime: 0,
        // The form takes its first values from the answer, so it never opens with an earlier one.
        gcTime: 0,
    });
}

/**
 * The units the user may register documents in.
 */
export const authorUnitsQuery = queryOptions({
    queryKey: ["documents", "author-units"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/author-units", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * Finds users to add to a route.
 * @param term A part of the name or e-mail (at least two characters).
 * @param role What the route would ask of them: not everyone may be asked for everything.
 * @returns The query.
 */
export function participantSearchQuery(term: string, role: ParticipantRole) {
    return queryOptions({
        queryKey: ["documents", "signers", term, role],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/signers", { signal, params: { query: { term, role } } })),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * The saved routes the user may start a document from: their own first, then the organization's, each by name.
 */
export const savedRoutesQuery = queryOptions({
    queryKey: ["saved-routes"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/saved-routes", { signal })),
    staleTime: 60_000,
});

/**
 * Reads the saved routes again after a change of one.
 * @param queryClient The query cache.
 * @returns Settles once the list is fresh.
 */
export async function refreshSavedRoutes(queryClient: QueryClient): Promise<void> {
    await queryClient.invalidateQueries({ queryKey: savedRoutesQuery.queryKey });
}

/**
 * A saved route as its form holds it.
 */
export interface SavedRouteForm extends RouteDraft {
    /** The name. */
    readonly name: string;
    /** Whether everybody in the organization who creates documents sees it. */
    readonly isShared: boolean;
}

/**
 * The body of a new or changed saved route.
 * @param form The form.
 * @returns The body.
 */
function savedRouteBody(form: SavedRouteForm) {
    const stages = withoutInvited(form.stages);
    return {
        name: form.name,
        isShared: form.isShared,
        signatureFormat: form.signature?.format ?? null,
        signaturePackaging: form.signature?.packaging ?? null,
        signatureLevel: form.signature?.level ?? null,
        signatureInternational: form.signature?.international ?? false,
        stages: stagesBody(form.isShared ? stages : withoutConditions(stages)),
        ...(form.isShared && form.forTypeId ? { forTypeId: form.forTypeId } : {}),
    };
}

/**
 * The changes of saved routes.
 */
export const savedRoutesApi = {
    create: async (form: SavedRouteForm): Promise<string> =>
        (await unwrap(api.POST("/api/v1/saved-routes", { body: savedRouteBody(form) }))).id,
    update: (id: string, form: SavedRouteForm, revision: string | null) =>
        unwrap(api.PUT("/api/v1/saved-routes/{id}", { params: { path: { id } }, body: { ...savedRouteBody(form), revision } })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/saved-routes/{id}", { params: { path: { id } } })),
};

/**
 * The fields of a new or changed document.
 */
export interface DocumentForm {
    readonly title: string;
    readonly description: string;
    readonly typeId: string;
    /** The values of the type's own fields. */
    readonly fields: readonly DocumentFieldInputDto[];
    readonly tags: readonly string[];
    /** The identifiers of the counterparties. */
    readonly counterpartyIds: readonly string[];
    readonly unitId: string;
    /** The stages of the route in order. */
    readonly stages: RouteStages;
    /** The signature every signer makes: the format, packaging and level the author chose. */
    readonly signature: SignatureProfileDto;
    /** Sends the document to signing right away. */
    readonly submit: boolean;
    /** The file (a new document needs it, a template or a text; a changed one keeps what it has without any of them). */
    readonly file: File | null;
    /** The template the cabinet makes the file from, if any. */
    readonly templateId: string | null;
    /** The text the cabinet makes the file of, if any. */
    readonly bodyHtml: string | null;
}

/**
 * The multipart fields of a document (without its file).
 * @param form The form.
 * @returns The fields.
 */
function documentFields(form: DocumentForm) {
    return {
        title: form.title,
        description: form.description || null,
        typeId: form.typeId,
        fields: form.fields.map(({ key, value }) => ({ key, value })),
        tags: [...form.tags],
        counterpartyIds: [...form.counterpartyIds],
        organizationUnitId: form.unitId,
        stages: stagesBody(form.stages),
        signatureFormat: form.signature.format,
        signaturePackaging: form.signature.packaging,
        signatureLevel: form.signature.level,
        signatureInternational: form.signature.international ?? false,
        submit: form.submit,
        templateId: form.templateId,
        bodyHtml: form.bodyHtml,
    };
}

/** The revision of a document or an annex nobody has changed since it was created (matches Document.Revision). */
export const firstRevision = 1;

/**
 * The changes of documents.
 */
export const documentsApi = {
    create: async (form: DocumentForm): Promise<string> => {
        const body = { ...documentFields(form), file: form.file ?? undefined };
        const created = await unwrap(api.POST("/api/v1/documents", { body, bodySerializer: toFormData }));
        return created.id;
    },
    /**
     * Changes a document from the revision the form was opened with: the server refuses an earlier one than it has now. One that is
     * sent at once goes with its annexes, so it names those the form shows too.
     */
    update: (id: string, revision: number, form: DocumentForm, annexes: readonly AnnexRevisionDto[] = []) =>
        unwrap(
            api.PUT("/api/v1/documents/{id}", {
                params: { path: { id } },
                body: { revision, annexRevisions: [...annexes], ...documentFields(form), file: form.file ?? undefined },
                bodySerializer: toFormData,
            }),
        ),
    /** Makes the file of a draft from its template or text as they are saved. */
    compose: (id: string) => unwrap(api.POST("/api/v1/documents/{id}/composition", { params: { path: { id } } })),
    /** Sends a saved document along its route as the person was shown it: the server refuses when it or an annex has changed since. */
    submit: (id: string, revision: number | null, annexes: readonly AnnexRevisionDto[]) =>
        unwrap(
            api.PUT("/api/v1/documents/{id}/status", {
                params: { path: { id } },
                body: { status: "InSigning", revision, annexRevisions: [...annexes] },
            }),
        ),
    setStatus: (id: string, status: "Draft" | "Archived") =>
        unwrap(api.PUT("/api/v1/documents/{id}/status", { params: { path: { id } }, body: { status } })),
    restore: (id: string) => unwrap(api.POST("/api/v1/documents/{id}/restore", { params: { path: { id } } })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/documents/{id}", { params: { path: { id } } })),
    reject: (id: string, reason: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/rejections", { params: { path: { id } }, body: { reason } })),
    approve: (id: string, submittedAt: string | null, comment: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/approval", { params: { path: { id } }, body: { submittedAt, comment: comment || null } })),
    declineApproval: (id: string, submittedAt: string | null, reason: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/approval-refusal", { params: { path: { id } }, body: { submittedAt, reason } })),
    acknowledge: (id: string, submittedAt: string | null) =>
        unwrap(api.POST("/api/v1/documents/{id}/acknowledgement", { params: { path: { id } }, body: { submittedAt } })),
};
