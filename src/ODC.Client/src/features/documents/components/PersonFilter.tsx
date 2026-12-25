import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import type { DocumentPersonDto } from "@/shared/api/schema";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { filterPeopleQuery } from "@/features/documents/api/documentCardApi";
import styles from "./RegisterFilters.module.css";
import picker from "./RouteField.module.css";

/**
 * Props of {@link PersonFilter}.
 */
export interface PersonFilterProps {
    /** What the person is in the documents looked for. */
    readonly label: string;
    /** What to type, also the accessible name of the search: it begins with the label. */
    readonly searchText: string;
    /** The chosen person (undefined while their name is being read or cannot be). */
    readonly person: DocumentPersonDto | null | undefined;
    /** Called with the chosen person's identifier, or an empty string to look at everybody's documents. */
    readonly onPerson: (id: string) => void;
}

/**
 * Chooses one person of the register: a search among the authors and participants of the documents the user sees.
 * @param props The props.
 * @returns The field.
 */
export function PersonFilter({ label, searchText, person, onPerson }: PersonFilterProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const found = useQuery(filterPeopleQuery(term));
    const name = person?.fullName ?? "";

    return (
        <div className={styles.person}>
            <Field label={label}>{(ids) => <SearchInput id={ids.id} value={term} placeholder={searchText} onSearch={setTerm} />}</Field>
            {person && !term && (
                <div className={styles.chosen}>
                    <span className={styles.chosenBody}>
                        <PersonName name={person.fullName} photoId={person.photoId} meta={person.position} />
                    </span>
                    <Button variant="ghost" size="sm" iconOnly icon={X} onClick={() => onPerson("")}>
                        {t`Прибрати: ${name}`}
                    </Button>
                </div>
            )}
            {term.length >= 2 && found.data?.length === 0 && (
                <p className={picker.noResults} role="status">
                    {t`Нікого не знайдено`}
                </p>
            )}
            {term.length >= 2 && found.data && found.data.length > 0 && (
                <ul className={picker.results}>
                    {found.data.map((candidate) => (
                        <li key={candidate.id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onPerson(candidate.id);
                                    setTerm("");
                                }}
                            >
                                <PersonName name={candidate.fullName} photoId={candidate.photoId} meta={candidate.position} />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}
