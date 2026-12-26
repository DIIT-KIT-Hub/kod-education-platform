import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ClipboardList, Eye, X } from "lucide-react";
import type { ResolutionListItemDto, ResolutionListScope, ResolutionListState } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { resolutionListQuery, type ResolutionFilters } from "@/features/documents/api/resolutionsApi";
import { ResolutionExport } from "@/features/documents/components/ResolutionExport";
import { ResolutionSignatureBadge } from "@/features/documents/components/ResolutionSignatureBadge";
import { ResolutionStateBadge } from "@/features/documents/components/ResolutionStateBadge";
import resolutionStyles from "@/features/documents/components/Resolutions.module.css";
import { WorkingDaysText } from "@/features/documents/components/WorkingDaysText";
import styles from "./documents.module.css";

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
    const page = Math.max(1, Math.trunc(Number(params.get("page"))) || 1);
    const result = useQuery(resolutionListQuery(filters, page, pageSizeOf(params)));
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

    const columns: GridColumn<ResolutionListItemDto>[] = [
        {
            key: "text",
            title: t`Доручення`,
            primary: true,
            render: (item) => {
                const { registrationNumber, documentTitle } = item;
                return (
                    <GridPrimary
                        to={`/documents/${item.documentId}#resolution-${item.id}`}
                        secondary={t`№ ${registrationNumber} · ${documentTitle}`}
                    >
                        <span className={resolutionStyles.excerpt}>{item.text}</span>
                    </GridPrimary>
                );
            },
        },
        {
            key: "state",
            title: t`Статус`,
            render: (item) => (
                <span className={layout.cluster}>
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
            nowrap: true,
            render: (item) => {
                if (item.state === "Active" && item.executedOn === null && item.dueAt) {
                    return (
                        <span className={layout.cluster}>
                            <DeadlineBadge dueAt={item.dueAt} />
                            <span className={[layout.textSm, layout.muted].join(" ")}>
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
            render: (item) => <PersonName name={item.author.fullName} photoId={item.author.photoId} />,
        });
    }

    columns.push({
        key: "responsible",
        title: t`Відповідальна людина`,
        render: (item) => <PersonName name={item.responsible.fullName} photoId={item.responsible.photoId} />,
    });

    return (
        <>
            <PageHeader
                title={t`Доручення`}
                subtitle={t`Що доручили Вам і що доручили Ви за документами.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Доручення` }]}
                actions={<ResolutionExport filters={filters} />}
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
            <div className={styles.toolbar}>
                <SearchInput
                    value={filters.search ?? ""}
                    placeholder={t`Текст доручення, назва або номер документа`}
                    onSearch={(value) => filter("search", value)}
                />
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
            </div>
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
                    emptyAction={
                        filtered && (
                            <Button
                                variant="secondary"
                                icon={X}
                                onClick={() => setParams(new URLSearchParams({ scope }), { replace: true })}
                            >
                                {t`Скинути фільтри`}
                            </Button>
                        )
                    }
                />
            )}
        </>
    );
}
