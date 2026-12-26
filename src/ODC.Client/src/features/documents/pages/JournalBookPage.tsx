import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, BookMarked, FileInput, X } from "lucide-react";
import { useParams } from "react-router";
import type { JournalEntryDto, RegistrationJournalDto } from "@/shared/api/schema";
import { documentFlowNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DatePicker } from "@/shared/ui/DatePicker";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonPage, SkeletonTable } from "@/shared/ui/Skeleton";
import { journalEntriesQuery, journalsQuery } from "@/features/documents/api/registrationApi";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
import { JournalExport } from "@/features/documents/components/JournalExport";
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
    const entries = useQuery(
        journalEntriesQuery(journal.id, {
            ...filters,
            page: Math.max(1, Math.trunc(Number(params.get("page"))) || 1),
            pageSize: pageSizeOf(params, 20),
            // The newest first, unless the address asks for the order of the book.
            descending: params.get("descending") !== "false",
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
        { key: "day", title: t`Дата реєстрації`, nowrap: true, render: (entry) => formatDay(entry.registeredOn) },
        ...(internal
            ? []
            : [
                  {
                      key: "correspondent",
                      title: journal.flow === "Outgoing" ? t`Адресат` : t`Кореспондент`,
                      render: (entry: JournalEntryDto) => (
                          <>
                              {entry.correspondent ?? "—"}
                              {(entry.correspondentNumber ?? entry.correspondentDate) && (
                                  <span className={[layout.textSm, layout.muted].join(" ")}>
                                      {" · "}
                                      {[entry.correspondentNumber, entry.correspondentDate && formatDay(entry.correspondentDate)]
                                          .filter(Boolean)
                                          .join(", ")}
                                  </span>
                              )}
                          </>
                      ),
                  },
              ]),
        {
            key: "summary",
            title: t`Короткий зміст`,
            render: (entry) =>
                entry.isWithheld ? (
                    <span className={styles.withheld}>{withheldNote(entry.destructionAct)}</span>
                ) : (
                    (entry.summary ?? entry.title)
                ),
        },
        { key: "status", title: t`Статус`, render: (entry) => (entry.status ? <DocumentStatusBadge status={entry.status} /> : "—") },
        {
            key: "registrar",
            title: t`Зареєстровано`,
            render: (entry) => (entry.isWithheld ? "—" : (entry.registrar ?? t`Автоматично`)),
        },
    ];

    return (
        <>
            <PageHeader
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

            <div className={styles.toolbar}>
                <div className={styles.search}>
                    <SearchInput
                        value={filters.search ?? ""}
                        placeholder={t`Індекс, назва або зміст`}
                        onSearch={(value) => filter("search", value)}
                    />
                </div>
                {!internal && (
                    <div className={styles.search}>
                        <SearchInput
                            value={filters.correspondent ?? ""}
                            placeholder={journal.flow === "Outgoing" ? t`Адресат` : t`Кореспондент`}
                            onSearch={(value) => filter("correspondent", value)}
                        />
                    </div>
                )}
                <Field label={t`Зареєстровано від`} className={styles.day}>
                    {(ids) => (
                        <DatePicker {...ids} value={filters.from ?? ""} max={filters.to} onChange={(value) => filter("from", value)} />
                    )}
                </Field>
                <Field label={t`Зареєстровано до`} className={styles.day}>
                    {(ids) => <DatePicker {...ids} value={filters.to ?? ""} min={filters.from} onChange={(value) => filter("to", value)} />}
                </Field>
                {entries.data && entries.data.items.length > 0 && (
                    <div className={styles.exports}>
                        <JournalExport journalId={journal.id} filters={filters} />
                    </div>
                )}
            </div>

            {entries.isPending && <SkeletonTable rows={8} columns={5} />}
            {entries.data && (
                <DataGrid
                    columns={columns}
                    result={entries.data}
                    rowKey={(entry) => entry.index}
                    caption={journal.name}
                    emptyIcon={BookMarked}
                    emptyTitle={narrowed ? t`Записів не знайдено` : t`Записів ще немає`}
                    emptyText={narrowed ? t`Змініть пошук або фільтри.` : t`Тут з'являться документи, зареєстровані в цьому журналі.`}
                    emptyAction={
                        narrowed && (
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
