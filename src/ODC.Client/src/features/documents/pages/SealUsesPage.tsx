import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Award } from "lucide-react";
import type { SealUseDto } from "@/shared/api/schema";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DatePicker } from "@/shared/ui/DatePicker";
import { FilterBar, FilterGroup, FilterRange, type AppliedFilter } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { exportSealUses, sealUsersQuery, sealUsesQuery, type SealUseFilters } from "@/features/documents/api/sealsApi";

/**
 * The journal of the organization's electronic seal: who put it, when, on which document and with which certificate, by days
 * and by person, with an export of everything the filters show.
 * @returns The page.
 */
export function SealUsesPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const filters: SealUseFilters = {
        from: params.get("from") ?? undefined,
        to: params.get("to") ?? undefined,
        userId: params.get("person") ?? undefined,
    };
    const uses = useQuery(sealUsesQuery(filters, readGridView(params)));
    const people = useQuery(sealUsersQuery);
    const narrowed = Object.values(filters).some(Boolean);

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
     * Takes every filter off.
     */
    function reset(): void {
        const next = new URLSearchParams(params);
        ["from", "to", "person", "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const applied: AppliedFilter[] = [];
    if (filters.from) {
        const day = formatDay(filters.from);
        applied.push({ key: "from", label: t`Накладено від: ${day}`, onRemove: () => filter("from", "") });
    }

    if (filters.to) {
        const day = formatDay(filters.to);
        applied.push({ key: "to", label: t`Накладено до: ${day}`, onRemove: () => filter("to", "") });
    }

    const columns: GridColumn<SealUseDto>[] = [
        // Sorted by the number, which every row tells: an order by the titles would tell of those the reader may not see.
        { key: "document", title: t`Документ`, sortKey: "document", primary: true, render: (use) => <UsedOn use={use} /> },
        { key: "used", title: t`Коли`, sortKey: "used", render: (use) => formatDateTime(use.usedAt) },
        { key: "person", title: t`Хто наклав`, sortKey: "person", render: (use) => use.userName },
        {
            key: "organization",
            title: t`Організація`,
            sortKey: "organization",
            render: ({ organizationName, organizationCode }) => (
                <span className={layout.stackSm}>
                    <span className={layout.truncate}>{organizationName}</span>
                    <span className={[layout.textSm, layout.muted, layout.truncate].join(" ")}>{t`ЄДРПОУ ${organizationCode}`}</span>
                </span>
            ),
        },
        {
            key: "certificate",
            title: t`Сертифікат`,
            sortKey: "certificate",
            render: (use) => (
                <span className={layout.stackSm}>
                    <span className={layout.truncate}>{use.certificateIssuer}</span>
                    <span className={[layout.textSm, layout.muted, layout.mono, layout.truncate].join(" ")}>
                        {use.certificateSerialNumber}
                    </span>
                </span>
            ),
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Журнал печатки`}
                subtitle={t`Хто, коли й на який документ наклав електронну печатку організації.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Журнал печатки` }]}
            />

            <FilterBar
                quick={
                    <Select
                        fit
                        aria-label={t`Хто наклав печатку`}
                        value={filters.userId ?? ""}
                        onChange={(value) => filter("person", value)}
                        options={[
                            { value: "", label: t`Усі працівники` },
                            ...(people.data ?? []).map((person) => ({ value: person.id, label: person.fullName })),
                        ]}
                    />
                }
                actions={<ExportButton run={(format) => exportSealUses(filters, format)} disabled={uses.data?.totalCount === 0} />}
                applied={applied}
                filtered={narrowed}
                found={uses.data?.totalCount}
                onReset={reset}
            >
                <FilterGroup title={t`Дати`}>
                    <FilterRange label={t`Печатку накладено`}>
                        <DatePicker
                            aria-label={t`Накладено від`}
                            value={filters.from ?? ""}
                            max={filters.to}
                            onChange={(value) => filter("from", value)}
                        />
                        <DatePicker
                            aria-label={t`Накладено до`}
                            value={filters.to ?? ""}
                            min={filters.from}
                            onChange={(value) => filter("to", value)}
                        />
                    </FilterRange>
                </FilterGroup>
            </FilterBar>

            {uses.isPending && <SkeletonTable rows={8} columns={4} />}
            {uses.data && (
                <DataGrid
                    columns={columns}
                    result={uses.data}
                    rowKey={(use) => use.id}
                    caption={t`Журнал печатки`}
                    emptyIcon={Award}
                    emptyTitle={narrowed ? t`За цими умовами печатку не накладали` : t`Печатку ще не накладали`}
                    emptyText={
                        narrowed ? t`Змініть дні або працівника.` : t`Тут з'явиться запис про кожен документ, на який накладуть печатку.`
                    }
                    emptyAction={narrowed && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}

/**
 * The document of a use: its title leads to it when the reader may open it, else only its number is told.
 * @param props The use.
 * @returns The cell.
 */
function UsedOn({ use }: { readonly use: SealUseDto }) {
    const { t } = useLingui();
    const { registrationNumber: number, documentId, documentTitle, isAnnulled } = use;
    return (
        <span className={layout.stackSm}>
            {documentId ? (
                <GridPrimary to={`/documents/${documentId}`} secondary={t`№ ${number}`}>
                    {documentTitle ?? t`№ ${number}`}
                </GridPrimary>
            ) : (
                <span className={layout.strong}>{t`№ ${number}`}</span>
            )}
            {isAnnulled && <Badge tone="warning">{t`Анульовано після змін документа`}</Badge>}
        </span>
    );
}
