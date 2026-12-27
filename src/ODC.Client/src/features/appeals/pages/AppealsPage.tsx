import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ChartNoAxesColumn, Eye, Mailbox, Plus, UserCheck } from "lucide-react";
import { useState } from "react";
import type { AppealListItemDto, AppealListView, UserLookupItemDto } from "@/shared/api/schema";
import { appealKindNames, appealStateNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DatePicker } from "@/shared/ui/DatePicker";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { Field } from "@/shared/ui/Field";
import { FilterBar, FilterGroup, FilterRange } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { appealListQuery, appealOptionsQuery, type AppealFilters } from "@/features/appeals/api/appealsApi";
import styles from "@/features/appeals/components/appeals.module.css";
import { AppealStateBadge } from "@/features/appeals/components/AppealStateBadge";
import { ApplicantLabel } from "@/features/appeals/components/ApplicantLabel";
import { ExecutorFilter } from "@/features/appeals/components/ExecutorFilter";
import { appealKinds, appealStates } from "@/features/appeals/lib/appeals";

/** The tabs of the register in their order and what an empty one says. */
const views: Record<AppealListView, { readonly tab: MessageDescriptor; readonly empty: MessageDescriptor }> = {
    InWork: {
        tab: msg({ message: "У роботі", context: "appeal-list" }),
        empty: msg`Тут будуть звернення, роботу над якими ще не завершено.`,
    },
    Overdue: {
        tab: msg({ message: "Прострочені", context: "appeal-list" }),
        empty: msg`Тут з'являться звернення, на які не відповіли вчасно.`,
    },
    Controlled: { tab: msg({ message: "На контролі", context: "appeal-list" }), empty: msg`Тут будуть звернення, які взято на контроль.` },
    All: { tab: msg({ message: "Усі", context: "appeal-list" }), empty: msg`Тут будуть усі звернення громадян, які Ви можете бачити.` },
};

/**
 * Reads one of the known values from the view state.
 * @param value The value.
 * @param known The values.
 * @returns The value, or undefined.
 */
function oneOf<T extends string>(value: string | null, known: readonly T[]): T | undefined {
    return known.find((item) => item === value);
}

/**
 * Reads a day from the view state; whatever is no day is left out, since the address may be anybody's.
 * @param value The value.
 * @returns The day, or undefined.
 */
function dayOf(value: string | null): string | undefined {
    return value && /^\d{4}-\d{2}-\d{2}$/u.test(value) && !Number.isNaN(Date.parse(value)) ? value : undefined;
}

/**
 * The register of citizens' appeals: those in work, the overdue ones, those under control and all of them.
 * @returns The page.
 */
export function AppealsPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const options = useQuery(appealOptionsQuery);
    const [chosen, setChosen] = useState<UserLookupItemDto | null>(null);
    const view = oneOf(params.get("view"), Object.keys(views) as AppealListView[]) ?? "InWork";
    const filters: AppealFilters = {
        view,
        kind: oneOf(params.get("kind"), appealKinds),
        state: oneOf(params.get("state"), appealStates),
        topicId: params.get("topic") ?? undefined,
        unitId: params.get("unit") ?? undefined,
        executorId: params.get("executor") ?? undefined,
        isMine: params.get("mine") === "true" || undefined,
        registeredFrom: dayOf(params.get("from")),
        registeredTo: dayOf(params.get("to")),
        search: params.get("search") ?? undefined,
    };
    const grid = readGridView(params);
    const result = useQuery(appealListQuery(filters, grid.page, grid.pageSize, grid));
    const filtered = Object.entries(filters).some(([key, value]) => key !== "view" && value !== undefined);
    const topics = options.data?.topics ?? [];
    const units = options.data?.units ?? [];
    // Whoever only carries appeals out is shown nobody else's, so there is nothing to choose "only mine" from.
    const readsOthers = options.data?.canReport === true;
    const findsPeople = options.data?.canManage === true;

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
     * Takes the search and every filter off; the tab and the page size stay.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        ["search", "kind", "state", "mine", "topic", "unit", "executor", "from", "to", "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const topicName = topics.find((topic) => topic.id === filters.topicId)?.name ?? "…";
    const unitName = units.find((unit) => unit.id === filters.unitId)?.name ?? "…";
    // The address keeps only who the executor is: the name comes from the choice, else from one of their appeals in the list.
    const listed = result.data?.items.find((item) => item.executor?.id === filters.executorId)?.executor;
    const named = chosen?.id === filters.executorId ? chosen : listed && { ...listed, email: "", position: null };
    const executor = (filters.executorId !== undefined && named) || null;
    const executorName = executor?.fullName ?? "…";
    const firstDay = formatDay(filters.registeredFrom);
    const lastDay = formatDay(filters.registeredTo);
    const applied = [
        filters.topicId !== undefined && { key: "topic", label: t({ message: `Тема: ${topicName}`, context: "appeal" }) },
        filters.registeredFrom !== undefined && { key: "from", label: t`Зареєстровано від: ${firstDay}` },
        filters.registeredTo !== undefined && { key: "to", label: t`Зареєстровано до: ${lastDay}` },
        filters.unitId !== undefined && { key: "unit", label: t`Відповідальний підрозділ: ${unitName}` },
        filters.executorId !== undefined && { key: "executor", label: t`Виконавець: ${executorName}` },
    ]
        .filter((chip) => typeof chip === "object")
        .map((chip) => ({ ...chip, onRemove: () => filter(chip.key, "") }));

    const columns: GridColumn<AppealListItemDto>[] = [
        {
            key: "subject",
            title: t({ message: "Звернення", context: "appeal" }),
            primary: true,
            sortKey: "subject",
            render: (item) => (
                <GridPrimary
                    to={`/appeals/${item.id}`}
                    secondary={[item.index, formatDay(item.registeredOn), t(appealKindNames[item.kind])].join(" · ")}
                >
                    {item.subject}
                </GridPrimary>
            ),
        },
        {
            key: "applicant",
            title: t`Заявник`,
            sortKey: "applicant",
            render: (item) => (
                <ApplicantLabel
                    name={item.applicantName}
                    isAnonymous={item.isAnonymous}
                    isErased={item.isErased}
                    isHidden={item.isApplicantHidden}
                />
            ),
        },
        {
            key: "state",
            title: t`Статус`,
            sortKey: "state",
            render: (item) => (
                <>
                    <AppealStateBadge state={item.state} />{" "}
                    {item.isControlled && view !== "Controlled" && (
                        <Badge tone="outline" icon={Eye} className={styles.controlled}>
                            {t`На контролі`}
                        </Badge>
                    )}
                </>
            ),
        },
        {
            key: "due",
            title: t`Строк`,
            sortKey: "due",
            render: (item) => (item.isOpen ? <DeadlineBadge dueAt={item.dueAt} /> : formatDay(item.dueOn)),
        },
        {
            key: "executor",
            title: t`Виконавець`,
            sortKey: "executor",
            render: (item) =>
                item.executor ? (
                    <PersonName name={item.executor.fullName} photoId={item.executor.photoId} meta={item.responsibleUnit.name} />
                ) : (
                    item.responsibleUnit.name
                ),
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Звернення громадян`}
                subtitle={t`Пропозиції, заяви, скарги та запити на інформацію зі строками розгляду.`}
                actions={
                    <>
                        {options.data?.canReport && (
                            <ButtonLink to="/appeals/report" variant="secondary" icon={ChartNoAxesColumn}>
                                {t`Звіт`}
                            </ButtonLink>
                        )}
                        {options.data?.canManage && (
                            <ButtonLink to="/appeals/new" icon={Plus}>
                                {t`Зареєструвати звернення`}
                            </ButtonLink>
                        )}
                    </>
                }
            />
            <Tabs label={t`Списки звернень громадян`}>
                {(Object.keys(views) as AppealListView[]).map((item) => (
                    <Tab key={item} to={`?view=${item}`} active={item === view}>
                        {t(views[item].tab)}
                    </Tab>
                ))}
            </Tabs>
            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={filters.search ?? ""}
                        placeholder={t`Індекс, зміст, заявник`}
                        onSearch={(value) => filter("search", value)}
                    />
                }
                quick={
                    <>
                        <Select
                            compact
                            aria-label={t`Вид звернення`}
                            value={filters.kind ?? ""}
                            onChange={(value) => filter("kind", value)}
                            options={[
                                { value: "", label: t`Усі види` },
                                ...appealKinds.map((kind) => ({ value: kind, label: t(appealKindNames[kind]) })),
                            ]}
                        />
                        <Select
                            compact
                            aria-label={t`Статус звернення`}
                            value={filters.state ?? ""}
                            onChange={(value) => filter("state", value)}
                            options={[
                                { value: "", label: t`Усі статуси` },
                                ...appealStates.map((state) => ({ value: state, label: t(appealStateNames[state]) })),
                            ]}
                        />
                        {readsOthers && (
                            <Button
                                variant="secondary"
                                size="sm"
                                icon={UserCheck}
                                pressed={filters.isMine === true}
                                onClick={() => filter("mine", filters.isMine ? "" : "true")}
                            >
                                {t`Лише мої`}
                            </Button>
                        )}
                    </>
                }
                applied={applied}
                filtered={filtered}
                onReset={reset}
                found={result.data?.totalCount}
            >
                {topics.length > 0 && (
                    <FilterGroup title={t({ message: "Звернення", context: "appeal" })}>
                        <Field label={t({ message: "Тема", context: "appeal" })}>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    value={filters.topicId ?? ""}
                                    onChange={(value) => filter("topic", value)}
                                    options={[
                                        { value: "", label: t`Усі теми` },
                                        ...topics.map((topic) => ({ value: topic.id, label: topic.name })),
                                    ]}
                                />
                            )}
                        </Field>
                    </FilterGroup>
                )}
                <FilterGroup title={t`Дати`}>
                    <FilterRange label={t`Зареєстровано`}>
                        <DatePicker
                            aria-label={t`Зареєстровано від`}
                            value={filters.registeredFrom ?? ""}
                            max={filters.registeredTo}
                            onChange={(value) => filter("from", value)}
                        />
                        <DatePicker
                            aria-label={t`Зареєстровано до`}
                            value={filters.registeredTo ?? ""}
                            min={filters.registeredFrom}
                            onChange={(value) => filter("to", value)}
                        />
                    </FilterRange>
                </FilterGroup>
                {(units.length > 1 || findsPeople) && (
                    <FilterGroup title={t`Люди й підрозділи`}>
                        {units.length > 1 && (
                            <Field label={t`Відповідальний підрозділ`}>
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        value={filters.unitId ?? ""}
                                        onChange={(value) => filter("unit", value)}
                                        options={[
                                            { value: "", label: t`Усі підрозділи` },
                                            ...units.map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                                        ]}
                                    />
                                )}
                            </Field>
                        )}
                        {findsPeople && (
                            <ExecutorFilter
                                person={executor}
                                onPerson={(person) => {
                                    setChosen(person);
                                    filter("executor", person?.id ?? "");
                                }}
                            />
                        )}
                    </FilterGroup>
                )}
            </FilterBar>
            {result.isPending && <SkeletonTable rows={8} columns={5} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t(views[view].tab)}
                    emptyIcon={Mailbox}
                    emptyTitle={filtered ? t({ message: "Звернень не знайдено", context: "appeal" }) : t`Звернень немає`}
                    emptyText={filtered ? t`Змініть пошук або фільтри.` : t(views[view].empty)}
                    emptyAction={filtered && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
