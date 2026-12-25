import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { UserLookupItemDto } from "@/shared/api/schema";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { appealPeopleQuery } from "@/features/appeals/api/appealsApi";

/** From how many characters people are looked for (matches PersonSearch). */
const searchFrom = 2;

/**
 * Props of {@link ExecutorField}.
 */
export interface ExecutorFieldProps {
    /** The chosen person. */
    readonly person: UserLookupItemDto | null;
    /** Called with the chosen person, or null when the choice is taken back. */
    readonly onPerson: (person: UserLookupItemDto | null) => void;
}

/**
 * Who carries an appeal out: found by a part of the name among the people of the organization.
 * @param props The props.
 * @returns The field.
 */
export function ExecutorField({ person, onPerson }: ExecutorFieldProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const found = useQuery({ ...appealPeopleQuery(term), enabled: term.length >= searchFrom });
    return (
        <PersonSearch
            label={t`Виконавець`}
            hint={t`Отримає сповіщення та побачить дані заявника. Можна призначити пізніше.`}
            term={term}
            onTerm={setTerm}
            found={found.data}
            person={person}
            onPerson={onPerson}
        />
    );
}
