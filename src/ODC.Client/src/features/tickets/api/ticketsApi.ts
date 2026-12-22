import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type { TicketCategory, TicketDetailsDto, TicketPriority, TicketStatus } from "@/shared/api/schema";

/**
 * The search, filters, sorting and paging of a request list (from the address).
 */
export interface TicketFilters {
    readonly search?: string | undefined;
    readonly page: number;
    readonly pageSize: number;
    readonly sortBy?: string | undefined;
    readonly descending: boolean;
    readonly status?: TicketStatus | undefined;
    readonly category?: TicketCategory | undefined;
    readonly openOnly: boolean;
    readonly assignedToMe: boolean;
}

/**
 * A new request.
 */
export interface NewTicket {
    readonly category: TicketCategory;
    readonly priority: TicketPriority;
    readonly subject: string;
    readonly description: string;
    readonly files: readonly File[];
}

/**
 * The keys of the request queries (a notification about a request refreshes all of them).
 */
export const ticketKeys = {
    all: ["tickets"] as const,
    mine: (filters: TicketFilters) => ["tickets", "mine", filters] as const,
    list: (filters: TicketFilters) => ["tickets", "all", filters] as const,
    details: (id: string) => ["tickets", "details", id] as const,
    handlers: ["tickets", "handlers"] as const,
};

/**
 * The query parameters of a request list in the API's spelling.
 * @param filters The filters.
 * @returns The parameters.
 */
function listQuery(filters: TicketFilters) {
    return {
        Search: filters.search,
        Page: filters.page,
        PageSize: filters.pageSize,
        SortBy: filters.sortBy,
        Descending: filters.descending,
        Status: filters.status,
        Category: filters.category,
        OpenOnly: filters.openOnly,
        AssignedToMe: filters.assignedToMe,
    };
}

/**
 * A page of the current user's requests.
 * @param filters The filters.
 * @returns The query.
 */
export function myTicketsQuery(filters: TicketFilters) {
    return queryOptions({
        queryKey: ticketKeys.mine(filters),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/tickets/mine", { signal, params: { query: listQuery(filters) } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * A page of the requests of all users (handlers).
 * @param filters The filters.
 * @returns The query.
 */
export function allTicketsQuery(filters: TicketFilters) {
    return queryOptions({
        queryKey: ticketKeys.list(filters),
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/tickets", { signal, params: { query: listQuery(filters) } })),
        placeholderData: (previous) => previous,
    });
}

/**
 * Loads a request and the earlier parts of its history the reader opened: the server answers with its newest entries.
 * @param id The request.
 * @param earlier The number of the earlier parts.
 * @param signal Cancels the calls.
 * @returns The request; its description stands apart only while entries are missing between it and the messages.
 */
async function loadTicket(id: string, earlier: number, signal: AbortSignal): Promise<TicketDetailsDto> {
    let ticket = await unwrap(api.GET("/api/v1/tickets/{id}", { signal, params: { path: { id } } }));
    for (let left = earlier; left > 0 && ticket.hasEarlier && ticket.messages[0]; left--) {
        const part = await unwrap(
            api.GET("/api/v1/tickets/{id}/messages", { signal, params: { path: { id }, query: { before: ticket.messages[0].id } } }),
        );
        ticket = {
            ...ticket,
            messages: [...part.messages, ...ticket.messages],
            hasEarlier: part.hasEarlier,
            description: part.hasEarlier ? ticket.description : null,
        };
    }

    return ticket;
}

/**
 * A request with its history.
 * @param id The request.
 * @param earlier How many earlier parts of a long history are shown.
 * @returns The query.
 */
export function ticketQuery(id: string, earlier = 0) {
    return queryOptions({
        queryKey: [...ticketKeys.details(id), earlier],
        queryFn: ({ signal }) => loadTicket(id, earlier, signal),
        placeholderData: (previous) => (previous?.id === id ? previous : undefined),
    });
}

/**
 * The people who handle requests.
 */
export const handlersQuery = queryOptions({
    queryKey: ticketKeys.handlers,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/tickets/handlers", { signal })),
    staleTime: 5 * 60_000,
});

/**
 * The changes of requests.
 */
export const ticketApi = {
    /**
     * Submits a request with its files.
     * @param ticket The request.
     * @returns The new request.
     */
    submit: (ticket: NewTicket) =>
        unwrap(
            api.POST("/api/v1/tickets", {
                body: {
                    category: ticket.category,
                    priority: ticket.priority,
                    subject: ticket.subject,
                    description: ticket.description,
                    files: [...ticket.files],
                },
                bodySerializer: toFormData,
            }),
        ),

    /**
     * Writes a message in a request.
     * @param id The request.
     * @param body The text.
     * @param files The attached files.
     * @returns Resolves when saved.
     */
    comment: (id: string, body: string, files: readonly File[]) =>
        unwrap(
            api.POST("/api/v1/tickets/{id}/messages", {
                params: { path: { id } },
                body: { body, files: [...files] },
                bodySerializer: toFormData,
            }),
        ),

    /**
     * Changes the state of a request.
     * @param id The request.
     * @param status The new state.
     * @returns Resolves when saved.
     */
    changeStatus: (id: string, status: TicketStatus) =>
        unwrap(api.PUT("/api/v1/tickets/{id}/status", { params: { path: { id } }, body: { status } })),

    /**
     * Assigns a request to a handler or releases it.
     * @param id The request.
     * @param assigneeId The handler, or `null`.
     * @returns Resolves when saved.
     */
    assign: (id: string, assigneeId: string | null) =>
        unwrap(api.PUT("/api/v1/tickets/{id}/assignee", { params: { path: { id } }, body: { assigneeId } })),

    /**
     * Changes the category and the priority of a request.
     * @param id The request.
     * @param category What it is about.
     * @param priority How urgent it is.
     * @returns Resolves when saved.
     */
    classify: (id: string, category: TicketCategory, priority: TicketPriority) =>
        unwrap(api.PUT("/api/v1/tickets/{id}/classification", { params: { path: { id } }, body: { category, priority } })),
};
