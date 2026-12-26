import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { SlidersHorizontal, X } from "lucide-react";
import { useId, useState } from "react";
import type { UserLookupItemDto } from "@/shared/api/schema";
import { contractPeopleQuery, contractUnitsQuery } from "@/shared/contracts/contractsApi";
import { contractCurrencies, formatMoney, parseAmount } from "@/shared/contracts/contractTerms";
import { disagreementFilterNames } from "@/shared/contracts/disagreements";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { filterCounterpartyQuery, type ContractFilters as Filters } from "@/features/contracts/api/contractsRegisterApi";
import { ContractExport } from "./ContractExport";
import { DisagreementFilter } from "./DisagreementFilter";
import { CounterpartyFilter } from "./CounterpartyFilter";
import styles from "./ContractFilters.module.css";

/**
 * Props of {@link ContractFilters}.
 */
export interface ContractFiltersProps {
    /** The filters of the register. */
    readonly filters: Filters;
    /** The name of the person the register is narrowed to, when a shown row tells it. */
    readonly responsibleName: string | undefined;
    /** Changes a filter (a parameter of the view state; an empty value takes it off). */
    readonly onFilter: (key: string, value: string) => void;
}

/**
 * The further filters of the contracts — the counterparty, who keeps them, the amount —, the ones that are on, and the export
 * of what the register shows. The counterparties are offered to whoever may read their directory.
 * @param props The props.
 * @returns The row, the panel and the chips.
 */
export function ContractFilters({ filters, responsibleName, onFilter }: ContractFiltersProps) {
    const { t } = useLingui();
    const panel = useId();
    const user = useCurrentUser();
    const [open, setOpen] = useState(false);
    const [term, setTerm] = useState("");
    const [picked, setPicked] = useState<UserLookupItemDto | null>(null);
    const readsCounterparties = hasPermission(user, Permissions.documentsCreate) || hasPermission(user, Permissions.counterpartiesManage);
    const { counterpartyId, responsibleId, unitId, amountFrom, amountTo, currency, disagreements } = filters;
    const people = useQuery(contractPeopleQuery(term));
    const units = useQuery({ ...contractUnitsQuery, enabled: open || unitId !== undefined });
    const counterparty = useQuery(filterCounterpartyQuery(readsCounterparties ? counterpartyId : undefined)).data;

    const counterpartyName = counterparty?.name ?? "…";
    const personName =
        (responsibleId === user.id ? user.fullName : picked?.id === responsibleId ? picked?.fullName : undefined) ?? responsibleName ?? "…";
    const unitName = units.data?.find((unit) => unit.id === unitId)?.name ?? "…";
    const from = amountFrom === undefined ? "" : formatMoney(amountFrom, null);
    const to = amountTo === undefined ? "" : formatMoney(amountTo, null);
    const chips = [
        counterpartyId && { key: "counterparty", label: t`Контрагент: ${counterpartyName}` },
        responsibleId && { key: "responsible", label: t`Відповідальна особа: ${personName}` },
        unitId && { key: "unit", label: t`Підрозділ: ${unitName}` },
        amountFrom !== undefined && { key: "from", label: t`Сума від ${from}` },
        amountTo !== undefined && { key: "to", label: t`Сума до ${to}` },
        currency && { key: "currency", label: t`Валюта: ${currency}` },
        disagreements && { key: "disagreements", label: t(disagreementFilterNames[disagreements]) },
    ].filter((chip) => typeof chip === "object");
    const count = chips.length;
    // A currency off the list comes from an address: it stays on offer while it is chosen.
    const currencies =
        currency && !contractCurrencies.some((code) => code === currency) ? [...contractCurrencies, currency] : contractCurrencies;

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
                <ContractExport filters={filters} />
            </div>

            <div id={panel} hidden={!open}>
                {open && (
                    <div className={styles.panel}>
                        {readsCounterparties && <CounterpartyFilter onCounterparty={(id) => onFilter("counterparty", id)} />}
                        <PersonSearch
                            label={t`Відповідальна особа`}
                            term={term}
                            onTerm={setTerm}
                            found={people.data}
                            person={null}
                            onPerson={(person) => {
                                setPicked(person);
                                onFilter("responsible", person?.id ?? "");
                            }}
                        />
                        <Field label={t`Підрозділ`}>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    value={unitId ?? ""}
                                    onChange={(value) => onFilter("unit", value)}
                                    options={[
                                        { value: "", label: t`Усі підрозділи` },
                                        ...(units.data ?? []).map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
                                    ]}
                                />
                            )}
                        </Field>
                        <DisagreementFilter value={disagreements} onChoose={(value) => onFilter("disagreements", value)} />
                        <AmountFilter label={t`Сума від`} value={amountFrom} onAmount={(value) => onFilter("from", value)} />
                        <AmountFilter label={t`Сума до`} value={amountTo} onAmount={(value) => onFilter("to", value)} />
                        <Field label={t`Валюта`}>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    value={currency ?? ""}
                                    onChange={(value) => onFilter("currency", value)}
                                    options={[
                                        { value: "", label: t`Усі валюти` },
                                        ...currencies.map((code) => ({ value: code, label: code })),
                                    ]}
                                />
                            )}
                        </Field>
                    </div>
                )}
            </div>

            {count > 0 && (
                <ul className={styles.chips} aria-label={t`Увімкнені фільтри`}>
                    {chips.map(({ key, label }) => (
                        <li key={key}>
                            <button
                                type="button"
                                className={styles.chip}
                                aria-label={t`Прибрати фільтр «${label}»`}
                                onClick={() => onFilter(key, "")}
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
