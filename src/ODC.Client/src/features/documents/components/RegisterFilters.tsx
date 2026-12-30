import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { documentStatusNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser, useOrganization } from "@/shared/session/session";
import { FilterBar, type AppliedFilter } from "@/shared/ui/FilterBar";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { filterCaseQuery } from "@/features/documents/api/caseFilingApi";
import { exportDocuments, filterPersonQuery, filterUnitsQuery } from "@/features/documents/api/documentCardApi";
import { filterCounterpartyQuery } from "@/features/documents/api/documentCounterpartiesApi";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";
import { documentTypesQuery } from "@/features/documents/api/documentTypesApi";
import { quickFilters } from "@/features/documents/lib/registerFilters";
import { ContentSearchSwitch } from "./ContentSearchSwitch";
import { OverdueFilter } from "./OverdueFilter";
import { RegisterFilterPanel } from "./RegisterFilterPanel";
import { StatusFilter } from "./StatusFilter";

/**
 * Props of {@link RegisterFilters}.
 */
export interface RegisterFiltersProps {
    /** The filters of the register. */
    readonly filters: DocumentFilters;
    /** Whether the search looks in the texts of the documents too (also before anything is typed). */
    readonly inTexts: boolean;
    /** Whether the search or a filter narrows the section. */
    readonly filtered: boolean;
    /** How many documents were found (undefined while they load). */
    readonly found: number | undefined;
    /** What else may be done with the list, before the export. */
    readonly actions?: ReactNode;
    /** Changes a filter (a parameter of the view state; an empty value takes it off). */
    readonly onFilter: (key: string, value: string) => void;
    /** Changes the tags the documents must have, all of them. */
    readonly onTags: (tags: readonly string[]) => void;
    /** Shows the whole section again. */
    readonly onReset: () => void;
}

/**
 * The toolbar of the register: the search with its switch for the texts, the filters the section needs most, the panel
 * with the others and the export of what the register shows. A guest filters by the document itself and its days alone: the
 * people and the units of the organization are not theirs to look through, and the server refuses it too; nor does it
 * suggest them any tags, search the texts or export for them. The counterparties are offered to whoever may read their
 * directory.
 * @param props The props.
 * @returns The toolbar.
 */
export function RegisterFilters({ filters, inTexts, filtered, found, actions, onFilter, onTags, onReset }: RegisterFiltersProps) {
    const { t } = useLingui();
    const guest = useOrganization()?.access === "Guest";
    const user = useCurrentUser();
    const readsCounterparties =
        !guest && (hasPermission(user, Permissions.documentsCreate) || hasPermission(user, Permissions.counterpartiesManage));
    const types = useQuery(documentTypesQuery).data ?? [];
    const units = useQuery({ ...filterUnitsQuery, enabled: !guest && filters.unitId !== undefined }).data;
    const author = useQuery(filterPersonQuery(guest ? undefined : filters.authorId)).data;
    const participant = useQuery(filterPersonQuery(guest ? undefined : filters.participantId)).data;
    const counterparty = useQuery(filterCounterpartyQuery(readsCounterparties ? filters.counterpartyId : undefined)).data;
    const caseFile = useQuery(filterCaseQuery(guest ? undefined : filters.caseFileId)).data;
    const { scope, status, createdFrom, createdTo, authorId, unitId, participantId, counterpartyId, caseFileId, origin } = filters;
    const tags = filters.tags ?? [];
    const quick = quickFilters[scope];

    const statusName = status ? t(documentStatusNames[status]) : "";
    const from = formatDay(createdFrom);
    const to = formatDay(createdTo);
    const authorName = author?.fullName ?? "…";
    const unitName = units?.find((unit) => unit.id === unitId)?.name ?? "…";
    const participantName = participant?.fullName ?? "…";
    const counterpartyName = counterparty?.name ?? "…";
    const caseName = caseFile ? `${caseFile.index} (${caseFile.year})` : "…";

    // The chips stand in the order of the panel; the key of a filter is its parameter of the view state.
    const ofDocument = [
        status && !quick.includes("status") && { key: "status", label: t`Статус: ${statusName}` },
        origin && { key: "origin", label: origin === "Imported" ? t`Походження: імпортовані` : t`Походження: створені в кабінеті` },
    ].filter((chip) => typeof chip === "object");
    const switches = [
        filters.overdue && !quick.includes("overdue") && { key: "overdue", label: t`Прострочені` },
        filters.withMyResolutions && { key: "resolutions", label: t`З моїми дорученнями` },
        filters.showAnnexes && { key: "annexes", label: t`Додатки окремо` },
    ].filter((chip) => typeof chip === "object");
    const others = [
        createdFrom && { key: "from", label: t`Створено від: ${from}` },
        createdTo && { key: "to", label: t`Створено до: ${to}` },
        unitId && { key: "unit", label: t`Підрозділ: ${unitName}` },
        authorId && { key: "author", label: t`Автор: ${authorName}` },
        participantId && { key: "participant", label: t`У маршруті: ${participantName}` },
        counterpartyId && { key: "counterparty", label: t`Контрагент: ${counterpartyName}` },
        caseFileId && { key: "case", label: t`Справа: ${caseName}` },
    ].filter((chip) => typeof chip === "object");

    /**
     * A chip that takes its filter off.
     * @param chip The parameter of the filter and the words.
     * @returns The chip.
     */
    const removable = (chip: { readonly key: string; readonly label: string }): AppliedFilter => ({
        ...chip,
        onRemove: () => onFilter(chip.key, ""),
    });
    const applied: AppliedFilter[] = [
        ...ofDocument.map(removable),
        ...tags.map((tag) => ({
            key: `tag-${tag}`,
            label: t`Тег: ${tag}`,
            onRemove: () => onTags(tags.filter((item) => item !== tag)),
        })),
        ...switches.map(removable),
        ...others.map(removable),
    ];

    return (
        <FilterBar
            search={
                <SearchInput
                    value={filters.search ?? ""}
                    placeholder={inTexts ? t`Текст, назва або номер` : t`Назва або номер`}
                    onSearch={(value) => onFilter("search", value)}
                />
            }
            quick={
                <>
                    {!guest && <ContentSearchSwitch on={inTexts} onChange={(on) => onFilter("content", on ? "true" : "")} />}
                    {quick.includes("status") && (
                        <StatusFilter fit aria-label={t`Статус`} value={status ?? ""} onChange={(value) => onFilter("status", value)} />
                    )}
                    <Select
                        fit
                        aria-label={t`Вид документа`}
                        value={filters.typeId ?? ""}
                        onChange={(value) => onFilter("type", value)}
                        options={[{ value: "", label: t`Усі види` }, ...types.map((type) => ({ value: type.id, label: type.name }))]}
                    />
                    {quick.includes("signed") && (
                        <Select
                            fit
                            aria-label={t`Коли підписано`}
                            value={filters.signedThisMonth ? "month" : ""}
                            onChange={(value) => onFilter("signed", value)}
                            options={[
                                { value: "", label: t`За весь час` },
                                { value: "month", label: t`Цього місяця` },
                            ]}
                        />
                    )}
                    {quick.includes("overdue") && (
                        <OverdueFilter on={filters.overdue === true} onChange={(on) => onFilter("overdue", on ? "true" : "")} />
                    )}
                </>
            }
            actions={
                guest ? (
                    actions
                ) : (
                    <>
                        {actions}
                        <ExportButton run={(format) => exportDocuments(filters, format)} />
                    </>
                )
            }
            applied={applied}
            filtered={filtered || applied.length > 0}
            found={found}
            onReset={onReset}
        >
            <RegisterFilterPanel
                filters={filters}
                guest={guest}
                readsCounterparties={readsCounterparties}
                author={author}
                participant={participant}
                onFilter={onFilter}
                onTags={onTags}
            />
        </FilterBar>
    );
}
