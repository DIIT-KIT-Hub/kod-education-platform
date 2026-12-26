import type { TicketCategory, TicketStatus } from "@/shared/api/schema";
import { ticketCategoryNames, ticketStatusNames } from "@/shared/i18n/display";
import type { TicketFilters } from "@/features/tickets/api/ticketsApi";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";

/** The view parameters a reset keeps: which list it is, its order and its page size. */
const keptParams: ReadonlySet<string> = new Set(["scope", "sortBy", "descending", "pageSize"]);

/**
 * The search, filters, sorting and paging of a request list, read from the view state, and a setter for its filters.
 * @returns The filters, a filter setter that goes back to the first page and a reset of the search and the filters.
 */
export function useTicketFilters() {
    const [params, setParams] = useViewParams();
    const status = params.get("status");
    const category = params.get("category");
    const scope = params.get("scope");
    const filters: TicketFilters = {
        search: params.get("search") ?? undefined,
        page: Math.max(1, Number(params.get("page")) || 1),
        pageSize: pageSizeOf(params),
        sortBy: params.get("sortBy") ?? undefined,
        descending: params.get("descending") === "true",
        status: status && Object.hasOwn(ticketStatusNames, status) ? (status as TicketStatus) : undefined,
        category: category && Object.hasOwn(ticketCategoryNames, category) ? (category as TicketCategory) : undefined,
        openOnly: scope === "open",
        assignedToMe: scope === "assigned",
    };

    /**
     * Sets or clears a filter and returns to the first page.
     * @param name The parameter name.
     * @param value The value; empty clears it.
     */
    function setFilter(name: string, value: string | undefined): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set(name, value);
        } else {
            next.delete(name);
        }

        next.delete("page");
        setParams(next, { replace: true });
    }

    /**
     * Clears the search and every filter; the list (the tab), the order and the page size stay.
     */
    function reset(): void {
        setParams(new URLSearchParams([...params].filter(([name]) => keptParams.has(name))), { replace: true });
    }

    return { filters, scope: scope ?? "", setFilter, reset };
}
