import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { SlidersHorizontal, X } from "lucide-react";
import { useId, useState } from "react";
import { formatDay } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser, useOrganization } from "@/shared/session/session";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { filterCaseQuery } from "@/features/documents/api/caseFilingApi";
import { filterPersonQuery, filterUnitsQuery } from "@/features/documents/api/documentCardApi";
import { filterCounterpartyQuery } from "@/features/documents/api/documentCounterpartiesApi";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";
import { CaseFilter } from "./CaseFilter";
import { CounterpartyFilter } from "./CounterpartyFilter";
import { PersonFilter } from "./PersonFilter";
import { RegisterExport } from "./RegisterExport";
import { TagsField } from "./TagsField";
import styles from "./RegisterFilters.module.css";

/**
 * Props of {@link RegisterFilters}.
 */
export interface RegisterFiltersProps {
    /** The filters of the register. */
    readonly filters: DocumentFilters;
    /** Changes a filter (a parameter of the view state; an empty value takes it off). */
    readonly onFilter: (key: string, value: string) => void;
    /** Changes the tags the documents must have, all of them. */
    readonly onTags: (tags: readonly string[]) => void;
}

/**
 * The further filters of the register — the days of registration, the author, the unit with those under it, a person on
 * the route —, the ones that are on, and the export of what the register shows. A guest filters by the days alone: the
 * people and the units of the organization are not theirs to look through, and the server refuses it too; nor does it
 * suggest them any tags. The counterparties are offered to whoever may read their directory.
 * @param props The props.
 * @returns The row, the panel and the chips.
 */
export function RegisterFilters({ filters, onFilter, onTags }: RegisterFiltersProps) {
    const { t } = useLingui();
    const panel = useId();
    const [open, setOpen] = useState(false);
    const guest = useOrganization()?.access === "Guest";
    const user = useCurrentUser();
    const readsCounterparties =
        !guest && (hasPermission(user, Permissions.documentsCreate) || hasPermission(user, Permissions.counterpartiesManage));
    const units = useQuery({ ...filterUnitsQuery, enabled: !guest && (open || filters.unitId !== undefined) });
    const author = useQuery(filterPersonQuery(guest ? undefined : filters.authorId)).data;
    const participant = useQuery(filterPersonQuery(guest ? undefined : filters.participantId)).data;
    const counterparty = useQuery(filterCounterpartyQuery(readsCounterparties ? filters.counterpartyId : undefined)).data;
    const caseFile = useQuery(filterCaseQuery(guest ? undefined : filters.caseFileId)).data;
    const { createdFrom, createdTo, authorId, unitId, participantId, counterpartyId, caseFileId, origin, tags = [] } = filters;

    const from = formatDay(createdFrom);
    const to = formatDay(createdTo);
    const authorName = author?.fullName ?? "…";
    const unitName = units.data?.find((unit) => unit.id === unitId)?.name ?? "…";
    const participantName = participant?.fullName ?? "…";
    const counterpartyName = counterparty?.name ?? "…";
    const caseName = caseFile ? `${caseFile.index} (${caseFile.year})` : "…";
    const chips = [
        createdFrom && { key: "from", label: t`Створено від ${from}` },
        createdTo && { key: "to", label: t`Створено до ${to}` },
        authorId && { key: "author", label: t`Автор: ${authorName}` },
        unitId && { key: "unit", label: t`Підрозділ: ${unitName}` },
        participantId && { key: "participant", label: t`У маршруті: ${participantName}` },
        counterpartyId && { key: "counterparty", label: t`Контрагент: ${counterpartyName}` },
        origin && { key: "origin", label: origin === "Imported" ? t`Імпортовані` : t`Створені в кабінеті` },
        caseFileId && { key: "case", label: t`Справа: ${caseName}` },
    ].filter((chip) => typeof chip === "object");
    const tagChips = tags.map((tag) => ({ tag, label: t`Тег: ${tag}` }));
    const count = chips.length + tags.length;

    return (
        <>
            <div className={styles.bar}>
                <Button
                    variant="secondary"
                    size="sm"
                    icon={SlidersHorizontal}
                    aria-expanded={open}
                    aria-controls={panel}
                    onClick={() => setOpen(!open)}
                >
                    {count > 0 ? t`Більше фільтрів (${count})` : t`Більше фільтрів`}
                </Button>
                {!guest && <RegisterExport filters={filters} />}
            </div>

            <div id={panel} hidden={!open}>
                {open && (
                    <div className={styles.panel}>
                        <Field label={t`Створено від`}>
                            {(ids) => (
                                <DatePicker
                                    {...ids}
                                    value={createdFrom ?? ""}
                                    max={createdTo}
                                    onChange={(value) => onFilter("from", value)}
                                />
                            )}
                        </Field>
                        <Field label={t`Створено до`}>
                            {(ids) => (
                                <DatePicker
                                    {...ids}
                                    value={createdTo ?? ""}
                                    min={createdFrom}
                                    onChange={(value) => onFilter("to", value)}
                                />
                            )}
                        </Field>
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
                        {!guest && (
                            <>
                                <Field label={t`Підрозділ`} hint={t`Разом із підпорядкованими`}>
                                    {(ids) => (
                                        <Select
                                            {...ids}
                                            value={unitId ?? ""}
                                            onChange={(value) => onFilter("unit", value)}
                                            options={[
                                                { value: "", label: t`Усі підрозділи` },
                                                ...(units.data ?? []).map((unit) => ({
                                                    value: unit.id,
                                                    label: unit.name,
                                                    depth: unit.depth,
                                                })),
                                            ]}
                                        />
                                    )}
                                </Field>
                                <PersonFilter
                                    label={t`Автор`}
                                    searchText={t`Автор: прізвище`}
                                    person={authorId ? author : null}
                                    onPerson={(id) => onFilter("author", id)}
                                />
                                <PersonFilter
                                    label={t`Людина в маршруті`}
                                    searchText={t`Людина в маршруті: прізвище`}
                                    person={participantId ? participant : null}
                                    onPerson={(id) => onFilter("participant", id)}
                                />
                                {readsCounterparties && <CounterpartyFilter onCounterparty={(id) => onFilter("counterparty", id)} />}
                                <CaseFilter onCase={(id) => onFilter("case", id)} />
                                <TagsField
                                    label={t`Теги`}
                                    hint={t`Документи, які мають усі вказані теги`}
                                    tags={tags}
                                    onChange={onTags}
                                />
                            </>
                        )}
                    </div>
                )}
            </div>

            {count > 0 && (
                <ul className={styles.chips} aria-label={t`Увімкнені фільтри`}>
                    {chips.map((chip) => {
                        const { key, label } = chip;
                        return (
                            <li key={key}>
                                <button
                                    type="button"
                                    className={styles.chip}
                                    aria-label={t`Прибрати фільтр: ${label}`}
                                    onClick={() => onFilter(key, "")}
                                >
                                    {label}
                                    <X aria-hidden="true" />
                                </button>
                            </li>
                        );
                    })}
                    {tagChips.map(({ tag, label }) => (
                        <li key={`tag-${tag}`}>
                            <button
                                type="button"
                                className={styles.chip}
                                aria-label={t`Прибрати фільтр: ${label}`}
                                onClick={() => onTags(tags.filter((item) => item !== tag))}
                            >
                                {label}
                                <X aria-hidden="true" />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </>
    );
}
