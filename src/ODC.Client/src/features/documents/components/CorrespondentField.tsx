import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useState, type ReactNode } from "react";
import { counterpartyKindNames } from "@/shared/i18n/display";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { counterpartyOptionsQuery, minCounterpartyTerm } from "@/features/documents/api/documentCounterpartiesApi";
import { maxCorrespondentLength } from "@/features/documents/lib/registration";
import results from "./CounterpartySearch.module.css";
import styles from "./Registration.module.css";

/** How long after the last key the directory is searched, in milliseconds. */
const pause = 250;

/**
 * Who a document came from or goes to.
 */
export interface Correspondent {
    /** The counterparty of the directory, or null for a name written by hand. */
    readonly id: string | null;
    /** The name. */
    readonly name: string;
}

/**
 * Props of {@link CorrespondentField}.
 */
export interface CorrespondentFieldProps {
    /** The label. */
    readonly label: string;
    /** The correspondent. */
    readonly value: Correspondent;
    /** Whether one has to be named. */
    readonly required?: boolean;
    /** What is wrong, if anything. */
    readonly error?: string | undefined;
    /** Called with the correspondent after a change. */
    readonly onChange: (value: Correspondent) => void;
    /** What stands under the field (a proposal from the file). */
    readonly below?: ReactNode;
}

/**
 * The correspondent of a document: a name as it is written on the paper, or a counterparty the directory offers while the
 * name is typed. Changing the name of a chosen one makes it a name written by hand again.
 * @param props The props.
 * @returns The field.
 */
export function CorrespondentField({ label, value, required, error, onChange, below }: CorrespondentFieldProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const typed = value.id === null ? value.name.trim() : "";
    const found = useQuery(counterpartyOptionsQuery(term));
    const offered = typed !== "" && term.length >= minCounterpartyTerm ? (found.data ?? []) : [];

    useEffect(() => {
        const timer = setTimeout(() => setTerm(typed), pause);
        return () => clearTimeout(timer);
    }, [typed]);

    return (
        <div className={[styles.correspondent, styles.full].join(" ")}>
            <Field
                label={label}
                required={required ?? false}
                error={error}
                hint={value.id === null ? t`Введіть назву або оберіть контрагента з довідника.` : t`Обрано з довідника контрагентів.`}
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        value={value.name}
                        maxLength={maxCorrespondentLength}
                        autoComplete="off"
                        onChange={(event) => onChange({ id: null, name: event.target.value })}
                    />
                )}
            </Field>
            {offered.length > 0 && (
                <ul className={results.results} aria-label={t`Знайдені контрагенти`}>
                    {offered.map((item) => (
                        <li key={item.id}>
                            <button type="button" onClick={() => onChange({ id: item.id, name: item.name })}>
                                <span>{item.name}</span>
                                <small>{[t(counterpartyKindNames[item.kind]), item.code].filter(Boolean).join(" · ")}</small>
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {below}
        </div>
    );
}
