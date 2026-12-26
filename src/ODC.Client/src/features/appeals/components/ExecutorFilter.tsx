import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { UserLookupItemDto } from "@/shared/api/schema";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { appealPeopleQuery } from "@/features/appeals/api/appealsApi";

/** From how many characters people are looked for (matches PersonSearch). */
const searchFrom = 2;

/**
 * Props of {@link ExecutorFilter}.
 */
export interface ExecutorFilterProps {
    /** The chosen person (null also while their name is not known). */
    readonly person: UserLookupItemDto | null;
    /** Called with the chosen person, or null to look at everybody's appeals. */
    readonly onPerson: (person: UserLookupItemDto | null) => void;
}

/**
 * Narrows the register to the appeals of one executor, found by a part of the name. The server finds people only for
 * whoever manages the appeals, so nobody else is shown it.
 * @param props The props.
 * @returns The field.
 */
export function ExecutorFilter({ person, onPerson }: ExecutorFilterProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const found = useQuery({ ...appealPeopleQuery(term), enabled: term.length >= searchFrom });
    return <PersonSearch label={t`Виконавець`} term={term} onTerm={setTerm} found={found.data} person={person} onPerson={onPerson} />;
}
