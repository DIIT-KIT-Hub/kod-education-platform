import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Archive, ArrowRight, BadgeCheck, FilePlus, FileText, Layers, PenLine, Signature, Users } from "lucide-react";
import type { DocumentKind, DocumentListItemDto, DocumentScope, DocumentStatus } from "@/shared/api/schema";
import { documentKindNames, documentStatusNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { documentListQuery, type DocumentFilters } from "@/features/documents/api/documentsApi";
import { DocumentStatusBadge } from "@/features/documents/components/DocumentStatusBadge";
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
    Archive: msg`Тут будуть документи, переміщені в архів. В інших вкладках їх немає.`,
};

/** The states, in the order of the filter (the archived documents have a section of their own). */
const statuses: readonly DocumentStatus[] = ["Draft", "InSigning", "Signed", "Rejected"];

/** The kinds, in the order of the filter. */
const kinds = Object.keys(documentKindNames) as DocumentKind[];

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
 * The document registry: sections, search, filters, sorting and pages, all kept in the view state of the page.
 * @returns The page.
 */
export function DocumentsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params, setParams] = useViewParams();
    const scope = oneOf(params.get("scope"), scopes) ?? "AwaitingMe";
    const archive = scope === "Archive";
    const filters: DocumentFilters = {
        scope,
        status: archive ? undefined : oneOf(params.get("status"), statuses),
        kind: oneOf(params.get("kind"), kinds),
        signedThisMonth: (scope === "SignedByMe" && params.get("signed") === "month") || undefined,
        search: params.get("search") ?? undefined,
        page: positive(params.get("page"), 1),
        pageSize: positive(params.get("pageSize"), 20),
        sortBy: params.get("sortBy") ?? undefined,
        descending: params.get("descending") === "true",
    };
    const result = useQuery(documentListQuery(filters));
    const unfiltered = !filters.search && !filters.status && !filters.kind && !filters.signedThisMonth;
    const nothingToSign = filters.scope === "AwaitingMe" && unfiltered;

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
                <GridPrimary to={`/documents/${item.id}`} secondary={`${t(documentKindNames[item.kind])} · ${item.unitName}`}>
                    {item.title}
                </GridPrimary>
            ),
        },
        { key: "number", title: t`Номер`, sortKey: "number", numeric: true, render: (item) => item.registrationNumber },
        {
            key: "status",
            title: archive ? t`Статус до архіву` : t`Статус`,
            sortKey: archive ? undefined : "status",
            render: (item) => (
                <div className={layout.cluster}>
                    <DocumentStatusBadge status={archive ? (item.archivedFrom ?? item.status) : item.status} />
                    {item.awaitingMe && (
                        <Badge tone="inverse" icon={Signature}>
                            {t`Ваш підпис`}
                        </Badge>
                    )}
                </div>
            ),
        },
        { key: "signatures", title: t`Підписи`, nowrap: true, render: (item) => `${item.signedCount} / ${item.signersCount}` },
        { key: "author", title: t`Автор`, render: (item) => <PersonName name={item.authorName} photoId={item.authorPhotoId} /> },
        { key: "created", title: t`Створено`, sortKey: "created", nowrap: true, render: (item) => formatDateTime(item.createdAt) },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (item) => (
                <ButtonLink to={`/documents/${item.id}`} variant={item.awaitingMe ? "primary" : "ghost"} size="sm" iconEnd={ArrowRight}>
                    {item.awaitingMe ? t`Підписати` : t`Відкрити`}
                </ButtonLink>
            ),
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Документи`}
                subtitle={t`Реєстр документів і їхні маршрути підписання.`}
                actions={
                    hasPermission(user, Permissions.documentsCreate) && (
                        <ButtonLink to="/documents/new" icon={FilePlus}>
                            {t`Новий документ`}
                        </ButtonLink>
                    )
                }
            />

            <Tabs label={t`Розділи документів`}>
                <Tab to={scopeHref("AwaitingMe")} active={filters.scope === "AwaitingMe"} icon={Signature}>
                    {t`Очікують мого підпису`}
                </Tab>
                <Tab to={scopeHref("Authored")} active={filters.scope === "Authored"} icon={PenLine}>
                    {t`Створені мною`}
                </Tab>
                <Tab to={scopeHref("Involved")} active={filters.scope === "Involved"} icon={Users}>
                    {t`Я в маршруті`}
                </Tab>
                <Tab to={scopeHref("SignedByMe")} active={filters.scope === "SignedByMe"} icon={BadgeCheck}>
                    {t`Підписані мною`}
                </Tab>
                <Tab to={scopeHref("Accessible")} active={filters.scope === "Accessible"} icon={Layers}>
                    {t`Усі доступні`}
                </Tab>
                <Tab to={scopeHref("Archive")} active={archive} icon={Archive}>
                    {t`Архів`}
                </Tab>
            </Tabs>

            <div className={styles.toolbar}>
                <SearchInput
                    value={filters.search ?? ""}
                    placeholder={t`Назва або реєстраційний номер`}
                    onSearch={(value) => filter("search", value)}
                />
                {!archive && (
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
                    value={filters.kind ?? ""}
                    onChange={(value) => filter("kind", value)}
                    options={[
                        { value: "", label: t`Усі види` },
                        ...kinds.map((kind) => ({ value: kind, label: t(documentKindNames[kind]) })),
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
            </div>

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
                            ? t`Немає документів на підпис`
                            : !unfiltered
                              ? t`Документів не знайдено`
                              : archive
                                ? t`Архів порожній`
                                : t`Документів ще немає`
                    }
                    emptyText={
                        unfiltered
                            ? t(emptySection[filters.scope])
                            : archive
                              ? t`Спробуйте змінити параметри пошуку або фільтри.`
                              : t`Спробуйте змінити параметри пошуку або фільтри. Документ також може бути у вкладці «Архів».`
                    }
                />
            )}
        </>
    );
}
