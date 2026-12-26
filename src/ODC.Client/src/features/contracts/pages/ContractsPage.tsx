import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Lock, ScrollText, X } from "lucide-react";
import { isRefusal } from "@/shared/api/loadErrors";
import type { ContractListItemDto, ContractState } from "@/shared/api/schema";
import { DisagreementBadge } from "@/shared/contracts/DisagreementBadge";
import { disagreementStates } from "@/shared/contracts/disagreements";
import { ContractStateBadge } from "@/shared/contracts/ContractStateBadge";
import { contractStateNames, formatMoney } from "@/shared/contracts/contractTerms";
import { formatDay } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { contractsQuery, contractTotalsQuery, type ContractFilters as Filters } from "@/features/contracts/api/contractsRegisterApi";
import { ContractFilters } from "@/features/contracts/components/ContractFilters";
import { ContractTotals } from "@/features/contracts/components/ContractTotals";
import styles from "./contracts.module.css";

/** The states in the order of the filter. */
const states: readonly ContractState[] = ["Draft", "Active", "Expiring", "Expired", "Terminated", "Completed"];

/** Within how many days a contract ends, as the filter offers it. */
const periods: readonly number[] = [7, 30, 60, 90, 180, 365];

/** The parameters of the view that narrow the register. */
const narrowing: readonly string[] = [
    "search",
    "state",
    "within",
    "counterparty",
    "responsible",
    "unit",
    "from",
    "to",
    "currency",
    "disagreements",
];

/**
 * Reads the filters from the view of the page. Whatever is no filter is left out: the address may be anybody's.
 * @param params The parameters.
 * @returns The filters.
 */
function filtersOf(params: URLSearchParams): Filters {
    const from = Number(params.get("from") ?? "none");
    const to = Number(params.get("to") ?? "none");
    const currency = params.get("currency");
    return {
        state: states.find((state) => state === params.get("state")),
        disagreements: disagreementStates.find((state) => state === params.get("disagreements")),
        counterpartyId: params.get("counterparty") ?? undefined,
        responsibleId: params.get("responsible") ?? undefined,
        unitId: params.get("unit") ?? undefined,
        endsWithin: periods.find((days) => String(days) === params.get("within")),
        amountFrom: Number.isFinite(from) && from >= 0 ? from : undefined,
        amountTo: Number.isFinite(to) && to >= 0 ? to : undefined,
        currency: currency && /^[A-Z]{3}$/u.test(currency) ? currency : undefined,
        search: params.get("search") ?? undefined,
        sortBy: params.get("sortBy") ?? undefined,
        descending: params.get("descending") === "true",
    };
}

/**
 * The register of contracts: those of the documents the person sees, with their terms, sums and states.
 * @returns The page.
 */
export function ContractsPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const filters = filtersOf(params);
    const result = useQuery(contractsQuery(filters, Math.max(1, Math.trunc(Number(params.get("page"))) || 1), pageSizeOf(params)));
    const totals = useQuery(contractTotalsQuery(filters));
    const narrowed = narrowing.some((key) => params.has(key));
    // The search has its own cross.
    const filtered = narrowing.some((key) => key !== "search" && params.has(key));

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
     * Takes the search and every filter off; the sorting stays.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        [...narrowing, "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const columns: GridColumn<ContractListItemDto>[] = [
        {
            key: "contract",
            title: t`Договір`,
            primary: true,
            render: (item) => (
                <GridPrimary
                    to={`/documents/${item.documentId}#contract`}
                    secondary={[t`№ ${item.number ?? item.registrationNumber}`, item.title].join(" · ")}
                >
                    {item.subject}
                </GridPrimary>
            ),
        },
        {
            key: "counterparties",
            title: t`Контрагенти`,
            render: (item) => (item.counterparties.length > 0 ? item.counterparties.join(", ") : "—"),
        },
        {
            key: "amount",
            title: t`Сума`,
            sortKey: "amount",
            numeric: true,
            end: true,
            render: (item) => (item.amount === null ? "—" : formatMoney(item.amount, item.currency)),
        },
        {
            key: "date",
            title: t`Укладено`,
            sortKey: "date",
            nowrap: true,
            render: (item) => (item.signedOn ? formatDay(item.signedOn) : "—"),
        },
        {
            key: "end",
            title: t`Діє до`,
            sortKey: "end",
            render: (item) => <TermEnd item={item} />,
        },
        {
            key: "responsible",
            title: t`Відповідальна особа`,
            render: (item) =>
                item.responsible ? <PersonName name={item.responsible.fullName} photoId={item.responsible.photoId} size="sm" /> : "—",
        },
        {
            key: "state",
            title: t`Статус`,
            nowrap: true,
            render: (item) => (
                <span className={layout.cluster}>
                    <ContractStateBadge state={item.state} />
                    <DisagreementBadge state={item.disagreements} />
                </span>
            ),
        },
    ];

    if (isRefusal(result.error)) {
        return (
            <>
                <PageHeader title={t`Договори`} />
                <Card>
                    <EmptyState
                        icon={Lock}
                        title={t`Реєстр договорів недоступний`}
                        text={t`Його бачать працівники організації. Договори, до яких Вас додано, шукайте серед документів.`}
                    >
                        <ButtonLink to="/documents">{t`До документів`}</ButtonLink>
                    </EmptyState>
                </Card>
            </>
        );
    }

    return (
        <>
            <PageHeader title={t`Договори`} subtitle={t`Договори з документів, які Ви бачите: строки, суми й відповідальні.`} />

            <div className={styles.toolbar}>
                <SearchInput
                    value={filters.search ?? ""}
                    placeholder={t`Номер, предмет або назва`}
                    onSearch={(value) => filter("search", value)}
                />
                <div className={styles.filter}>
                    <Select
                        compact
                        aria-label={t`Статус договору`}
                        value={filters.state ?? ""}
                        onChange={(value) => filter("state", value)}
                        options={[
                            { value: "", label: t`Усі статуси` },
                            ...states.map((state) => ({ value: state, label: t(contractStateNames[state]) })),
                        ]}
                    />
                </div>
                <div className={styles.filter}>
                    <Select
                        compact
                        aria-label={t`Коли закінчується`}
                        value={filters.endsWithin ? String(filters.endsWithin) : ""}
                        onChange={(value) => filter("within", value)}
                        options={[
                            { value: "", label: t`Будь-який строк` },
                            ...periods.map((days) => ({ value: String(days), label: t`Закінчуються протягом ${days} дн.` })),
                        ]}
                    />
                </div>
                {filtered && (
                    <Button variant="ghost" size="sm" icon={X} onClick={reset}>
                        {t`Скинути фільтри`}
                    </Button>
                )}
            </div>

            <ContractFilters
                filters={filters}
                responsibleName={result.data?.items.find((item) => item.responsible?.id === filters.responsibleId)?.responsible?.fullName}
                onFilter={filter}
            />

            {totals.data && <ContractTotals totals={totals.data} />}

            {result.isPending && <SkeletonTable rows={8} columns={7} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.documentId}
                    caption={t`Договори`}
                    emptyIcon={ScrollText}
                    emptyTitle={narrowed ? t`Договорів не знайдено` : t`Договорів ще немає`}
                    emptyText={narrowed ? t`Змініть пошук або фільтри.` : t`Тут з'являться договори, у картці яких заповнено умови.`}
                    emptyAction={
                        narrowed ? (
                            <Button variant="secondary" icon={X} onClick={reset}>
                                {t`Скинути фільтри`}
                            </Button>
                        ) : undefined
                    }
                />
            )}
        </>
    );
}

/**
 * The end of a contract's term, with what is worth knowing about it: that it prolongs itself, and till when one may refuse.
 * @param props The contract.
 * @returns The cell.
 */
function TermEnd({ item }: { readonly item: ContractListItemDto }) {
    const { t } = useLingui();
    if (!item.endsOn) {
        return t({ message: "безстроково", context: "contract" });
    }

    const notice = item.noticeOn ? formatDay(item.noticeOn) : "";
    return (
        <div className={styles.term}>
            <span>{formatDay(item.endsOn)}</span>
            {item.prolongation === "Automatic" && (
                <span className={[layout.textSm, layout.muted].join(" ")}>
                    {notice ? t`Продовжиться, якщо не відмовитися до ${notice}` : t`Продовжиться автоматично`}
                </span>
            )}
        </div>
    );
}
