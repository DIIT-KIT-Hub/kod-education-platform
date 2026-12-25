import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { counterpartyKindNames } from "@/shared/i18n/display";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { counterpartyOptionsQuery, minCounterpartyTerm } from "@/features/contracts/api/contractsRegisterApi";
import styles from "./ContractFilters.module.css";

/**
 * Props of {@link CounterpartyFilter}.
 */
export interface CounterpartyFilterProps {
    /** Called with the identifier of the chosen counterparty. */
    readonly onCounterparty: (id: string) => void;
}

/**
 * Chooses the counterparty whose contracts the register shows; the chip under the filters names it and takes it off.
 * @param props The props.
 * @returns The field with what it found.
 */
export function CounterpartyFilter({ onCounterparty }: CounterpartyFilterProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const found = useQuery(counterpartyOptionsQuery(term));
    const items = term.length >= minCounterpartyTerm ? found.data : undefined;

    return (
        <div className={styles.search}>
            <Field label={t`Контрагент`}>
                {(ids) => <SearchInput id={ids.id} value={term} placeholder={t`Контрагент: назва або код ЄДРПОУ`} onSearch={setTerm} />}
            </Field>
            {items?.length === 0 && (
                <p className={styles.nothing} role="status">
                    {t`Контрагентів не знайдено`}
                </p>
            )}
            {items && items.length > 0 && (
                <ul className={styles.results} aria-label={t`Знайдені контрагенти`}>
                    {items.map((item) => (
                        <li key={item.id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onCounterparty(item.id);
                                    setTerm("");
                                }}
                            >
                                <span>{item.name}</span>
                                <small>{[t(counterpartyKindNames[item.kind]), item.code].filter(Boolean).join(" · ")}</small>
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}
