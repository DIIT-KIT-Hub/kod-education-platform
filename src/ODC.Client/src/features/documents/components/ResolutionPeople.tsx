import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import type { ResolutionPart, ResolutionPersonDto, UserLookupItemDto } from "@/shared/api/schema";
import { resolutionPartNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { PersonName } from "@/shared/ui/PersonName";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { Select } from "@/shared/ui/Select";
import { maxAssignees, resolutionPeopleQuery } from "@/features/documents/api/resolutionsApi";
import styles from "./Resolutions.module.css";

/** The parts in the order of the choice. */
const parts: readonly ResolutionPart[] = ["Responsible", "CoExecutor", "ForInformation"];

/**
 * A person of a resolution with what is asked of them.
 */
export interface ChosenPerson {
    /** The account. */
    readonly id: string;
    /** The full name. */
    readonly fullName: string;
    /** The profile photo. */
    readonly photoId: string | null;
    /** The position, if it is known. */
    readonly position: string | null;
    /** The part. */
    readonly part: ResolutionPart;
    /** Whether the person has reported already: they stay as they are. */
    readonly settled?: boolean;
}

/**
 * The people as the server takes them.
 * @param people The chosen people.
 * @returns The request's people.
 */
export function toRequest(people: readonly ChosenPerson[]): ResolutionPersonDto[] {
    return people.map(({ id, part }) => ({ userId: id, part }));
}

/**
 * Gives a person another part. There is one responsible person, so the former one becomes a co-executor.
 * @param people The chosen people.
 * @param id The person.
 * @param part The part.
 * @returns The people from now on.
 */
function withPart(people: readonly ChosenPerson[], id: string, part: ResolutionPart): ChosenPerson[] {
    return people.map((person) => {
        if (person.id === id) {
            return { ...person, part };
        }

        return part === "Responsible" && person.part === "Responsible" ? { ...person, part: "CoExecutor" } : person;
    });
}

/**
 * Props of {@link ResolutionPeople}.
 */
export interface ResolutionPeopleProps {
    /** The chosen people. */
    readonly people: readonly ChosenPerson[];
    /** Called with the people from now on. */
    readonly onChange: (people: ChosenPerson[]) => void;
    /** Who gives the resolution: they cannot be asked by themselves. */
    readonly authorId: string;
    /** What is wrong with the choice. */
    readonly error?: string | undefined;
}

/**
 * The people of a resolution: a search that adds them, and what is asked of each. The first one added is responsible.
 * @param props The props.
 * @returns The field and the list.
 */
export function ResolutionPeople({ people, onChange, authorId, error }: ResolutionPeopleProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const found = useQuery(resolutionPeopleQuery(term));
    // Somebody who has reported keeps their part, so nobody else becomes responsible instead of them.
    const fixed = people.some((person) => person.settled && person.part === "Responsible");

    /**
     * Adds a found person.
     * @param person The person.
     */
    function add(person: UserLookupItemDto | null): void {
        if (person) {
            const part = people.some((item) => item.part === "Responsible") ? "CoExecutor" : "Responsible";
            const { id, fullName, photoId, position } = person;
            onChange([...people, { id, fullName, photoId, position, part }]);
        }
    }

    return (
        <>
            {people.length >= maxAssignees ? (
                <>
                    <p
                        className={[layout.textSm, layout.muted].join(" ")}
                    >{t`У дорученні вже найбільша кількість людей: ${maxAssignees}.`}</p>
                    {/* The search, which shows what is wrong, is gone. */}
                    {error && <Alert tone="danger">{error}</Alert>}
                </>
            ) : (
                <PersonSearch
                    label={t`Виконавці`}
                    hint={t`Перша додана людина стане відповідальною. Роль кожного можна змінити.`}
                    required
                    error={error}
                    term={term}
                    onTerm={setTerm}
                    found={found.data?.filter((person) => person.id !== authorId && !people.some((item) => item.id === person.id))}
                    onPerson={add}
                />
            )}
            {people.length > 0 && (
                <ul className={styles.chosen} aria-label={t`Виконавці доручення`}>
                    {people.map((person) => {
                        const { fullName } = person;
                        return (
                            <li key={person.id} className={styles.chosenPerson}>
                                <span className={styles.chosenName}>
                                    <PersonName name={fullName} photoId={person.photoId} meta={person.position ?? undefined} />
                                </span>
                                <Select
                                    compact
                                    aria-label={t`Роль у дорученні: ${fullName}`}
                                    value={person.part}
                                    disabled={person.settled === true}
                                    onChange={(value) => onChange(withPart(people, person.id, value as ResolutionPart))}
                                    options={parts.map((part) => ({
                                        value: part,
                                        label: t(resolutionPartNames[part]),
                                        disabled: part === "Responsible" && fixed,
                                    }))}
                                />
                                <Button
                                    variant="ghost"
                                    size="sm"
                                    iconOnly
                                    icon={X}
                                    disabled={person.settled}
                                    onClick={() => onChange(people.filter((item) => item.id !== person.id))}
                                >
                                    {t`Прибрати з доручення: ${fullName}`}
                                </Button>
                            </li>
                        );
                    })}
                </ul>
            )}
        </>
    );
}
