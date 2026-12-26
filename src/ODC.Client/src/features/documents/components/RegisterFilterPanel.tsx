import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import type { DocumentPersonDto } from "@/shared/api/schema";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Field } from "@/shared/ui/Field";
import { FilterGroup, FilterRange } from "@/shared/ui/FilterBar";
import { Select } from "@/shared/ui/Select";
import { filterUnitsQuery } from "@/features/documents/api/documentCardApi";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";
import { filtersByStatus, filtersOverdue, quickFilters } from "@/features/documents/lib/registerFilters";
import { AnnexesFilter } from "./AnnexesFilter";
import { CaseFilter } from "./CaseFilter";
import { CounterpartyFilter } from "./CounterpartyFilter";
import { MyResolutionsFilter } from "./MyResolutionsFilter";
import { OverdueFilter } from "./OverdueFilter";
import { PersonFilter } from "./PersonFilter";
import { StatusFilter } from "./StatusFilter";
import { TagsField } from "./TagsField";
import styles from "./RegisterFilters.module.css";

/**
 * Props of {@link RegisterFilterPanel}.
 */
export interface RegisterFilterPanelProps {
    /** The filters of the register. */
    readonly filters: DocumentFilters;
    /** Whether the person is a guest, who filters by the document itself and its days alone. */
    readonly guest: boolean;
    /** Whether the person may read the directory of counterparties. */
    readonly readsCounterparties: boolean;
    /** The author the filter names (undefined while the name is being read or cannot be). */
    readonly author: DocumentPersonDto | null | undefined;
    /** The person on the route the filter names (undefined while the name is being read or cannot be). */
    readonly participant: DocumentPersonDto | null | undefined;
    /** Changes a filter (a parameter of the view state; an empty value takes it off). */
    readonly onFilter: (key: string, value: string) => void;
    /** Changes the tags the documents must have, all of them. */
    readonly onTags: (tags: readonly string[]) => void;
}

/**
 * The further filters of the register in their groups. It is drawn only while the panel is open, so the units are asked for
 * then.
 * @param props The props.
 * @returns The groups.
 */
export function RegisterFilterPanel({
    filters,
    guest,
    readsCounterparties,
    author,
    participant,
    onFilter,
    onTags,
}: RegisterFilterPanelProps) {
    const { t } = useLingui();
    const units = useQuery({ ...filterUnitsQuery, enabled: !guest }).data ?? [];
    const { scope, status, createdFrom, createdTo, authorId, unitId, participantId, origin, tags = [] } = filters;
    const quick = quickFilters[scope];

    return (
        <>
            <FilterGroup title={t`Документ`}>
                {filtersByStatus(scope) && !quick.includes("status") && (
                    <Field label={t`Статус`}>
                        {(ids) => <StatusFilter {...ids} value={status ?? ""} onChange={(value) => onFilter("status", value)} />}
                    </Field>
                )}
                <Field label={t`Походження`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={origin ?? ""}
                            onChange={(value) => onFilter("origin", value)}
                            options={[
                                { value: "", label: t`Усі документи` },
                                { value: "Created", label: t`Створені в кабінеті` },
                                { value: "Imported", label: t`Імпортовані` },
                            ]}
                        />
                    )}
                </Field>
                {/* The server suggests a guest no tags. */}
                {!guest && <TagsField label={t`Теги`} hint={t`Документи, які мають усі вказані теги`} tags={tags} onChange={onTags} />}
                <div className={styles.switches}>
                    {filtersOverdue(scope) && !quick.includes("overdue") && (
                        <OverdueFilter inPanel on={filters.overdue === true} onChange={(on) => onFilter("overdue", on ? "true" : "")} />
                    )}
                    {/* Resolutions are the organization's own: a guest has none. */}
                    {!guest && (
                        <MyResolutionsFilter
                            on={filters.withMyResolutions === true}
                            onChange={(on) => onFilter("resolutions", on ? "mine" : "")}
                        />
                    )}
                    <AnnexesFilter on={filters.showAnnexes === true} onChange={(on) => onFilter("annexes", on ? "true" : "")} />
                </div>
            </FilterGroup>

            <FilterGroup title={t`Дати`}>
                <FilterRange label={t`Створено`}>
                    <DatePicker
                        aria-label={t`Створено від`}
                        value={createdFrom ?? ""}
                        max={createdTo}
                        onChange={(value) => onFilter("from", value)}
                    />
                    <DatePicker
                        aria-label={t`Створено до`}
                        value={createdTo ?? ""}
                        min={createdFrom}
                        onChange={(value) => onFilter("to", value)}
                    />
                </FilterRange>
            </FilterGroup>

            {!guest && (
                <FilterGroup title={t`Люди й підрозділи`}>
                    <Field label={t`Підрозділ`} hint={t`Разом із підпорядкованими`}>
                        {(ids) => (
                            <Select
                                {...ids}
                                value={unitId ?? ""}
                                onChange={(value) => onFilter("unit", value)}
                                options={[
                                    { value: "", label: t`Усі підрозділи` },
                                    ...units.map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                                ]}
                            />
                        )}
                    </Field>
                    <PersonFilter label={t`Автор`} person={authorId ? author : null} onPerson={(id) => onFilter("author", id)} />
                    <PersonFilter
                        label={t`Людина в маршруті`}
                        person={participantId ? participant : null}
                        onPerson={(id) => onFilter("participant", id)}
                    />
                </FilterGroup>
            )}

            {!guest && (
                <FilterGroup title={t`Пов'язане`}>
                    {readsCounterparties && <CounterpartyFilter onCounterparty={(id) => onFilter("counterparty", id)} />}
                    <CaseFilter onCase={(id) => onFilter("case", id)} />
                </FilterGroup>
            )}
        </>
    );
}
