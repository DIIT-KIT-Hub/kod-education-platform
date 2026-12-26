import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { LifeBuoy, Plus } from "lucide-react";
import { Link } from "react-router";
import type { TicketListItemDto } from "@/shared/api/schema";
import { ticketCategoryNames, ticketStatusNames } from "@/shared/i18n/display";
import { formatAgo, formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { myTicketsQuery } from "@/features/tickets/api/ticketsApi";
import { TicketStatusBadge } from "@/features/tickets/components/TicketStatusBadge";
import styles from "@/features/tickets/components/tickets.module.css";
import { useTicketFilters } from "@/features/tickets/hooks/useTicketFilters";
import { SkeletonTable } from "@/shared/ui/Skeleton";

/**
 * The requests of the current user: bugs, suggestions and questions they sent, with their states.
 * @returns The page.
 */
export function TicketsPage() {
    const { t } = useLingui();
    const { filters, setFilter, reset } = useTicketFilters();
    const tickets = useQuery(myTicketsQuery(filters));
    // Whether an empty list may be the view's doing (a page past the end too), not that there are no requests.
    const filtered = Boolean(filters.search || filters.status || filters.category);
    const narrowed = filtered || filters.page > 1;

    const columns: GridColumn<TicketListItemDto>[] = [
        {
            key: "subject",
            title: t`Звернення`,
            sortKey: "number",
            primary: true,
            render: (ticket) => (
                <Link className={styles.subjectLink} to={`/requests/${ticket.id}`}>
                    <span className={styles.number}>№ {ticket.number}</span>
                    <span className={layout.strong}>{ticket.subject}</span>
                </Link>
            ),
        },
        { key: "category", title: t`Категорія`, render: (ticket) => t(ticketCategoryNames[ticket.category]) },
        { key: "status", title: t`Статус`, sortKey: "status", render: (ticket) => <TicketStatusBadge status={ticket.status} /> },
        {
            key: "updated",
            title: t`Оновлено`,
            sortKey: "updated",
            nowrap: true,
            render: (ticket) => <span title={formatDateTime(ticket.lastActivityAt)}>{formatAgo(ticket.lastActivityAt)}</span>,
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Підтримка`}
                subtitle={t`Повідомте про помилку, запропонуйте покращення або поставте запитання — відповідь прийде сюди й у сповіщення.`}
                actions={
                    <ButtonLink to="/requests/new" icon={Plus}>
                        {t`Нове звернення`}
                    </ButtonLink>
                }
                width="wide"
            />

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={filters.search ?? ""}
                        placeholder={t`Номер або тема`}
                        onSearch={(value) => setFilter("search", value)}
                    />
                }
                quick={
                    <Select
                        compact
                        aria-label={t`Статус`}
                        value={filters.status ?? ""}
                        onChange={(value) => setFilter("status", value)}
                        options={[
                            { value: "", label: t`Усі статуси` },
                            ...Object.entries(ticketStatusNames).map(([value, name]) => ({ value, label: t(name) })),
                        ]}
                    />
                }
                filtered={filtered}
                found={tickets.data?.totalCount}
                onReset={reset}
            />

            {tickets.isPending && <SkeletonTable columns={3} />}
            {tickets.data && (
                <DataGrid
                    columns={columns}
                    result={tickets.data}
                    rowKey={(ticket) => ticket.id}
                    caption={t`Мої звернення`}
                    emptyIcon={LifeBuoy}
                    emptyTitle={narrowed ? t`Звернень не знайдено` : t`Звернень ще немає`}
                    emptyText={
                        narrowed
                            ? t`Змініть запит або статус.`
                            : t`Знайшли помилку чи маєте ідею? Створіть звернення — його побачить служба підтримки кабінету.`
                    }
                    emptyAction={narrowed && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
