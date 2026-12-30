import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, BookMarked, FileInput } from "lucide-react";
import { useParams } from "react-router";
import type { JournalEntryDto, RegistrationJournalDto } from "@/shared/api/schema";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { documentFlowNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DatePicker } from "@/shared/ui/DatePicker";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { FilterBar, FilterGroup, FilterRange, type AppliedFilter } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonPage, SkeletonTable } from "@/shared/ui/Skeleton";
import { exportJournal, journalEntriesQuery, journalsQuery } from "@/features/documents/api/registrationApi";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
import styles from "./journals.module.css";

/** The address of the list. */
const listAddress = "/documents/journals";

/** The parameters of the address that narrow the book. */
const filterKeys = ["from", "to", "correspondent", "search"] as const;

/**
 * The book of a journal, or word that the person reads no such journal.
 * @returns The page.
 */
export function JournalBookPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const journals = useQuery(journalsQuery);
    const journal = journals.data?.find((item) => item.id === id && item.canRead);
    if (journals.isPending) {
        return <SkeletonPage />;
    }

    if (journal) {
        return <Book key={journal.id} journal={journal} />;
    }

    return (
        <>
            <PageHeader title={t`Журнал реєстрації`} breadcrumbs={[{ text: t`Журнали реєстрації`, to: listAddress }]} />
            {journals.data && (
                <Card>
                    <EmptyState icon={BookMarked} title={t`Журнал не знайдено`} text={t`Його видалено, або Ви не маєте до нього доступу.`}>
                        <ButtonLink to={listAddress} icon={ArrowLeft}>
                            {t`До журналів`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}

/**
 * The lines of a journal with their filters and export.
 * @param props The journal.
 * @returns The page.
 */
function Book({ journal }: { readonly journal: RegistrationJournalDto }) {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const registers = hasPermission(useCurrentUser(), Permissions.documentsRegister);
    const internal = journal.flow === "Internal";
    const filters = {
        from: params.get("from") ?? undefined,
        to: params.get("to") ?? undefined,
        correspondent: internal ? undefined : (params.get("correspondent") ?? undefined),
        search: params.get("search") ?? undefined,
    };
    const view = readGridView(params);
    const entries = useQuery(
        journalEntriesQuery(journal.id, {
            ...filters,
            page: view.page,
            pageSize: view.pageSize,
            sortBy: view.sortBy ?? undefined,
            // Until a column is chosen the newest come first, unless the address asks for the order of the book.
            descending: view.sortBy === null ? params.get("descending") !== "false" : view.descending,
        }),
    );
    const narrowed = Object.values(filters).some(Boolean);

    /**
     * Changes a filter and returns to the first page.
     * @param key The parameter.
     * @param value The value; an empty one takes it off.
     */
    function filter(key: (typeof filterKeys)[number], value: string): void {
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
        [...filterKeys, "page"].forEach((key) => next.delete(key));
        setParams(next, { replace: true });
    }

    const correspondentName = journal.flow === "Outgoing" ? t`Адресат` : t`Кореспондент`;
    const applied: AppliedFilter[] = [];
    if (filters.from) {
        const day = formatDay(filters.from);
        applied.push({ key: "from", label: t`Зареєстровано від: ${day}`, onRemove: () => filter("from", "") });
    }

    if (filters.to) {
        const day = formatDay(filters.to);
        applied.push({ key: "to", label: t`Зареєстровано до: ${day}`, onRemove: () => filter("to", "") });
    }

    if (filters.correspondent) {
        applied.push({
            key: "correspondent",
            label: `${correspondentName}: ${filters.correspondent}`,
            onRemove: () => filter("correspondent", ""),
        });
    }

    /**
     * What stands in place of a document the reader does not get: destroyed by an act, or out of their reach.
     *
     * @param act The number of the act the document was destroyed by, if it was.
     * @returns The note.
     */
    function withheldNote(act: string | null | undefined) {
        return act ? t`Знищено за актом ${act}` : t`Немає доступу до документа`;
    }

    const columns: GridColumn<JournalEntryDto>[] = [
        {
            key: "index",
            title: t`Індекс`,
            sortKey: "index",
            primary: true,
            render: (entry) =>
                entry.documentId ? (
                    <GridPrimary to={`/documents/${entry.documentId}`}>
                        <span className={layout.mono}>{entry.index}</span>
                    </GridPrimary>
                ) : (
                    <span className={layout.mono}>{entry.index}</span>
                ),
        },
        { key: "day", title: t`Дата реєстрації`, sortKey: "day", render: (entry) => formatDay(entry.registeredOn) },
        ...(internal
            ? []
            : [
                  {
                      key: "correspondent",
                      title: correspondentName,
                      sortKey: "correspondent",
                      render: (entry: JournalEntryDto) => (
                          <span>
                              {entry.correspondent ?? "—"}
                              {(entry.correspondentNumber ?? entry.correspondentDate) && (
                                  <span className={[layout.textSm, layout.muted].join(" ")}>
                                      {" · "}
                                      {[entry.correspondentNumber, entry.correspondentDate && formatDay(entry.correspondentDate)]
                                          .filter(Boolean)
                                          .join(", ")}
                                  </span>
                              )}
                          </span>
                      ),
                  },
              ]),
        {
            key: "summary",
            title: t`Короткий зміст`,
            sortKey: "summary",
            width: 32,
            render: (entry) =>
                entry.isWithheld ? (
                    <span className={styles.withheld}>{withheldNote(entry.destructionAct)}</span>
                ) : (
                    (entry.summary ?? entry.title)
                ),
        },
        {
            key: "status",
            title: t`Статус`,
            sortKey: "status",
            render: (entry) => (entry.status ? <DocumentStatusBadge status={entry.status} /> : "—"),
        },
        {
            key: "registrar",
            title: t`Зареєстровано`,
            sortKey: "registrar",
            render: (entry) => (entry.isWithheld ? "—" : (entry.registrar ?? t`Автоматично`)),
        },
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={journal.name}
                breadcrumbs={[{ text: t`Журнали реєстрації`, to: listAddress }, { text: journal.name }]}
                actions={
                    registers &&
                    journal.isActive &&
                    journal.flow === "Incoming" && (
                        <ButtonLink to={`/documents/incoming/new?journal=${journal.id}`} icon={FileInput}>
                            {t`Зареєструвати вхідний`}
                        </ButtonLink>
                    )
                }
            >
                <div className={layout.cluster}>
                    <Badge>{t(documentFlowNames[journal.flow])}</Badge>
                    {!journal.isActive && <Badge tone="dashed">{t`Неактивний`}</Badge>}
                </div>
            </PageHeader>

            <FilterBar
                search={
                    <SearchInput
                        value={filters.search ?? ""}
                        placeholder={t`Індекс, назва або зміст`}
                        onSearch={(value) => filter("search", value)}
                    />
                }
                actions={
                    entries.data && entries.data.items.length > 0 ? (
                        <ExportButton run={(format) => exportJournal(journal.id, filters, format)} />
                    ) : undefined
                }
                applied={applied}
                filtered={narrowed}
                found={entries.data?.totalCount}
                onReset={reset}
            >
                <FilterGroup title={t`Дати`}>
                    <FilterRange label={t`Зареєстровано`}>
                        <DatePicker
                            aria-label={t`Зареєстровано від`}
                            value={filters.from ?? ""}
                            max={filters.to}
                            onChange={(value) => filter("from", value)}
                        />
                        <DatePicker
                            aria-label={t`Зареєстровано до`}
                            value={filters.to ?? ""}
                            min={filters.from}
                            onChange={(value) => filter("to", value)}
                        />
                    </FilterRange>
                </FilterGroup>
                {!internal && (
                    <FilterGroup title={t`Кореспонденція`}>
                        <Field label={correspondentName}>
                            {(ids) => (
                                <SearchInput
                                    {...ids}
                                    labelled
                                    value={filters.correspondent ?? ""}
                                    placeholder={t`Назва або прізвище`}
                                    onSearch={(value) => filter("correspondent", value)}
                                />
                            )}
                        </Field>
                    </FilterGroup>
                )}
            </FilterBar>

            {entries.isPending && <SkeletonTable rows={8} columns={5} />}
            {entries.data && (
                <DataGrid
                    columns={columns}
                    result={entries.data}
                    rowKey={(entry) => entry.id}
                    caption={journal.name}
                    emptyIcon={BookMarked}
                    emptyTitle={narrowed ? t`Записів не знайдено` : t`Записів ще немає`}
                    emptyText={narrowed ? t`Змініть пошук або фільтри.` : t`Тут з'являться документи, зареєстровані в цьому журналі.`}
                    emptyAction={narrowed && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
