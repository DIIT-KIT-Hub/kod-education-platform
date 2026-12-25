import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ChartNoAxesColumn, Eye, Mailbox, Plus, X } from "lucide-react";
import type { AppealListItemDto, AppealListView } from "@/shared/api/schema";
import { appealKindNames, appealStateNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DatePicker } from "@/shared/ui/DatePicker";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { appealListQuery, appealOptionsQuery, type AppealFilters } from "@/features/appeals/api/appealsApi";
import styles from "@/features/appeals/components/appeals.module.css";
import { AppealStateBadge } from "@/features/appeals/components/AppealStateBadge";
import { ApplicantLabel } from "@/features/appeals/components/ApplicantLabel";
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
 * The register of citizens' appeals: those in work, the overdue ones, those under control and all of them.
 * @returns The page.
 */
export function AppealsPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const options = useQuery(appealOptionsQuery);
    const view = oneOf(params.get("view"), Object.keys(views) as AppealListView[]) ?? "InWork";
    const filters: AppealFilters = {
        view,
        kind: oneOf(params.get("kind"), appealKinds),
        state: oneOf(params.get("state"), appealStates),
        topicId: params.get("topic") ?? undefined,
        unitId: params.get("unit") ?? undefined,
        registeredFrom: params.get("from") ?? undefined,
        registeredTo: params.get("to") ?? undefined,
        search: params.get("search") ?? undefined,
    };
    const page = Math.max(1, Math.trunc(Number(params.get("page"))) || 1);
    const result = useQuery(appealListQuery(filters, page, pageSizeOf(params)));
    const filtered = Object.entries(filters).some(([key, value]) => key !== "view" && value !== undefined);
    // The search has its own cross.
    const chosen = Object.entries(filters).some(([key, value]) => key !== "view" && key !== "search" && value !== undefined);
    const topics = options.data?.topics ?? [];
    const units = options.data?.units ?? [];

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
     * Takes the search and every filter off; the tab stays.
     */
    function reset(): void {
        setParams(new URLSearchParams({ view }), { replace: true });
    }

    const columns: GridColumn<AppealListItemDto>[] = [
        {
            key: "subject",
            title: t({ message: "Звернення", context: "appeal" }),
            primary: true,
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
            title: t`Стан`,
            render: (item) => (
                <span className={layout.cluster}>
                    <AppealStateBadge state={item.state} />
                    {item.isControlled && view !== "Controlled" && (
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
            nowrap: true,
            render: (item) => (item.isOpen ? <DeadlineBadge dueAt={item.dueAt} /> : formatDay(item.dueOn)),
        },
        {
            key: "executor",
            title: t`Виконавець`,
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
            <div className={styles.toolbar}>
                <SearchInput
                    value={filters.search ?? ""}
                    placeholder={t`Індекс, тема або заявник`}
                    onSearch={(value) => filter("search", value)}
                />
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
                    aria-label={t`Стан звернення`}
                    value={filters.state ?? ""}
                    onChange={(value) => filter("state", value)}
                    options={[
                        { value: "", label: t`Усі стани` },
                        ...appealStates.map((state) => ({ value: state, label: t(appealStateNames[state]) })),
                    ]}
                />
                {topics.length > 0 && (
                    <Select
                        compact
                        aria-label={t`Тематика`}
                        value={filters.topicId ?? ""}
                        onChange={(value) => filter("topic", value)}
                        options={[
                            { value: "", label: t`Усі тематики` },
                            ...topics.map((topic) => ({ value: topic.id, label: topic.name })),
                        ]}
                    />
                )}
                {units.length > 1 && (
                    <Select
                        compact
                        aria-label={t`Відповідальний підрозділ`}
                        value={filters.unitId ?? ""}
                        onChange={(value) => filter("unit", value)}
                        options={[
                            { value: "", label: t`Усі підрозділи` },
                            ...units.map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                        ]}
                    />
                )}
                <DatePicker
                    compact
                    aria-label={t`Зареєстровано від`}
                    placeholder={t`Від дати`}
                    value={filters.registeredFrom ?? ""}
                    max={filters.registeredTo}
                    onChange={(value) => filter("from", value)}
                />
                <DatePicker
                    compact
                    aria-label={t`Зареєстровано до`}
                    placeholder={t`До дати`}
                    value={filters.registeredTo ?? ""}
                    min={filters.registeredFrom}
                    onChange={(value) => filter("to", value)}
                />
                {chosen && (
                    <Button variant="ghost" size="sm" icon={X} onClick={reset}>
                        {t`Скинути фільтри`}
                    </Button>
                )}
            </div>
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
                    emptyAction={
                        filtered && (
                            <Button variant="secondary" icon={X} onClick={reset}>
                                {t`Скинути фільтри`}
                            </Button>
                        )
                    }
                />
            )}
        </>
    );
}
