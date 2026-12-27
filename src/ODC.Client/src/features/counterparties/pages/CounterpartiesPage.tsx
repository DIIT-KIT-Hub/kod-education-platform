import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleOff, Handshake, Plus, Upload } from "lucide-react";
import type { CounterpartyListItemDto } from "@/shared/api/schema";
import { counterpartyKindNames } from "@/shared/i18n/display";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { counterpartiesExportUrl, counterpartiesQuery } from "@/features/counterparties/api/counterpartiesApi";
import { DownloadButton } from "@/features/counterparties/components/DownloadButton";
import { counterpartyKinds } from "@/features/counterparties/lib/counterparties";

/**
 * The counterparties of the organization: authors look them up, their keeper adds, imports and exports them. The inactive ones
 * are apart, since nobody is offered them.
 * @returns The page.
 */
export function CounterpartiesPage() {
    const { t } = useLingui();
    const canManage = hasPermission(useCurrentUser(), Permissions.counterpartiesManage);
    const [params, setParams] = useViewParams();
    const inactive = params.get("inactive") === "true";
    const filters = {
        search: params.get("search") ?? undefined,
        kind: counterpartyKinds.find((kind) => kind === params.get("kind")),
        isActive: !inactive,
    };
    const view = readGridView(params);
    const result = useQuery(
        counterpartiesQuery({
            ...filters,
            page: view.page,
            pageSize: view.pageSize,
            sortBy: view.sortBy ?? undefined,
            descending: view.descending,
        }),
    );
    const narrowed = Boolean(filters.search) || filters.kind !== undefined;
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
     * Takes the search and every filter off: the active counterparties are shown again.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        ["search", "kind", "inactive", "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const columns: GridColumn<CounterpartyListItemDto>[] = [
        {
            key: "name",
            title: t`Назва`,
            sortKey: "name",
            primary: true,
            render: (item) => (
                <GridPrimary to={`/counterparties/${item.id}`} secondary={item.shortName}>
                    {item.name}
                </GridPrimary>
            ),
        },
        {
            key: "kind",
            title: t`Вид`,
            sortKey: "kind",
            render: (item) => <Badge>{t(counterpartyKindNames[item.kind])}</Badge>,
        },
        {
            key: "code",
            title: t`ЄДРПОУ або РНОКПП`,
            ...(canManage ? { sortKey: "code" } : { unsorted: "The order would tell of the taxpayer numbers, which are masked here." }),
            numeric: true,
            render: (item) => item.code ?? "—",
        },
        { key: "contacts", title: t`Контактних осіб`, sortKey: "contacts", end: true, render: (item) => item.contactCount },
    ];

    const importLink = (
        <ButtonLink to="/counterparties/import" variant="secondary" icon={Upload}>
            {t`Імпорт`}
        </ButtonLink>
    );
    const addLink = (
        <ButtonLink to="/counterparties/new" icon={Plus}>
            {t`Новий контрагент`}
        </ButtonLink>
    );

    /**
     * What to do about an empty list.
     * @returns The buttons, or nothing.
     */
    function emptyAction() {
        if (narrowed) {
            return <ResetFilters onReset={reset} />;
        }

        return canManage && !inactive ? (
            <>
                {importLink}
                {addLink}
            </>
        ) : undefined;
    }

    /**
     * What an empty list says.
     * @returns The title and the text.
     */
    function emptyWords(): { readonly title: string; readonly text: string } {
        if (narrowed) {
            return {
                title: t`Контрагентів не знайдено`,
                text: inactive ? t`Змініть пошук або фільтри.` : t`Змініть пошук або фільтри. Контрагент також може бути серед неактивних.`,
            };
        }

        if (inactive) {
            return {
                title: t`Неактивних контрагентів немає`,
                text: t`Тут будуть контрагенти, яких більше не пропонують авторам документів.`,
            };
        }

        return {
            title: t`Контрагентів ще немає`,
            text: canManage
                ? t`Додайте контрагента вручну або імпортуйте перелік із файлу XLSX.`
                : t`Коли відповідальні працівники додадуть контрагентів, Ви зможете вказувати їх у документах.`,
        };
    }

    const empty = emptyWords();
    return (
        <>
            <PageHeader
                width="wide"
                title={t`Контрагенти`}
                subtitle={t`Організації та люди, з якими Ваша організація обмінюється документами.`}
                actions={
                    // An empty directory offers the same itself.
                    canManage &&
                    (!isEmpty || narrowed || inactive) && (
                        <>
                            {importLink}
                            {addLink}
                        </>
                    )
                }
            />

            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={filters.search ?? ""}
                        placeholder={t`Назва або ЄДРПОУ`}
                        onSearch={(value) => filter("search", value)}
                    />
                }
                quick={
                    <>
                        <Select
                            compact
                            aria-label={t`Вид контрагента`}
                            value={filters.kind ?? ""}
                            onChange={(value) => filter("kind", value)}
                            options={[
                                { value: "", label: t({ message: "Усі види", context: "counterparty" }) },
                                ...counterpartyKinds.map((kind) => ({ value: kind, label: t(counterpartyKindNames[kind]) })),
                            ]}
                        />
                        <Button
                            variant="secondary"
                            size="sm"
                            icon={CircleOff}
                            pressed={inactive}
                            onClick={() => filter("inactive", inactive ? "" : "true")}
                        >
                            {t`Неактивні`}
                        </Button>
                    </>
                }
                actions={
                    canManage && !isEmpty ? (
                        <DownloadButton url={counterpartiesExportUrl(filters)} fileName="counterparties.csv">
                            {t`Експорт CSV`}
                        </DownloadButton>
                    ) : undefined
                }
                filtered={narrowed || inactive}
                onReset={reset}
                found={result.data?.totalCount}
            />

            {result.isPending && <SkeletonTable rows={8} columns={3} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t`Контрагенти`}
                    emptyIcon={Handshake}
                    emptyTitle={empty.title}
                    emptyText={empty.text}
                    emptyAction={emptyAction()}
                />
            )}
        </>
    );
}
