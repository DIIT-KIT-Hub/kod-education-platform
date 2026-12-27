import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ClipboardList, Eye } from "lucide-react";
import type { ResolutionListItemDto, ResolutionListScope, ResolutionListState } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { resolutionListQuery, type ResolutionFilters } from "@/features/documents/api/resolutionsApi";
import { ResolutionExport } from "@/features/documents/components/ResolutionExport";
import { ResolutionSignatureBadge } from "@/features/documents/components/ResolutionSignatureBadge";
import { ResolutionStateBadge } from "@/features/documents/components/ResolutionStateBadge";
import { WorkingDaysText } from "@/features/documents/components/WorkingDaysText";

/** The lists: their tabs and what an empty one says. */
const scopes: Record<ResolutionListScope, { readonly tab: MessageDescriptor; readonly empty: MessageDescriptor }> = {
    Assigned: { tab: msg`Мої доручення`, empty: msg`Тут будуть доручення, які дадуть Вам.` },
    Issued: { tab: msg`Видані мною`, empty: msg`Тут будуть доручення, які дасте Ви. Дати доручення можна на сторінці документа.` },
    Controlled: { tab: msg`На контролі`, empty: msg`Тут будуть доручення, які взято на контроль.` },
};

/** The states of the filter in their order. */
const states: Record<ResolutionListState, MessageDescriptor> = {
    ToDo: msg({ message: "Чекають на звіт", context: "resolution-list" }),
    Reported: msg({ message: "Звіт на розгляді", context: "resolution-list" }),
    Overdue: msg({ message: "Прострочені", context: "resolution-list" }),
    Soon: msg({ message: "Строк невдовзі", context: "resolution-list" }),
    Done: msg({ message: "Виконані", context: "resolution-list" }),
    Draft: msg({ message: "Чекають на підпис", context: "resolution-list" }),
};

/**
 * Reads one of the known values from the view state.
 * @param value The value.
 * @param known The names by value.
 * @returns The value, or undefined.
 */
function oneOf<T extends string>(value: string | null, known: Record<T, unknown>): T | undefined {
    return (Object.keys(known) as T[]).find((item) => item === value);
}

/**
 * The resolutions given to the user, those they gave and, for whoever controls the execution, those under control.
 * @returns The page.
 */
export function ResolutionsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params, setParams] = useViewParams();
    const controls = hasPermission(user, Permissions.documentsControl) || hasPermission(user, Permissions.documentsManage);
    const asked = oneOf(params.get("scope"), scopes) ?? "Assigned";
    const scope = asked === "Controlled" && !controls ? "Assigned" : asked;
    const filters: ResolutionFilters = {
        scope,
        state: oneOf(params.get("state"), states),
        search: params.get("search") ?? undefined,
    };
    const result = useQuery(resolutionListQuery(filters, readGridView(params)));
    const filtered = Boolean(filters.state ?? filters.search);

    /**
     * Changes a filter and returns to the first page.
     * @param key The parameter.
     * @param value The value ("" removes it).
     */
    function filter(key: string, value: string): void {
        const next = new URLSearchParams(params);
        next.delete("page");
        if (value) {
            next.set(key, value);
        } else {
            next.delete(key);
        }

        setParams(next, { replace: true });
    }

    /**
     * Clears the search and the state; the tab, the order and the page size stay.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        ["search", "state", "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const columns: GridColumn<ResolutionListItemDto>[] = [
        {
            key: "text",
            title: t`Доручення`,
            sortKey: "text",
            primary: true,
            render: (item) => {
                const { registrationNumber, documentTitle } = item;
                return (
                    <GridPrimary
                        to={`/documents/${item.documentId}#resolution-${item.id}`}
                        secondary={t`№ ${registrationNumber} · ${documentTitle}`}
                    >
                        {item.text}
                    </GridPrimary>
                );
            },
        },
        {
            key: "state",
            title: t`Статус`,
            sortKey: "state",
            width: 36,
            render: (item) => (
                <span className={layout.row}>
                    <ResolutionStateBadge state={item.state} hasReports={item.hasReports} />
                    <ResolutionSignatureBadge isSigned={item.isSigned} isChanged={item.isChangedAfterSigning} />
                    {item.isLate && <Badge tone="warning">{t`Із запізненням`}</Badge>}
                    {item.isControlled && scope !== "Controlled" && (
                        <Badge tone="outline" icon={Eye}>
                            {t`На контролі`}
                        </Badge>
                    )}
                </span>
            ),
        },
        {
            key: "due",
            title: t`Строк`,
            sortKey: "due",
            width: 28,
            render: (item) => {
                if (item.state === "Active" && item.executedOn === null && item.dueAt) {
                    return (
                        <span className={layout.row}>
                            <DeadlineBadge dueAt={item.dueAt} />
                            <span className={[layout.textSm, layout.muted, layout.truncate].join(" ")}>
                                <WorkingDaysText days={item.workingDays} late={item.isOverdue} />
                            </span>
                        </span>
                    );
                }

                return item.dueOn ? formatDay(item.dueOn) : t`Без строку`;
            },
        },
    ];
    if (scope !== "Issued") {
        columns.push({
            key: "author",
            title: t`Автор`,
            sortKey: "author",
            render: (item) => <PersonName name={item.author.fullName} photoId={item.author.photoId} />,
        });
    }

    columns.push({
        key: "responsible",
        title: t`Відповідальна людина`,
        sortKey: "responsible",
        render: (item) => <PersonName name={item.responsible.fullName} photoId={item.responsible.photoId} />,
    });

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Доручення`}
                subtitle={t`Що доручили Вам і що доручили Ви за документами.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Доручення` }]}
            />
            <Tabs label={t`Списки доручень`}>
                {(Object.keys(scopes) as ResolutionListScope[])
                    .filter((item) => item !== "Controlled" || controls)
                    .map((item) => (
                        <Tab key={item} to={`?scope=${item}`} active={item === scope}>
                            {t(scopes[item].tab)}
                        </Tab>
                    ))}
            </Tabs>
            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={filters.search ?? ""}
                        placeholder={t`Текст, назва або номер`}
                        onSearch={(value) => filter("search", value)}
                    />
                }
                quick={
                    <Select
                        compact
                        aria-label={t`Статус доручення`}
                        value={filters.state ?? ""}
                        onChange={(value) => filter("state", value)}
                        options={[
                            { value: "", label: t`Усі статуси` },
                            ...(Object.keys(states) as ResolutionListState[]).map((state) => ({ value: state, label: t(states[state]) })),
                        ]}
                    />
                }
                actions={<ResolutionExport filters={filters} />}
                filtered={filtered}
                found={result.data?.totalCount}
                onReset={reset}
            />
            {result.isPending && <SkeletonTable rows={8} columns={4} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t(scopes[scope].tab)}
                    emptyIcon={ClipboardList}
                    emptyTitle={filtered ? t`Доручень не знайдено` : t`Доручень ще немає`}
                    emptyText={filtered ? t`Змініть пошук або статус.` : t(scopes[scope].empty)}
                    emptyAction={filtered && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
