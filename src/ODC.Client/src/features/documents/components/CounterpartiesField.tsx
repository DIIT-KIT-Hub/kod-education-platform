import { useLingui } from "@lingui/react/macro";
import { X } from "lucide-react";
import { useRef, useState, type ReactNode } from "react";
import type { CounterpartyRefDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { maxDocumentCounterparties } from "@/features/documents/api/documentCounterpartiesApi";
import { CounterpartySearch } from "./CounterpartySearch";
import styles from "./CounterpartiesField.module.css";

/**
 * Props of {@link CounterpartiesField}.
 */
export interface CounterpartiesFieldProps {
    /** The counterparties of the document. */
    readonly counterparties: readonly CounterpartyRefDto[];
    /** Called with the new list. */
    readonly onChange: (counterparties: readonly CounterpartyRefDto[]) => void;
    /** An extra class. */
    readonly className?: string | undefined;
    /** What stands under the search (a proposal from the file). */
    readonly below?: ReactNode;
}

/**
 * Chooses the counterparties of a document from the directory of the organization.
 * @param props The props.
 * @returns The field.
 */
export function CounterpartiesField({ counterparties, onChange, className, below }: CounterpartiesFieldProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const [announced, setAnnounced] = useState("");
    const full = counterparties.length >= maxDocumentCounterparties;

    /**
     * Gives the focus back to the search: the button that was pressed is gone.
     */
    function focusSearch(): void {
        requestAnimationFrame(() => root.current?.querySelector<HTMLInputElement>("input")?.focus());
    }

    /**
     * Adds a counterparty.
     * @param chosen The counterparty.
     */
    function add({ id, name }: CounterpartyRefDto): void {
        onChange([...counterparties, { id, name }]);
        setAnnounced(t`Додано: ${name}`);
        focusSearch();
    }

    /**
     * Takes a counterparty off.
     * @param removed The counterparty.
     */
    function remove({ id, name }: CounterpartyRefDto): void {
        onChange(counterparties.filter((item) => item.id !== id));
        setAnnounced(t`Прибрано: ${name}`);
        focusSearch();
    }

    return (
        <div ref={root} className={[styles.root, className].filter(Boolean).join(" ")}>
            {full ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Додано найбільшу кількість контрагентів: ${maxDocumentCounterparties}.`}
                </p>
            ) : (
                <CounterpartySearch
                    label={t`Контрагенти`}
                    hint={t`З ким пов'язаний документ. Їх обирають із довідника контрагентів організації.`}
                    chosenIds={counterparties.map((item) => item.id)}
                    onPick={add}
                />
            )}
            {below}
            {counterparties.length > 0 && (
                <ul className={styles.chips} aria-label={t`Контрагенти документа`}>
                    {counterparties.map((item) => {
                        const { id, name } = item;
                        return (
                            <li key={id}>
                                <button
                                    type="button"
                                    className={styles.chip}
                                    aria-label={t`Прибрати контрагента: ${name}`}
                                    onClick={() => remove(item)}
                                >
                                    {name}
                                    <X aria-hidden="true" />
                                </button>
                            </li>
                        );
                    })}
                </ul>
            )}
            <span className={layout.visuallyHidden} role="status">
                {announced}
            </span>
        </div>
    );
}
