import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { dealRoomsKey } from "@/shared/api/dealRooms";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import { orders } from "@/shared/api/requestKey";
import type {
    AcceptDealRoomOfferRequestDto,
    CreateDealRoomRequestDto,
    DealRoomRole,
    DealRoomState,
    JobDto,
    ReportFormat,
    UpdateDealRoomDocumentRequestDto,
    UpdateDealRoomRequestDto,
} from "@/shared/api/schema";

/** The shortest text that documents, people and counterparties are looked for by. */
export const minSearch = 2;

/**
 * A page of the register of deals.
 */
export interface DealsRequest {
    /** The state of the deals; none means every state. */
    readonly state?: DealRoomState | undefined;
    /** Only the deals the person is in. */
    readonly isMine?: boolean | undefined;
    /** A part of the name. */
    readonly search?: string | undefined;
    /** The page, from 1. */
    readonly page: number;
    /** How many rows it has. */
    readonly pageSize: number;
    /** The sort key; the latest activity first without one. */
    readonly sortBy?: string | undefined;
    /** Whether the greatest comes first. */
    readonly descending?: boolean | undefined;
}

/**
 * The keys of the queries of the deals.
 */
export const dealKeys = {
    all: dealRoomsKey,
    list: (request: DealsRequest) => [...dealRoomsKey, "list", request] as const,
    details: (id: string) => [...dealRoomsKey, "details", id] as const,
    members: (id: string) => [...dealRoomsKey, "members", id] as const,
    documents: (id: string) => [...dealRoomsKey, "documents", id] as const,
    candidates: (id: string, search: string) => [...dealRoomsKey, "candidates", id, search] as const,
    people: (id: string, term: string, role: DealRoomRole) => [...dealRoomsKey, "people", id, term, role] as const,
    units: [...dealRoomsKey, "units"] as const,
    offers: (id: string) => [...dealRoomsKey, "offers", id] as const,
    timeline: (id: string, page: number) => [...dealRoomsKey, "timeline", id, page] as const,
};

/**
 * A page of the deals of the organization.
 * @param request The filters and the page.
 * @returns The query.
 */
export function dealsQuery(request: DealsRequest) {
    return queryOptions({
        queryKey: dealKeys.list(request),
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/deal-rooms", {
                    signal,
                    params: {
                        query: {
                            State: request.state,
                            IsMine: request.isMine,
                            Search: request.search,
                            Page: request.page,
                            PageSize: request.pageSize,
                            SortBy: request.sortBy,
                            Descending: request.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * A deal. One that does not exist, or that the person is not in, is the page's own state, not a toast.
 * @param id The deal.
 * @returns The query.
 */
export function dealQuery(id: string) {
    return queryOptions({
        queryKey: dealKeys.details(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/{id}", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The people of a deal.
 * @param id The deal.
 * @returns The query.
 */
export function dealMembersQuery(id: string) {
    return queryOptions({
        queryKey: dealKeys.members(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/{id}/members", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The documents of a deal the person sees.
 * @param id The deal.
 * @returns The query.
 */
export function dealDocumentsQuery(id: string) {
    return queryOptions({
        queryKey: dealKeys.documents(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/{id}/documents", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * The documents the person may put into a deal, by a part of the title or the number.
 * @param id The deal.
 * @param search The text (at least two characters).
 * @returns The query.
 */
export function dealCandidatesQuery(id: string, search: string) {
    return queryOptions({
        queryKey: dealKeys.candidates(id, search),
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/deal-rooms/{id}/document-candidates", { signal, params: { path: { id }, query: { search } } })),
        enabled: search.length >= minSearch,
    });
}

/**
 * The files offered in a deal that the person sees: every one for whoever leads it, their own for the others.
 * @param id The deal.
 * @returns The query.
 */
export function dealOffersQuery(id: string) {
    return queryOptions({
        queryKey: dealKeys.offers(id),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/{id}/offers", { signal, params: { path: { id } } })),
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * A page of what happened in a deal, the newest first.
 * @param id The deal.
 * @param page The page.
 * @returns The query.
 */
export function dealTimelineQuery(id: string, page: number) {
    return queryOptions({
        queryKey: dealKeys.timeline(id, page),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/{id}/timeline", { signal, params: { path: { id }, query: { page } } })),
        meta: { loadErrors: "refusal-is-content" },
        placeholderData: (previous) => previous,
        // The events of the documents come from elsewhere: a return to the tab reads them again.
        staleTime: 0,
    });
}

/**
 * Finds people a lead may let into a deal in a role and has not yet: those of the organization by a part of the name,
 * anyone else by the whole e-mail address. Only people of the organization who keep deals are offered as leads.
 * @param id The deal.
 * @param term The text (at least two characters).
 * @param role The role they would have.
 * @returns The query.
 */
export function dealPeopleQuery(id: string, term: string, role: DealRoomRole) {
    return queryOptions({
        queryKey: dealKeys.people(id, term, role),
        queryFn: ({ signal }) =>
            unwrap(api.GET("/api/v1/deal-rooms/{id}/member-candidates", { signal, params: { path: { id }, query: { term, role } } })),
        enabled: term.length >= minSearch,
        staleTime: 60_000,
    });
}

/**
 * Finds active counterparties of the directory to name in a deal.
 * @param term A part of a name or of the code.
 * @returns The query.
 */
export function dealCounterpartiesQuery(term: string) {
    return queryOptions({
        queryKey: ["counterparties", "options", term],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/counterparties/options", { signal, params: { query: { search: term } } })),
        enabled: term.length >= minSearch,
        staleTime: 60_000,
    });
}

/**
 * The units the person may open a deal in: those whose deals they keep.
 */
export const dealUnitsQuery = queryOptions({
    queryKey: dealKeys.units,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/units", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * The units the person may create documents in, for the document made of an offered file.
 */
export const authorUnitsQuery = queryOptions({
    queryKey: ["documents", "author-units"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/documents/author-units", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * The types of documents, for the document made of an offered file.
 */
export const dealDocumentTypesQuery = queryOptions({
    queryKey: ["document-types", "options"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/document-types", { signal })),
    staleTime: 60_000,
});

/**
 * Orders the timeline of a deal as a file: the background service makes it.
 * @param roomId The deal.
 * @param format The format.
 * @returns The job.
 */
export function orderDealTimeline(roomId: string, format: ReportFormat): Promise<JobDto> {
    return unwrap(api.POST("/api/v1/deal-room-exports", { headers: orders, body: { roomId, format } }));
}

/**
 * The changes of the deals.
 */
export const dealsApi = {
    create: (body: CreateDealRoomRequestDto) => unwrap(api.POST("/api/v1/deal-rooms", { body })),
    update: (id: string, body: UpdateDealRoomRequestDto) => unwrap(api.PUT("/api/v1/deal-rooms/{id}", { params: { path: { id } }, body })),
    setState: (id: string, state: DealRoomState, revision: string | null) =>
        unwrap(api.PUT("/api/v1/deal-rooms/{id}/state", { params: { path: { id } }, body: { state, revision } })),
    addMembers: (id: string, userIds: string[], role: DealRoomRole) =>
        unwrap(api.POST("/api/v1/deal-rooms/{id}/members", { params: { path: { id } }, body: { userIds, role } })),
    setRole: (id: string, userId: string, role: DealRoomRole) =>
        unwrap(api.PUT("/api/v1/deal-rooms/{id}/members/{userId}", { params: { path: { id, userId } }, body: { role } })),
    removeMember: (id: string, userId: string) =>
        unwrap(api.DELETE("/api/v1/deal-rooms/{id}/members/{userId}", { params: { path: { id, userId } } })),
    addDocument: (id: string, documentId: string, showsDraft: boolean) =>
        unwrap(api.POST("/api/v1/deal-rooms/{id}/documents", { params: { path: { id } }, body: { documentId, showsDraft } })),
    updateDocument: (id: string, documentId: string, body: UpdateDealRoomDocumentRequestDto) =>
        unwrap(api.PUT("/api/v1/deal-rooms/{id}/documents/{documentId}", { params: { path: { id, documentId } }, body })),
    removeDocument: (id: string, documentId: string) =>
        unwrap(api.DELETE("/api/v1/deal-rooms/{id}/documents/{documentId}", { params: { path: { id, documentId } } })),
    offer: (id: string, file: File) =>
        unwrap(
            api.POST("/api/v1/deal-rooms/{id}/offers", {
                params: { path: { id } },
                body: { file },
                bodySerializer: toFormData,
            }),
        ),
    accept: (id: string, offerId: string, body: AcceptDealRoomOfferRequestDto) =>
        unwrap(api.POST("/api/v1/deal-rooms/{id}/offers/{offerId}/acceptance", { params: { path: { id, offerId } }, body })),
    decline: (id: string, offerId: string, reason: string) =>
        unwrap(api.POST("/api/v1/deal-rooms/{id}/offers/{offerId}/refusal", { params: { path: { id, offerId } }, body: { reason } })),
};

/**
 * Reads the deals again after a change, with the documents, whose card names their deals, and the names and people of the
 * chats, which follow the deals. The messages stay: they come live.
 * @param queryClient The query client.
 */
export async function refreshDeals(queryClient: QueryClient): Promise<void> {
    await Promise.all([
        queryClient.invalidateQueries({ queryKey: dealKeys.all }),
        queryClient.invalidateQueries({ queryKey: ["documents"] }),
        queryClient.invalidateQueries({ queryKey: ["chats", "list"] }),
        queryClient.invalidateQueries({ queryKey: ["chats", "details"] }),
    ]);
}
