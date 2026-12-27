import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CopyPlus, Flame, FolderArchive, Plus } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { CaseFileListItemDto } from "@/shared/api/schema";
import { caseFileStateNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { caseFilesApi, caseFilesQuery, caseFileYearsQuery, refreshCaseFiles } from "@/features/casefiles/api/caseFilesApi";
import { CaseSections } from "@/features/casefiles/components/CaseSections";
import { RetentionTerm } from "@/features/casefiles/components/RetentionTerm";
import { caseFileStates, caseFileStateTones } from "@/features/casefiles/lib/caseFiles";

/**
 * The nomenclature of cases by years, and the closed cases whose retention period is over.
 * @returns The page.
 */
export function CaseFilesPage() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const canKeep = hasPermission(useCurrentUser(), Permissions.documentsCaseFiles);
    const [params, setParams] = useViewParams();
    const [copying, setCopying] = useState(false);
    const expired = params.get("view") === "expired";
    const years = useQuery(caseFileYearsQuery);

    // Until the person chooses, the latest nomenclature is shown; the expired cases are of every year.
    const chosen = params.get("year");
    const latest = years.data?.[0];
    const everyYear = chosen === "all" || (expired && chosen === null);
    const year = everyYear ? undefined : Number(chosen) || latest;
    const search = params.get("search") ?? undefined;
    const state = expired ? undefined : caseFileStates.find((item) => item === params.get("state"));
    const view = readGridView(params);
    const result = useQuery({
        ...caseFilesQuery({
            year,
            state,
            expired: expired || undefined,
            search,
            page: view.page,
            pageSize: view.pageSize,
            sortBy: view.sortBy ?? undefined,
            descending: view.descending,
        }),
        enabled: everyYear || chosen !== null || !years.isPending,
    });
    // The nomenclature is always of some year; among the expired cases, which are of every year, a year is a filter.
    const narrowed = search !== undefined || state !== undefined || (expired && !everyYear);
    const isEmpty = result.data?.items.length === 0;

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
     * Takes the search and the state off, and the year of the expired cases.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        ["search", "state", "page", ...(expired ? ["year"] : [])].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    /**
     * Copies the open cases of the shown year into the next one after a confirmation.
     * @param from The year.
     */
    async function rollOver(from: number): Promise<void> {
        const to = from + 1;
        const agreed = await confirm({
            title: t`Створити номенклатуру на ${to} рік?`,
            text: t`До неї буде скопійовано відкриті справи ${from} року, які Ви ведете: індекс, заголовок, підрозділ і строк зберігання. Документи залишаться у своїх справах.`,
            confirmText: t`Створити номенклатуру`,
        });
        if (!agreed) {
            return;
        }

        setCopying(true);
        try {
            const { copied, skipped } = await caseFilesApi.rollOver(from);
            await refreshCaseFiles(queryClient);
            toast(
                skipped > 0
                    ? t`Скопійовано справ: ${copied}. Пропущено: ${skipped}, бо вони вже є або їхній підрозділ неактивний.`
                    : t`Скопійовано справ: ${copied}`,
            );
            filter("year", String(to));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося створити номенклатуру. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setCopying(false);
        }
    }

    const columns: GridColumn<CaseFileListItemDto>[] = [
        {
            key: "title",
            title: t`Справа`,
            sortKey: "title",
            primary: true,
            render: (item) => (
                <GridPrimary to={`/case-files/${item.id}`} secondary={item.unitName}>
                    {item.title}
                </GridPrimary>
            ),
        },
        { key: "index", title: t`Індекс`, sortKey: "index", numeric: true, render: (item) => item.index },
        ...(everyYear
            ? [{ key: "year", title: t`Рік`, sortKey: "year", numeric: true, render: (item: CaseFileListItemDto) => item.year }]
            : []),
        {
            key: "retention",
            title: t`Строк зберігання`,
            sortKey: "retention",
            render: (item) => <RetentionTerm kind={item.retentionKind} years={item.retentionYears} />,
        },
        ...(expired
            ? [
                  {
                      key: "until",
                      title: t`Зберігали до`,
                      sortKey: "until",
                      render: (item: CaseFileListItemDto) => formatDay(item.retainUntil),
                  },
              ]
            : []),
        { key: "documents", title: t`Документів`, sortKey: "documents", end: true, render: (item) => item.documentCount },
        {
            key: "state",
            title: t`Статус`,
            sortKey: "state",
            // Up to three badges in one line.
            width: 30,
            render: (item) => (
                <>
                    <Badge tone={caseFileStateTones[item.state]}>{t(caseFileStateNames[item.state])}</Badge>{" "}
                    {item.isHeld && <Badge tone="warning">{t`Знищення заборонено`}</Badge>}{" "}
                    {item.isInAct && item.state !== "Destroyed" && <Badge tone="outline">{t`В акті`}</Badge>}
                </>
            ),
        },
    ];

    const addLink = (
        <ButtonLink to="/case-files/new" icon={Plus}>
            {t`Нова справа`}
        </ButtonLink>
    );

    /**
     * What an empty list says.
     * @returns The title and the text.
     */
    function emptyWords(): { readonly title: string; readonly text: string } {
        if (narrowed) {
            return { title: t`Справ не знайдено`, text: t`Змініть пошук, статус або рік.` };
        }

        if (expired) {
            return {
                title: t`Немає справ, строк зберігання яких минув`,
                text: t`Тут з'являться закриті справи, строк зберігання яких минув і які ще не внесено до акта.`,
            };
        }

        return {
            title: t`Номенклатура порожня`,
            text: canKeep
                ? t`Додайте першу справу: індекс, заголовок, підрозділ і строк зберігання.`
                : t`Коли відповідальні працівники складуть номенклатуру, Ви побачите справи своїх підрозділів.`,
        };
    }

    const empty = emptyWords();
    const yearOptions = [
        { value: "all", label: t`Усі роки` },
        ...(years.data ?? []).map((item) => ({ value: String(item), label: String(item) })),
    ];
    return (
        <>
            <PageHeader
                width="wide"
                title={t`Справи`}
                subtitle={t`Номенклатура справ організації: де лежать завершені документи й скільки їх зберігати.`}
                actions={
                    canKeep &&
                    (expired
                        ? (!isEmpty || narrowed) && (
                              <ButtonLink to="/case-files/acts/new" icon={Flame}>
                                  {t`Скласти акт про знищення`}
                              </ButtonLink>
                          )
                        : (!isEmpty || narrowed) && addLink)
                }
            />
            <CaseSections current={expired ? "expired" : "nomenclature"} />

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={search ?? ""}
                        placeholder={t`Індекс або заголовок`}
                        onSearch={(value) => filter("search", value)}
                    />
                }
                quick={
                    <>
                        <Select
                            compact
                            aria-label={t`Рік номенклатури`}
                            value={everyYear ? "all" : String(year ?? "all")}
                            onChange={(value) => filter("year", value)}
                            options={yearOptions}
                        />
                        {!expired && (
                            <Select
                                compact
                                aria-label={t`Статус справи`}
                                value={state ?? ""}
                                onChange={(value) => filter("state", value)}
                                options={[
                                    { value: "", label: t({ message: "Усі статуси", context: "case-file" }) },
                                    ...caseFileStates.map((item) => ({ value: item, label: t(caseFileStateNames[item]) })),
                                ]}
                            />
                        )}
                    </>
                }
                actions={
                    canKeep && !expired && year !== undefined && !isEmpty ? (
                        <Button variant="secondary" size="sm" icon={CopyPlus} busy={copying} onClick={() => void rollOver(year)}>
                            {t`Скопіювати на наступний рік`}
                        </Button>
                    ) : undefined
                }
                filtered={narrowed}
                onReset={reset}
                found={result.data?.totalCount}
            />

            {result.isPending && <SkeletonTable rows={8} columns={4} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={expired ? t`Справи, строк зберігання яких минув` : t`Номенклатура справ`}
                    emptyIcon={FolderArchive}
                    emptyTitle={empty.title}
                    emptyText={empty.text}
                    emptyAction={narrowed ? <ResetFilters onReset={reset} /> : canKeep && !expired && addLink}
                />
            )}
        </>
    );
}
