import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { CaseFileListItemDto } from "@/shared/api/schema";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { caseOptionsQuery } from "@/features/documents/api/caseFilingApi";
import styles from "./CaseSearch.module.css";

/**
 * Props of {@link CaseSearch}.
 */
export interface CaseSearchProps {
    /** Whether a document is being put into a case: only open cases the person keeps, listed before anything is typed. */
    readonly filing?: boolean;
    /** The chosen case, marked in the list. */
    readonly chosenId?: string | undefined;
    /** Called with the case the person chose. */
    readonly onPick: (caseFile: CaseFileListItemDto) => void;
}

/**
 * Finds a case of the nomenclature by a part of its index or title.
 * @param props The props.
 * @returns The search with what it found.
 */
export function CaseSearch({ filing = false, chosenId, onPick }: CaseSearchProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const looks = filing || term !== "";
    const found = useQuery(caseOptionsQuery(term, filing, looks));
    const items = looks ? found.data?.items : undefined;

    /**
     * What an empty answer means.
     * @returns The words.
     */
    function nothing(): string {
        return filing && term === ""
            ? t`Відкритих справ, які Ви ведете, немає. Спершу додайте справу до номенклатури.`
            : t`Справ не знайдено`;
    }

    return (
        <>
            <Field label={t`Справа`}>
                {(ids) => <SearchInput id={ids.id} labelled value={term} placeholder={t`Індекс або заголовок`} onSearch={setTerm} />}
            </Field>
            {items?.length === 0 && (
                <p className={styles.nothing} role="status">
                    {nothing()}
                </p>
            )}
            {items !== undefined && items.length > 0 && (
                <ul className={styles.results} aria-label={t`Знайдені справи`}>
                    {items.map((item) => (
                        <li key={item.id}>
                            <button
                                type="button"
                                aria-pressed={filing ? item.id === chosenId : undefined}
                                onClick={() => {
                                    onPick(item);
                                    if (!filing) {
                                        setTerm("");
                                    }
                                }}
                            >
                                <span>{item.title}</span>
                                <small>{`${item.index} (${item.year}) · ${item.unitName}`}</small>
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </>
    );
}
