import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";
import type { UserLookupItemDto } from "@/shared/api/schema";
import { contractPeopleQuery, contractUnitsQuery } from "@/shared/contracts/contractsApi";
import { contractCurrencies, formatMoney, parseAmount } from "@/shared/contracts/contractTerms";
import { disagreementFilterNames } from "@/shared/contracts/disagreements";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Field } from "@/shared/ui/Field";
import { FilterBar, FilterGroup } from "@/shared/ui/FilterBar";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { exportContracts, filterCounterpartyQuery, type ContractFilters as Filters } from "@/features/contracts/api/contractsRegisterApi";
import { DisagreementFilter } from "./DisagreementFilter";
import { CounterpartyFilter } from "./CounterpartyFilter";

/**
 * Props of {@link ContractFilters}.
 */
export interface ContractFiltersProps {
    /** The search field of the row. */
    readonly search: ReactNode;
    /** The filters people change most, in the row. */
    readonly quick: ReactNode;
    /** The filters of the register. */
    readonly filters: Filters;
    /** The name of the person the register is narrowed to, when a shown row tells it. */
    readonly responsibleName: string | undefined;
    /** Whether anything narrows the register, the search and the filters of the row too. */
    readonly filtered: boolean;
    /** How many contracts were found. */
    readonly found: number | undefined;
    /** Changes a filter (a parameter of the view state; an empty value takes it off). */
    readonly onFilter: (key: string, value: string) => void;
    /** Takes the search and every filter off. */
    readonly onReset: () => void;
}

/**
 * The toolbar of the contracts: the row of the page, the further filters in groups — the contract, its amount, who keeps it —,
 * the ones that are on, and the export of what the register shows. The counterparties are offered to whoever may read their
 * directory.
 * @param props The props.
 * @returns The toolbar.
 */
export function ContractFilters({ search, quick, filters, responsibleName, filtered, found, onFilter, onReset }: ContractFiltersProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [picked, setPicked] = useState<UserLookupItemDto | null>(null);
    const readsCounterparties = hasPermission(user, Permissions.documentsCreate) || hasPermission(user, Permissions.counterpartiesManage);
    const { counterpartyId, responsibleId, unitId, amountFrom, amountTo, currency, disagreements } = filters;
    // The names of the chips; the panel, which is mounted only while it is open, reads the units for its list itself.
    const units = useQuery({ ...contractUnitsQuery, enabled: unitId !== undefined });
    const counterparty = useQuery(filterCounterpartyQuery(readsCounterparties ? counterpartyId : undefined)).data;

    const counterpartyName = counterparty?.name ?? "…";
    const personName =
        (responsibleId === user.id ? user.fullName : picked?.id === responsibleId ? picked?.fullName : undefined) ?? responsibleName ?? "…";
    const unitName = units.data?.find((unit) => unit.id === unitId)?.name ?? "…";
    const from = amountFrom === undefined ? "" : formatMoney(amountFrom, null);
    const to = amountTo === undefined ? "" : formatMoney(amountTo, null);
    const applied = [
        counterpartyId && { key: "counterparty", label: t`Контрагент: ${counterpartyName}` },
        disagreements && { key: "disagreements", label: t(disagreementFilterNames[disagreements]) },
        amountFrom !== undefined && { key: "from", label: t`Сума від: ${from}` },
        amountTo !== undefined && { key: "to", label: t`Сума до: ${to}` },
        currency && { key: "currency", label: t`Валюта: ${currency}` },
        responsibleId && { key: "responsible", label: t`Відповідальна особа: ${personName}` },
        unitId && { key: "unit", label: t`Підрозділ: ${unitName}` },
    ]
        .filter((chip) => typeof chip === "object")
        .map((chip) => ({ ...chip, onRemove: () => onFilter(chip.key, "") }));
    // A currency off the list comes from an address: it stays on offer while it is chosen.
    const currencies =
        currency && !contractCurrencies.some((code) => code === currency) ? [...contractCurrencies, currency] : contractCurrencies;

    return (
        <FilterBar
            search={search}
            quick={quick}
            actions={<ExportButton run={(format) => exportContracts(filters, format)} />}
            applied={applied}
            filtered={filtered}
            onReset={onReset}
            found={found}
        >
            <FilterGroup title={t`Договір`}>
                {readsCounterparties && <CounterpartyFilter onCounterparty={(id) => onFilter("counterparty", id)} />}
                <DisagreementFilter value={disagreements} onChoose={(value) => onFilter("disagreements", value)} />
            </FilterGroup>
            <FilterGroup title={t`Сума`}>
                <AmountFilter label={t`Сума від`} value={amountFrom} onAmount={(value) => onFilter("from", value)} />
                <AmountFilter label={t`Сума до`} value={amountTo} onAmount={(value) => onFilter("to", value)} />
                <Field label={t`Валюта`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={currency ?? ""}
                            onChange={(value) => onFilter("currency", value)}
                            options={[{ value: "", label: t`Усі валюти` }, ...currencies.map((code) => ({ value: code, label: code }))]}
                        />
                    )}
                </Field>
            </FilterGroup>
            <FilterGroup title={t`Люди й підрозділи`}>
                <ResponsibleFilter
                    onPerson={(person) => {
                        setPicked(person);
                        onFilter("responsible", person?.id ?? "");
                    }}
                />
                <UnitFilter value={unitId} onUnit={(value) => onFilter("unit", value)} />
            </FilterGroup>
        </FilterBar>
    );
}

/**
 * Chooses who keeps the contracts; the chip under the row names the person and takes the filter off.
 * @param props Called with the chosen person.
 * @returns The field.
 */
function ResponsibleFilter({ onPerson }: { readonly onPerson: (person: UserLookupItemDto | null) => void }) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const people = useQuery(contractPeopleQuery(term));
    return (
        <PersonSearch label={t`Відповідальна особа`} term={term} onTerm={setTerm} found={people.data} person={null} onPerson={onPerson} />
    );
}

/**
 * Props of {@link UnitFilter}.
 */
interface UnitFilterProps {
    /** The unit the register is narrowed to. */
    readonly value: string | undefined;
    /** Called with the unit as a parameter of the view; an empty text takes the filter off. */
    readonly onUnit: (value: string) => void;
}

/**
 * Chooses the unit that keeps the contracts. Its list is read once the panel is open.
 * @param props The props.
 * @returns The field.
 */
function UnitFilter({ value, onUnit }: UnitFilterProps) {
    const { t } = useLingui();
    const units = useQuery(contractUnitsQuery);
    return (
        <Field label={t`Підрозділ`}>
            {(ids) => (
                <Select
                    {...ids}
                    value={value ?? ""}
                    onChange={onUnit}
                    options={[
                        { value: "", label: t`Усі підрозділи` },
                        ...(units.data ?? []).map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                    ]}
                />
            )}
        </Field>
    );
}

/**
 * Props of {@link AmountFilter}.
 */
interface AmountFilterProps {
    /** The label. */
    readonly label: string;
    /** The amount the register is narrowed to. */
    readonly value: number | undefined;
    /** Called with the amount as a parameter of the view; an empty text takes the filter off. */
    readonly onAmount: (value: string) => void;
}

/**
 * An amount that narrows the register once it is typed whole: on Enter or as the field loses the focus.
 * @param props The props.
 * @returns The field.
 */
function AmountFilter({ label, value, onAmount }: AmountFilterProps) {
    const { t } = useLingui();
    const typed = value === undefined ? "" : String(value).replace(".", ",");
    const [text, setText] = useState(typed);
    const [shown, setShown] = useState(typed);
    // The filter changed (taken off by its chip, the back button): show it. The field stays the same and keeps the focus.
    if (typed !== shown) {
        setShown(typed);
        setText(typed);
    }

    const amount = parseAmount(text);

    /**
     * Narrows the register to the typed amount, unless it is no amount or the same one.
     */
    function apply(): void {
        if (amount !== undefined && amount !== (value ?? null)) {
            onAmount(amount === null ? "" : String(amount));
        }
    }

    return (
        <Field label={label} error={amount === undefined ? t`Вкажіть суму числом.` : undefined}>
            {(ids) => (
                <TextInput
                    {...ids}
                    inputMode="decimal"
                    autoComplete="off"
                    maxLength={24}
                    value={text}
                    onChange={(event) => setText(event.target.value)}
                    onBlur={apply}
                    onKeyDown={(event) => {
                        if (event.key === "Enter") {
                            apply();
                        }
                    }}
                />
            )}
        </Field>
    );
}
