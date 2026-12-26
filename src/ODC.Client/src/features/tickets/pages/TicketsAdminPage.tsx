import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { LifeBuoy } from "lucide-react";
import { Link } from "react-router";
import type { TicketListItemDto, TicketStatus } from "@/shared/api/schema";
import { ticketCategoryNames, ticketPriorityNames, ticketStatusNames } from "@/shared/i18n/display";
import { formatAgo, formatDateTime } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { allTicketsQuery } from "@/features/tickets/api/ticketsApi";
import { TicketStatusBadge } from "@/features/tickets/components/TicketStatusBadge";
import styles from "@/features/tickets/components/tickets.module.css";
import { useTicketFilters } from "@/features/tickets/hooks/useTicketFilters";

/** The states of a request nobody has to do anything about: they are not among the open ones. */
const endedStates: readonly TicketStatus[] = ["Resolved", "Closed"];

/** The lists of the page. */
type TicketsView = "open" | "assigned" | "all";

/**
 * The requests of all users for the people who handle them: the open ones (the work to do, so the page starts with them),
 * those assigned to me or all; by state and category; the ones waiting for an answer are marked.
 * @returns The page.
 */
export function TicketsAdminPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const { filters, scope, setFilter, reset } = useTicketFilters();
    const [params] = useViewParams();
    const view: TicketsView = scope === "assigned" || scope === "all" ? scope : "open";
    const status = view === "open" && filters.status && endedStates.includes(filters.status) ? undefined : filters.status;
    const tickets = useQuery(allTicketsQuery({ ...filters, status, openOnly: view === "open", assignedToMe: view === "assigned" }));
    const filtered = Boolean(filters.search) || status !== undefined || filters.category !== undefined;

    /**
     * The address of a list of the page. The status is left behind: not every list has it.
     * @param next The list.
     * @returns The address with the view.
     */
    function addressOf(next: TicketsView): string {
        const kept = new URLSearchParams(params);
        for (const name of ["scope", "status", "page"]) {
            kept.delete(name);
        }

        if (next !== "open") {
            kept.set("scope", next);
        }

        return kept.size > 0 ? `/admin/requests?${kept.toString()}` : "/admin/requests";
    }

    const columns: GridColumn<TicketListItemDto>[] = [
        {
            key: "subject",
            title: t`Звернення`,
            sortKey: "number",
            primary: true,
            render: (ticket) => (
                <Link className={styles.subjectLink} to={`/requests/${ticket.id}`}>
                    <span className={styles.number}>
                        № {ticket.number}
                        {ticket.awaitingAnswer && (ticket.status === "New" || ticket.status === "InProgress") && (
                            <span className={styles.awaiting} title={t`Остання відповідь — від автора`}>
                                {t`Очікує відповіді`}
                            </span>
                        )}
                    </span>
                    <span className={layout.strong}>{ticket.subject}</span>
                    <span className={[layout.textXs, layout.muted].join(" ")}>{t(ticketCategoryNames[ticket.category])}</span>
                </Link>
            ),
        },
        {
            key: "author",
            title: t`Автор`,
            render: (ticket) => <PersonName name={ticket.author.fullName} photoId={ticket.author.photoId} />,
        },
        {
            key: "priority",
            title: t`Пріоритет`,
            sortKey: "priority",
            render: (ticket) => (
                <span className={styles.priority} data-priority={ticket.priority}>
                    {t(ticketPriorityNames[ticket.priority])}
                </span>
            ),
        },
        { key: "status", title: t`Статус`, sortKey: "status", render: (ticket) => <TicketStatusBadge status={ticket.status} /> },
        {
            key: "assignee",
            title: t`Виконавець`,
            render: (ticket) => (ticket.assignee ? <PersonName name={ticket.assignee.fullName} photoId={ticket.assignee.photoId} /> : "—"),
        },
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
                title={t`Звернення до підтримки`}
                subtitle={t`Помилки, пропозиції та запитання користувачів: відповідайте, призначайте виконавців і змінюйте статус.`}
                breadcrumbs={[...hub, { text: t`Звернення до підтримки` }]}
                width="wide"
            />

            <Tabs label={t`Які звернення показати`}>
                <Tab to={addressOf("open")} active={view === "open"}>
                    {t`Відкриті`}
                </Tab>
                <Tab to={addressOf("assigned")} active={view === "assigned"}>
                    {t`Призначені мені`}
                </Tab>
                <Tab to={addressOf("all")} active={view === "all"}>
                    {t`Усі`}
                </Tab>
            </Tabs>

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={filters.search ?? ""}
                        placeholder={t`Номер, тема або автор`}
                        onSearch={(value) => setFilter("search", value)}
                    />
                }
                quick={
                    <>
                        <Select
                            compact
                            aria-label={t`Статус`}
                            value={status ?? ""}
                            onChange={(value) => setFilter("status", value)}
                            options={[
                                { value: "", label: t`Усі статуси` },
                                ...Object.entries(ticketStatusNames)
                                    .filter(([value]) => view !== "open" || !endedStates.includes(value as TicketStatus))
                                    .map(([value, name]) => ({ value, label: t(name) })),
                            ]}
                        />
                        <Select
                            compact
                            aria-label={t`Категорія`}
                            value={filters.category ?? ""}
                            onChange={(value) => setFilter("category", value)}
                            options={[
                                { value: "", label: t`Усі категорії` },
                                ...Object.entries(ticketCategoryNames).map(([value, name]) => ({ value, label: t(name) })),
                            ]}
                        />
                    </>
                }
                filtered={filtered}
                found={tickets.data?.totalCount}
                onReset={reset}
            />

            {tickets.isPending && <SkeletonTable rows={8} columns={4} />}
            {tickets.data && (
                <DataGrid
                    columns={columns}
                    result={tickets.data}
                    rowKey={(ticket) => ticket.id}
                    caption={t`Звернення користувачів`}
                    emptyIcon={LifeBuoy}
                    emptyTitle={t`Звернень не знайдено`}
                    emptyAction={
                        filtered && (
                            <>
                                {view !== "all" && filters.search && (
                                    <ButtonLink to={addressOf("all")} variant="secondary">
                                        {t`Шукати в усіх`}
                                    </ButtonLink>
                                )}
                                <ResetFilters onReset={reset} />
                            </>
                        )
                    }
                />
            )}
        </>
    );
}
