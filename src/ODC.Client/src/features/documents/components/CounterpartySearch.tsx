import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { CounterpartyOptionDto } from "@/shared/api/schema";
import { counterpartyKindNames } from "@/shared/i18n/display";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { counterpartyOptionsQuery, minCounterpartyTerm } from "@/features/documents/api/documentCounterpartiesApi";
import styles from "./CounterpartySearch.module.css";

/**
 * Props of {@link CounterpartySearch}.
 */
export interface CounterpartySearchProps {
    /** The label. */
    readonly label: string;
    /**
     * What to type, then also the accessible name of the search: it begins with the label. Without it the label names the
     * search and the field shows a short prompt.
     */
    readonly searchText?: string;
    /** A hint under the field. */
    readonly hint?: string;
    /** The counterparties chosen already: they are not offered again. */
    readonly chosenIds?: readonly string[];
    /** Called with the counterparty the person chose. */
    readonly onPick: (counterparty: CounterpartyOptionDto) => void;
}

/**
 * Finds a counterparty by a part of its name or its code.
 * @param props The props.
 * @returns The search with what it found.
 */
export function CounterpartySearch({ label, searchText, hint, chosenIds = [], onPick }: CounterpartySearchProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const found = useQuery(counterpartyOptionsQuery(term));
    const searched = term.length >= minCounterpartyTerm && found.data !== undefined;
    const offered = (found.data ?? []).filter((item) => !chosenIds.includes(item.id));

    return (
        <>
            <Field label={label} hint={hint}>
                {(ids) => (
                    <SearchInput
                        {...ids}
                        labelled={searchText === undefined}
                        value={term}
                        placeholder={searchText ?? t`Назва або ЄДРПОУ`}
                        onSearch={setTerm}
                    />
                )}
            </Field>
            {searched && offered.length === 0 && (
                <p className={styles.nothing} role="status">
                    {found.data?.length === 0 ? t`Контрагентів не знайдено` : t`Усіх знайдених контрагентів уже додано`}
                </p>
            )}
            {searched && offered.length > 0 && (
                <ul className={styles.results} aria-label={t`Знайдені контрагенти`}>
                    {offered.map((item) => (
                        <li key={item.id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onPick(item);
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
        </>
    );
}
