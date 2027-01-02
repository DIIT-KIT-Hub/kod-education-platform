import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BriefcaseBusiness, Plus } from "lucide-react";
import { useState } from "react";
import type { DealRoomListItemDto } from "@/shared/api/schema";
import { dealRoomRoleNames, dealRoomStateNames } from "@/shared/i18n/display";
import { formatAgo, formatDate } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser, useOrganization } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { dealsQuery } from "@/features/deals/api/dealsApi";
import { DealDialog } from "@/features/deals/components/DealDialog";
import { DealsElsewhere } from "@/features/deals/components/DealsElsewhere";
import { dealStates, dealStateTones } from "@/features/deals/lib/deals";

/**
 * The deals of the organization the person is in, and for whoever manages deals those of their units too; under them the
 * deals in other organizations. The open ones are shown until another state is chosen.
 * @returns The page.
 */
export function DealsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const isGuest = useOrganization()?.access === "Guest";
    const canManage = !isGuest && hasPermission(user, Permissions.dealsManage);
    const [params, setParams] = useViewParams();
    const [creating, setCreating] = useState(false);
    const search = params.get("search") ?? undefined;
    const asked = params.get("state");
    const state = asked === "all" ? undefined : (dealStates.find((item) => item === asked) ?? "Open");
    const isMine = canManage && params.get("mine") === "true";
    const view = readGridView(params);
    const result = useQuery(
        dealsQuery({
            state,
            isMine: isMine || undefined,
            search,
            page: view.page,
            pageSize: view.pageSize,
            sortBy: view.sortBy ?? undefined,
            descending: view.descending,
        }),
    );
    const narrowed = search !== undefined || state !== "Open" || isMine;

    /**
     * Changes a filter and returns to the first page.
     * @param key The parameter.
     * @param value The value; an empty one takes it off.
     */
    function filter(key: string, value: string): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set(key, value);
        } else {
            next.delete(key);
        }

        next.delete("page");
        setParams(next, { replace: true });
    }

    /**
     * Takes the search and the filters off.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        ["search", "state", "mine", "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const columns: GridColumn<DealRoomListItemDto>[] = [
        {
            key: "name",
            title: t`Угода`,
            sortKey: "name",
            primary: true,
            render: (item) => (
                <GridPrimary to={`/deals/${item.id}`} secondary={item.counterparties.join(", ") || undefined}>
                    {item.name}
                </GridPrimary>
            ),
        },
        {
            key: "role",
            title: t`Ваша роль`,
            unsorted: "the role is the person's own in each deal: the server does not order by it",
            render: (item) =>
                item.myRole ? t(dealRoomRoleNames[item.myRole]) : <span className={layout.muted}>{t`Не берете участі`}</span>,
        },
        {
            key: "members",
            title: t`Учасників`,
            unsorted: "the number is counted for each deal: the server does not order by it",
            end: true,
            render: (item) => item.memberCount,
        },
        { key: "created", title: t`Створено`, sortKey: "created", render: (item) => formatDate(item.createdAt) },
        {
            key: "active",
            title: t`Остання подія`,
            unsorted: "the list comes in this very order, the latest first, until another column is chosen",
            render: (item) => formatAgo(item.activeAt),
        },
        {
            key: "state",
            title: t`Статус`,
            unsorted: "the filter above shows one state at a time",
            render: (item) => <Badge tone={dealStateTones[item.state]}>{t(dealRoomStateNames[item.state])}</Badge>,
        },
    ];

    const createButton = canManage && (
        <Button icon={Plus} onClick={() => setCreating(true)}>
            {t`Нова угода`}
        </Button>
    );
    return (
        <>
            <PageHeader
                width="wide"
                title={t`Угоди`}
                subtitle={t`Документи, обговорення й люди однієї угоди в одному місці, разом з учасниками інших організацій.`}
                actions={createButton}
            />
            <div className={layout.stackLg}>
                <div>
                    <FilterBar
                        search={
                            <SearchInput value={search ?? ""} placeholder={t`Назва угоди`} onSearch={(value) => filter("search", value)} />
                        }
                        quick={
                            <>
                                <Select
                                    fit
                                    aria-label={t`Статус угоди`}
                                    value={state ?? "all"}
                                    onChange={(value) => filter("state", value === "Open" ? "" : value)}
                                    options={[
                                        ...dealStates.map((item) => ({ value: item, label: t(dealRoomStateNames[item]) })),
                                        { value: "all", label: t({ message: "Усі статуси", context: "deal" }) },
                                    ]}
                                />
                                {canManage && (
                                    <Select
                                        fit
                                        aria-label={t`Чиї угоди`}
                                        value={isMine ? "true" : ""}
                                        onChange={(value) => filter("mine", value)}
                                        options={[
                                            { value: "", label: t`Усі доступні угоди` },
                                            { value: "true", label: t`Угоди з моєю участю` },
                                        ]}
                                    />
                                )}
                            </>
                        }
                        filtered={narrowed}
                        onReset={reset}
                        found={result.data?.totalCount}
                    />
                    {result.isPending && <SkeletonTable rows={8} columns={5} />}
                    {result.data && (
                        <DataGrid
                            columns={columns}
                            result={result.data}
                            rowKey={(item) => item.id}
                            caption={t`Угоди`}
                            emptyIcon={BriefcaseBusiness}
                            emptyTitle={narrowed ? t`Угод не знайдено` : t`Відкритих угод немає`}
                            emptyText={
                                narrowed
                                    ? t`Змініть пошук або фільтри.`
                                    : canManage
                                      ? t`Створіть угоду, додайте документи й людей, зокрема з інших організацій.`
                                      : t`Коли Вас додадуть до угоди, вона з'явиться тут.`
                            }
                            emptyAction={narrowed && <ResetFilters onReset={reset} />}
                        />
                    )}
                </div>
                <DealsElsewhere />
            </div>
            {creating && <DealDialog deal={null} onClose={() => setCreating(false)} />}
        </>
    );
}
