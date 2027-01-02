import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useRef, useState } from "react";
import type { DealRoomCounterpartyDto } from "@/shared/api/schema";
import { counterpartyKindNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { dealCounterpartiesQuery, minSearch } from "@/features/deals/api/dealsApi";
import { maxDealCounterparties } from "@/features/deals/lib/deals";
import styles from "./deals.module.css";

/**
 * Props of {@link CounterpartiesField}.
 */
export interface CounterpartiesFieldProps {
    /** The chosen counterparties. */
    readonly counterparties: readonly DealRoomCounterpartyDto[];
    /** Called with the new list. */
    readonly onChange: (counterparties: readonly DealRoomCounterpartyDto[]) => void;
}

/**
 * Chooses the counterparties of a deal from the directory of the organization.
 * @param props The props.
 * @returns The field.
 */
export function CounterpartiesField({ counterparties, onChange }: CounterpartiesFieldProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const [term, setTerm] = useState("");
    const [announced, setAnnounced] = useState("");
    const isFull = counterparties.length >= maxDealCounterparties;
    const found = useQuery({ ...dealCounterpartiesQuery(term), enabled: !isFull && term.length >= minSearch });
    const offered = (found.data ?? []).filter((item) => !counterparties.some(({ id }) => id === item.id));
    const searched = term.length >= minSearch && found.data !== undefined;

    /**
     * Takes the new list and gives the focus back to the search: the button that was pressed is gone.
     * @param next The list.
     * @param message What a screen reader is told.
     */
    function change(next: readonly DealRoomCounterpartyDto[], message: string): void {
        onChange(next);
        setAnnounced(message);
        setTerm("");
        requestAnimationFrame(() => root.current?.querySelector<HTMLInputElement>("input")?.focus());
    }

    return (
        <div ref={root} className={layout.stackSm}>
            {isFull ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Додано найбільшу кількість контрагентів: ${maxDealCounterparties}.`}
                </p>
            ) : (
                <Field label={t`Контрагенти`} hint={t`Їх обирають із довідника організації. Гості угоди цього переліку не бачать.`}>
                    {(ids) => <SearchInput {...ids} labelled value={term} placeholder={t`Назва або ЄДРПОУ`} onSearch={setTerm} />}
                </Field>
            )}
            {searched && !isFull && offered.length === 0 && (
                <p className={[layout.textSm, layout.muted].join(" ")} role="status">
                    {found.data?.length === 0 ? t`Контрагентів не знайдено` : t`Усіх знайдених контрагентів уже додано`}
                </p>
            )}
            {searched && !isFull && offered.length > 0 && (
                <ul className={styles.results} aria-label={t`Знайдені контрагенти`}>
                    {offered.map(({ id, name, kind, code }) => (
                        <li key={id}>
                            <button type="button" onClick={() => change([...counterparties, { id, name }], t`Додано: ${name}`)}>
                                <span className={styles.sheetText}>
                                    <span>{name}</span>
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {[t(counterpartyKindNames[kind]), code].filter(Boolean).join(" · ")}
                                    </span>
                                </span>
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {counterparties.length > 0 && (
                <ul className={styles.chips} aria-label={t`Контрагенти угоди`}>
                    {counterparties.map(({ id, name }) => (
                        <li key={id}>
                            <button
                                type="button"
                                className={styles.chip}
                                aria-label={t`Прибрати контрагента: ${name}`}
                                onClick={() =>
                                    change(
                                        counterparties.filter((item) => item.id !== id),
                                        t`Прибрано: ${name}`,
                                    )
                                }
                            >
                                {name}
                                <X aria-hidden="true" />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            <span className={layout.visuallyHidden} role="status">
                {announced}
            </span>
        </div>
    );
}
