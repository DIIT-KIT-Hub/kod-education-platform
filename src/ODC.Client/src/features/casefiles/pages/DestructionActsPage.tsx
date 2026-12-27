import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileCheck, Flame, Inbox } from "lucide-react";
import type { DestructionActListItemDto } from "@/shared/api/schema";
import { destructionActStateNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { destructionActsQuery } from "@/features/casefiles/api/destructionActsApi";
import { CaseSections } from "@/features/casefiles/components/CaseSections";
import { destructionActStateTones } from "@/features/casefiles/lib/caseFiles";

/**
 * The acts of destruction, and those that wait for the person's approval.
 * @returns The page.
 */
export function DestructionActsPage() {
    const { t } = useLingui();
    const canPrepare = hasPermission(useCurrentUser(), Permissions.documentsCaseFiles);
    const [params, setParams] = useViewParams();
    const mine = params.get("mine") === "true";
    const result = useQuery(destructionActsQuery(mine, readGridView(params)));

    /**
     * Shows the acts that wait for the person, or all of them again, from the first page.
     */
    function toggleMine(): void {
        const next = new URLSearchParams(params);
        next.delete("page");
        if (mine) {
            next.delete("mine");
        } else {
            next.set("mine", "true");
        }

        setParams(next, { replace: true });
    }

    const columns: GridColumn<DestructionActListItemDto>[] = [
        {
            key: "name",
            title: t`Акт`,
            sortKey: "name",
            primary: true,
            render: (item) => {
                const { name } = item;
                return (
                    <GridPrimary to={`/case-files/acts/${item.id}`} secondary={item.preparedByName}>
                        {t`Акт ${name}`}
                    </GridPrimary>
                );
            },
        },
        { key: "prepared", title: t`Складено`, sortKey: "prepared", render: (item) => formatDay(item.preparedAt) },
        { key: "cases", title: t`Справ`, sortKey: "cases", end: true, render: (item) => item.caseCount },
        { key: "documents", title: t`Документів`, sortKey: "documents", end: true, render: (item) => item.documentCount },
        {
            key: "approvals",
            title: t`Погоджень`,
            sortKey: "approvals",
            render: (item) => `${Number(item.isApprovedByExpert) + Number(item.isApprovedByHead)} / 2`,
        },
        {
            key: "state",
            title: t`Статус`,
            sortKey: "state",
            render: (item) => <Badge tone={destructionActStateTones[item.state]}>{t(destructionActStateNames[item.state])}</Badge>,
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Акти про знищення`}
                subtitle={t`Документи знищують лише за актом, який склала одна людина, а погодили дві інші.`}
                breadcrumbs={[{ text: t`Справи`, to: "/case-files" }, { text: t`Акти про знищення` }]}
                actions={
                    canPrepare && (
                        <ButtonLink to="/case-files/acts/new" icon={Flame}>
                            {t`Скласти акт про знищення`}
                        </ButtonLink>
                    )
                }
            />
            <CaseSections current="acts" />
            <FilterBar
                quick={
                    <Button variant="secondary" size="sm" icon={Inbox} pressed={mine} onClick={toggleMine}>
                        {t`Очікують на мене`}
                    </Button>
                }
                filtered={mine}
                onReset={toggleMine}
                found={result.data?.totalCount}
            />
            {result.isPending && <SkeletonTable rows={5} columns={4} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t`Акти про знищення`}
                    emptyIcon={FileCheck}
                    emptyTitle={mine ? t`Немає актів, які очікують на Ваше погодження` : t`Актів ще немає`}
                    emptyText={
                        mine
                            ? t`Тут з'являться акти, які Ви можете погодити як експерт або керівник.`
                            : t`Акт складають, коли строк зберігання закритих справ минув.`
                    }
                    emptyAction={mine && <ResetFilters onReset={toggleMine} />}
                />
            )}
        </>
    );
}
