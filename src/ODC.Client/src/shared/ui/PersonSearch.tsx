import { useLingui } from "@lingui/react/macro";
import { X } from "lucide-react";
import type { ReactNode, Ref } from "react";
import type { UserLookupItemDto } from "@/shared/api/schema";
import { Button } from "./Button";
import { Field } from "./Field";
import { PersonName } from "./PersonName";
import { SearchInput } from "./SearchInput";
import styles from "./PersonSearch.module.css";

/** From how many characters people are looked for. */
const searchFrom = 2;

/**
 * Props of {@link PersonSearch}.
 */
export interface PersonSearchProps {
    /** The label of the field. */
    readonly label: string;
    /** A line under the field. */
    readonly hint?: ReactNode;
    /** What is wrong with the choice. */
    readonly error?: string | undefined;
    /** Whether somebody must be chosen. */
    readonly required?: boolean;
    /** What is typed. */
    readonly term: string;
    /** Called with the typed text after a short pause. */
    readonly onTerm: (term: string) => void;
    /** Who was found; undefined while it is not known. */
    readonly found: readonly UserLookupItemDto[] | undefined;
    /** The chosen person, shown under the field. */
    readonly person?: UserLookupItemDto | null;
    /** Called with the chosen person, or null when the choice is taken back. */
    readonly onPerson: (person: UserLookupItemDto | null) => void;
    /** The element of the field, to lead the focus to its input. */
    readonly ref?: Ref<HTMLDivElement>;
}

/**
 * Finds a person and shows who is chosen. The caller asks the server: whom one may choose differs from place to place.
 * @param props The props.
 * @returns The field.
 */
export function PersonSearch({ label, hint, error, required, term, onTerm, found, person, onPerson, ref }: PersonSearchProps) {
    const { t } = useLingui();
    const typed = term.length >= searchFrom;
    return (
        <div ref={ref} className={styles.search}>
            <Field label={label} hint={hint} error={error} required={required === true}>
                {(ids) => (
                    <SearchInput id={ids.id} labelled value={term} placeholder={t`Прізвище, ім'я або електронна пошта`} onSearch={onTerm} />
                )}
            </Field>
            {person && !typed && (
                <div className={styles.chosen}>
                    <span className={styles.chosenBody}>
                        <PersonName name={person.fullName} photoId={person.photoId} meta={person.position ?? person.email} />
                    </span>
                    <Button variant="ghost" size="sm" iconOnly icon={X} onClick={() => onPerson(null)}>
                        {t`Прибрати`}
                    </Button>
                </div>
            )}
            {typed && found?.length === 0 && (
                <p className={styles.none} role="status">
                    {t`Нікого не знайдено`}
                </p>
            )}
            {typed && found && found.length > 0 && (
                <ul className={styles.results}>
                    {found.map((candidate) => (
                        <li key={candidate.id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onPerson(candidate);
                                    onTerm("");
                                }}
                            >
                                <PersonName
                                    name={candidate.fullName}
                                    photoId={candidate.photoId}
                                    meta={candidate.position ?? candidate.email}
                                />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}
