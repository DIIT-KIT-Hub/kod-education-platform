import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowRight, Award, BookOpenCheck, FileInput, FilePlus, FileText, FolderInput, Route, Search, Signature, Stamp, X, type LucideIcon } from "lucide-react";
import { dashboardQuery } from "@/shared/api/dashboard";
import { isElsewhere } from "@/shared/api/organization";
import type { DocumentListItemDto, DocumentOrigin, DocumentScope, DocumentStatus, ParticipantRole } from "@/shared/api/schema";
import { documentStatusNames, numberName } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser, useOrganization, useOrganizationNames } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { documentListQuery, type DocumentFilters } from "@/features/documents/api/documentsApi";
import { documentTypesQuery } from "@/features/documents/api/documentTypesApi";
import { AnnexesFilter } from "@/features/documents/components/AnnexesFilter";
import { AnnexCountBadge } from "@/features/documents/components/DocumentAnnexes";
import { ContentSearchSwitch } from "@/features/documents/components/ContentSearchSwitch";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
import { DocumentTags } from "@/features/documents/components/DocumentTags";
import { MyResolutionsFilter } from "@/features/documents/components/MyResolutionsFilter";
import { FilingBar } from "@/features/documents/components/FilingBar";
import { OverdueFilter } from "@/features/documents/components/OverdueFilter";
import { RegisterFilters } from "@/features/documents/components/RegisterFilters";
import { SelectDocument } from "@/features/documents/components/SelectDocument";
import { SelectionBar } from "@/features/documents/components/SelectionBar";
import { SelectToFile } from "@/features/documents/components/SelectToFile";
import { TextSnippet } from "@/features/documents/components/TextSnippet";
import { useDocumentSelection } from "@/features/documents/hooks/useDocumentSelection";
import { askedOf } from "@/features/documents/lib/selection";
import { useFilingSelection } from "@/features/documents/hooks/useFilingSelection";
import { maxTags } from "@/features/documents/lib/tags";
import styles from "./documents.module.css";

/** The sections of the registry. */
const scopes: readonly DocumentScope[] = ["AwaitingMe", "Authored", "Involved", "SignedByMe", "Accessible", "Archive"];

/** What an empty section says while nothing is searched or filtered. */
const emptySection: Record<DocumentScope, MessageDescriptor> = {
    AwaitingMe: msg`Коли надійде Ваша черга, документ з'явиться тут, а Ви отримаєте сповіщення.`,
    Authored: msg`Тут будуть документи, які Ви створите.`,
    Involved: msg`Тут будуть документи, до маршруту яких Вас додали.`,
    SignedByMe: msg`Тут будуть документи, які Ви підписали.`,
    Accessible: msg`Тут будуть усі документи, які Ви можете переглядати.`,
    Archive: msg`Тут будуть документи, переміщені в архів. На інших вкладках їх немає.`,
};

/** The states, in the order of the filter (the archived documents have a section of their own). */
const statuses: readonly DocumentStatus[] = ["Draft", "InSigning", "Signed", "Approved", "Rejected", "Annulled"];

/** Where a document comes from. */
const origins: readonly DocumentOrigin[] = ["Created", "Imported"];

/** What a document asks of the person now: the badge beside its state, and the button that leads to it. */
const awaited: Record<
    Exclude<ParticipantRole, "Inform">,
    { readonly icon: LucideIcon; readonly badge: MessageDescriptor; readonly action: MessageDescriptor }
> = {
    Sign: { icon: Signature, badge: msg`Ваш підпис`, action: msg`Підписати` },
    Seal: { icon: Award, badge: msg`Печатка організації`, action: msg`Накласти печатку` },
    Approve: { icon: Stamp, badge: msg`Ваше погодження`, action: msg`Погодити` },
    Acknowledge: { icon: BookOpenCheck, badge: msg`Ваше ознайомлення`, action: msg`Ознайомитися` },
};

/**
 * What a document asks of the person now.
 * @param item The document.
 * @returns The words and the icon, or null when it waits for nothing of theirs.
 */
function awaitedOf(item: DocumentListItemDto) {
    if (item.awaitedRole && item.awaitedRole !== "Inform") {
        return awaited[item.awaitedRole];
    }

    // A completed document waits for nobody by its route: a round of acquaintance asks to read it.
    return item.acquaintance ? awaited.Acknowledge : null;
}

/**
 * Until when a document waits: by its route, else by the round of acquaintance that asks the person.
 * @param item The document.
 * @returns The deadline, or null without one.
 */
function dueOf(item: DocumentListItemDto): string | null {
    return item.dueAt ?? item.acquaintance?.dueAt ?? null;
}

/**
 * Reads an allowed value from the view state.
 * @param value The value.
 * @param allowed The allowed values.
 * @returns The value, or undefined.
 */
function oneOf<T extends string>(value: string | null, allowed: readonly T[]): T | undefined {
    return allowed.find((item) => item === value);
}

/**
 * Reads a positive number from the view state.
 * @param value The value.
 * @param fallback The default.
 * @returns The number.
 */
function positive(value: string | null, fallback: number): number {
    const number = Number(value);
    return Number.isInteger(number) && number > 0 ? number : fallback;
}

/**
 * Reads a day from the view state.
 * @param value The value.
 * @returns The day (`yyyy-MM-dd`), or undefined.
 */
function dayOf(value: string | null): string | undefined {
    return value && /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value)) ? value : undefined;
}

/**
 * The document registry: sections, search, filters, sorting and pages, all kept in the view state of the page.
 * @returns The page.
 */
export function DocumentsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params, setParams] = useViewParams();
    const scope = oneOf(params.get("scope"), scopes) ?? "AwaitingMe";
    const archive = scope === "Archive";
    // Every document waiting for somebody is on a route now, and the archived ones have the archive's state.
    const oneStatus = archive || scope === "AwaitingMe";
    // A guest searches titles and numbers alone: the server refuses them the texts.
    const guest = useOrganization()?.access === "Guest";
    const searchesTexts = !guest;
    const inTexts = searchesTexts && params.get("content") === "true";
    const canCreate = hasPermission(user, Permissions.documentsCreate);
    const canImport = hasPermission(user, Permissions.documentsImport);
    const chosenTags = params.getAll("tag").slice(0, maxTags);
    const filters: DocumentFilters = {
        scope,
        status: oneStatus ? undefined : oneOf(params.get("status"), statuses),
        typeId: params.get("type") ?? undefined,
        tags: chosenTags.length > 0 ? chosenTags : undefined,
        signedThisMonth: (scope === "SignedByMe" && params.get("signed") === "month") || undefined,
        createdFrom: dayOf(params.get("from")),
        createdTo: dayOf(params.get("to")),
        authorId: params.get("author") ?? undefined,
        unitId: params.get("unit") ?? undefined,
        participantId: params.get("participant") ?? undefined,
        counterpartyId: params.get("counterparty") ?? undefined,
        caseFileId: params.get("case") ?? undefined,
        overdue: (!archive && params.get("overdue") === "true") || undefined,
        withMyResolutions: (!guest && params.get("resolutions") === "mine") || undefined,
        showAnnexes: params.get("annexes") === "true" || undefined,
        origin: oneOf(params.get("origin"), origins),
        search: params.get("search") ?? undefined,
        content: (inTexts && Boolean(params.get("search"))) || undefined,
        page: positive(params.get("page"), 1),
        pageSize: pageSizeOf(params),
        sortBy: params.get("sortBy") ?? undefined,
        descending: params.get("descending") === "true",
    };
    const result = useQuery(documentListQuery(filters));
    const rows = result.data?.items ?? [];
    const selection = useDocumentSelection(rows);
    const filing = useFilingSelection();
    // Whoever keeps the cases puts completed documents into them from the sections that show everybody's.
    const canFile = hasPermission(user, Permissions.documentsCaseFiles) && (archive || scope === "Accessible");
    const types = useQuery(documentTypesQuery).data ?? [];
    const narrowed = [
        filters.status,
        filters.typeId,
        filters.tags,
        filters.signedThisMonth,
        filters.createdFrom,
        filters.createdTo,
        filters.authorId,
        filters.unitId,
        filters.participantId,
        filters.counterpartyId,
        filters.caseFileId,
        filters.overdue,
        filters.origin,
        filters.withMyResolutions,
    ].some(Boolean);
    const unfiltered = !filters.search && !narrowed;
    const nothingToSign = filters.scope === "AwaitingMe" && unfiltered;
    const nothingFound = result.data?.items.length === 0;

    /**
     * Changes a filter and returns to the first page.
     * @param key The query parameter.
     * @param value The value ("" removes it).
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
     * Changes the tags the documents must have and returns to the first page.
     * @param tags The tags.
     */
    function filterTags(tags: readonly string[]): void {
        const next = new URLSearchParams(params);
        next.delete("tag");
        next.delete("page");
        tags.forEach((tag) => next.append("tag", tag));
        setParams(next, { replace: true });
    }

    /**
     * Shows the whole section again: no search, no filters.
     */
    function reset(): void {
        setParams(new URLSearchParams({ scope }), { replace: true });
    }

    /**
     * The address of a section (filters and paging start over).
     * @param section The section.
     * @returns The address.
     */
    const scopeHref = (section: DocumentScope) => `?scope=${section}`;

    const columns: GridColumn<DocumentListItemDto>[] = [
        {
            key: "title",
            title: t`Документ`,
            sortKey: "title",
            primary: true,
            render: (item) => (
                <>
                    <GridPrimary to={`/documents/${item.id}`} secondary={`${item.type.name} · ${item.unitName}`}>
                        {item.title}
                    </GridPrimary>
                    <AnnexCountBadge count={item.annexCount} />
                    {item.packageId && <Badge tone="outline">{t`Додаток`}</Badge>}
                    {item.origin === "Imported" && <Badge tone="outline">{t`Імпортовано`}</Badge>}
                    <DocumentTags tags={item.tags} />
                    {item.snippet && <TextSnippet snippet={item.snippet} />}
                </>
            ),
        },
        { key: "number", title: t`Номер`, sortKey: "number", numeric: true, render: (item) => numberName(item.registrationNumber, t) },
        {
            key: "status",
            title: archive ? t`Статус до архіву` : t`Статус`,
            sortKey: archive ? undefined : "status",
            render: (item) => {
                const asked = scope === "AwaitingMe" ? null : awaitedOf(item);
                return (
                    <div className={layout.cluster}>
                        <DocumentStatusBadge status={archive ? (item.archivedFrom ?? item.status) : item.status} />
                        {asked && (
                            <Badge tone="inverse" icon={asked.icon}>
                                {t(asked.badge)}
                            </Badge>
                        )}
                    </div>
                );
            },
        },
        {
            key: "signatures",
            title: t`Виконано`,
            nowrap: true,
            render: (item) => (item.origin === "Imported" ? "—" : `${item.signedCount} / ${item.signersCount}`),
        },
        { key: "author", title: t`Автор`, render: (item) => <PersonName name={item.authorName} photoId={item.authorPhotoId} /> },
        {
            key: "created",
            title: t`Створено`,
            sortKey: "created",
            nowrap: true,
            render: (item) => <span title={formatDateTime(item.createdAt)}>{formatDay(item.createdAt)}</span>,
        },
    ];

    // Most documents have no deadline: the column is there once one of the page does, or the list is sorted by it.
    if (filters.sortBy === "due" || result.data?.items.some((item) => dueOf(item))) {
        columns.push({
            key: "due",
            title: t`Строк`,
            sortKey: "due",
            nowrap: true,
            render: (item) => {
                const dueAt = dueOf(item);
                return dueAt ? <DeadlineBadge dueAt={dueAt} /> : "—";
            },
        });
    }

    // The title opens a document; a button of its own has only what waits for the person.
    if (result.data?.items.some((item) => awaitedOf(item) !== null)) {
        columns.push({
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (item) => {
                const asked = awaitedOf(item);
                return (
                    asked && (
                        <ButtonLink to={`/documents/${item.id}`} variant="secondary" size="sm" iconEnd={ArrowRight}>
                            {t(asked.action)}
                        </ButtonLink>
                    )
                );
            },
        });
    }

    // Several documents are acted on together where all of them wait for the person.
    if (scope === "AwaitingMe" && rows.some((item) => askedOf(item) !== null)) {
        columns.unshift({ key: "select", title: t`Вибір`, render: (item) => <SelectDocument item={item} selection={selection} /> });
    }

    if (canFile && filing.on) {
        columns.unshift({ key: "select", title: t`Вибір`, render: (item) => <SelectToFile item={item} selection={filing} /> });
    }

    return (
        <>
            <PageHeader
                title={t`Документи`}
                subtitle={t`Погоджуйте й підписуйте документи та стежте, на кому вони зараз.`}
                actions={
                    <>
                        {canImport && (
                            <ButtonLink to="/documents/import" variant="secondary" icon={FileInput}>
                                {t`Імпорт`}
                            </ButtonLink>
                        )}
                        {(hasPermission(user, Permissions.documentsSeal) || hasPermission(user, Permissions.auditView)) && (
                            <ButtonLink to="/documents/seal-uses" variant="secondary" icon={Award}>
                                {t`Журнал печатки`}
                            </ButtonLink>
                        )}
                        {canCreate && (
                            <>
                                <ButtonLink to="/documents/routes" variant="secondary" icon={Route}>
                                    {t`Збережені маршрути`}
                                </ButtonLink>
                                <ButtonLink to="/documents/new" icon={FilePlus}>
                                    {t`Новий документ`}
                                </ButtonLink>
                            </>
                        )}
                    </>
                }
            />

            <Tabs label={t`Розділи документів`}>
                <Tab to={scopeHref("AwaitingMe")} active={filters.scope === "AwaitingMe"}>
                    {t`Очікують на мене`}
                </Tab>
                <Tab to={scopeHref("Authored")} active={filters.scope === "Authored"}>
                    {t`Створені мною`}
                </Tab>
                <Tab to={scopeHref("Involved")} active={filters.scope === "Involved"}>
                    {t`Я в маршруті`}
                </Tab>
                <Tab to={scopeHref("SignedByMe")} active={filters.scope === "SignedByMe"}>
                    {t`Підписані мною`}
                </Tab>
                <Tab to={scopeHref("Accessible")} active={filters.scope === "Accessible"}>
                    {t`Усі доступні`}
                </Tab>
                <Tab to={scopeHref("Archive")} active={archive}>
                    {t`Архів`}
                </Tab>
            </Tabs>

            {scope === "AwaitingMe" && <AwaitingElsewhere />}

            <div className={styles.toolbar}>
                <SearchInput
                    value={filters.search ?? ""}
                    placeholder={inTexts ? t`Слова з тексту, назва або номер` : t`Назва або реєстраційний номер`}
                    onSearch={(value) => filter("search", value)}
                />
                {searchesTexts && <ContentSearchSwitch on={inTexts} onChange={(on) => filter("content", on ? "true" : "")} />}
                {!oneStatus && (
                    <Select
                        compact
                        aria-label={t`Статус`}
                        value={filters.status ?? ""}
                        onChange={(value) => filter("status", value)}
                        options={[
                            { value: "", label: t`Усі статуси` },
                            ...statuses.map((status) => ({ value: status, label: t(documentStatusNames[status]) })),
                        ]}
                    />
                )}
                <Select
                    compact
                    aria-label={t`Вид документа`}
                    value={filters.typeId ?? ""}
                    onChange={(value) => filter("type", value)}
                    options={[
                        { value: "", label: t`Усі види` },
                        ...types.map((type) => ({ value: type.id, label: type.name })),
                    ]}
                />
                {scope === "SignedByMe" && (
                    <Select
                        compact
                        aria-label={t`Коли підписано`}
                        value={filters.signedThisMonth ? "month" : ""}
                        onChange={(value) => filter("signed", value)}
                        options={[
                            { value: "", label: t`За весь час` },
                            { value: "month", label: t`Цього місяця` },
                        ]}
                    />
                )}
                {!archive && <OverdueFilter on={filters.overdue === true} onChange={(on) => filter("overdue", on ? "true" : "")} />}
                {/* Resolutions are the organization's own: a guest has none. */}
                {!guest && (
                    <MyResolutionsFilter
                        on={filters.withMyResolutions === true}
                        onChange={(on) => filter("resolutions", on ? "mine" : "")}
                    />
                )}
                <AnnexesFilter on={filters.showAnnexes === true} onChange={(on) => filter("annexes", on ? "true" : "")} />
                {canFile && (
                    <Button
                        variant={filing.on ? "primary" : "secondary"}
                        size="sm"
                        icon={FolderInput}
                        aria-pressed={filing.on}
                        onClick={filing.toggle}
                    >
                        {t`Розкласти до справ`}
                    </Button>
                )}
                {/* An empty list offers the same itself. */}
                {narrowed && !nothingFound && (
                    <Button variant="ghost" size="sm" icon={X} onClick={reset}>
                        {t`Скинути фільтри`}
                    </Button>
                )}
            </div>

            <RegisterFilters filters={filters} onFilter={filter} onTags={filterTags} />

            {scope === "AwaitingMe" && <SelectionBar rows={rows} selection={selection} />}
            {canFile && filing.on && <FilingBar rows={rows} selection={filing} />}

            {result.isPending && <SkeletonTable rows={8} columns={3} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t`Документи`}
                    emptyIcon={FileText}
                    emptyTitle={
                        nothingToSign
                            ? t`Немає документів, що очікують на Вас`
                            : !unfiltered
                              ? t`Документів не знайдено`
                              : archive
                                ? t`Архів порожній`
                                : t`Документів ще немає`
                    }
                    emptyText={
                        unfiltered
                            ? t(emptySection[filters.scope])
                            : filters.content
                              ? t`Документ має містити всі введені слова. Можна вводити лише початок слова. У сканах без текстового шару кабінет не шукає.`
                              : archive
                                ? t`Змініть пошук або фільтри.`
                                : t`Змініть пошук або фільтри. Документ також може бути на вкладці «Архів».`
                    }
                    emptyAction={
                        !unfiltered ? (
                            <>
                                {filters.search && scope !== "Accessible" && (
                                    <ButtonLink
                                        to={`/documents?${new URLSearchParams({
                                            scope: "Accessible",
                                            search: filters.search,
                                            ...(filters.content && { content: "true" }),
                                        })}`}
                                        icon={Search}
                                    >
                                        {t`Шукати в усіх доступних`}
                                    </ButtonLink>
                                )}
                                <Button variant="secondary" icon={X} onClick={reset}>
                                    {t`Скинути фільтри`}
                                </Button>
                            </>
                        ) : (
                            scope === "Authored" &&
                            canCreate && (
                                <ButtonLink to="/documents/new" icon={FilePlus}>
                                    {t`Новий документ`}
                                </ButtonLink>
                            )
                        )
                    }
                />
            )}
        </>
    );
}

/**
 * The person's other organizations where documents wait for them: the registry holds the documents of one
 * organization, while the figure of the home page and the notifications count them all.
 * @returns A line with a link per organization, or nothing.
 */
function AwaitingElsewhere() {
    const { t } = useLingui();
    const organization = useOrganization();
    const nameOf = useOrganizationNames();
    // Only a hint beside the list: without it the page is whole, so a failure is not reported.
    const summary = useQuery({ ...dashboardQuery, meta: { loadErrors: "quiet" } });
    const others = summary.data?.organizations.filter(
        (item) => item.awaitingMyDecision > 0 && isElsewhere(item.organizationCode, organization?.code),
    );

    if (!others?.length) {
        return null;
    }

    return (
        <Alert tone="outline" icon={FileText} className={styles.elsewhere}>
            {others.map((item) => {
                const name = nameOf(item.organizationCode);
                const count = item.awaitingMyDecision;
                return (
                    <p key={item.organizationId}>
                        <a className={layout.link} href={`/o/${item.organizationCode}/documents?scope=AwaitingMe`}>
                            {t`Ще очікують на Вас в іншій організації: ${name} (${count})`}
                        </a>
                    </p>
                );
            })}
        </Alert>
    );
}
