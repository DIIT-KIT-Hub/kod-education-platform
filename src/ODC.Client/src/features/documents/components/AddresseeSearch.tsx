import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { RouteAddresseeDto } from "@/shared/api/schema";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { routeAddresseesQuery } from "@/features/documents/api/signerGroupsApi";
import { isAddressee } from "@/features/documents/lib/addressees";
import { addresseeAsPerson } from "@/features/documents/lib/route";
import { AddresseeName } from "./AddresseeMark";
import styles from "./RouteField.module.css";

/**
 * Props of {@link AddresseeSearch}.
 */
export interface AddresseeSearchProps {
    /** What already stands on the route, by the identifiers of its members. */
    readonly taken: readonly string[];
    /** Called with the chosen position or group. */
    readonly onAdd: (addressee: RouteAddresseeDto) => void;
}

/**
 * Finds a position or a group a step is addressed to: whoever holds it when the document reaches the step acts.
 * @param props The props.
 * @returns The search with what it found.
 */
export function AddresseeSearch({ taken, onAdd }: AddresseeSearchProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const { data } = useQuery(routeAddresseesQuery(term));
    const found = data?.filter((addressee) => !taken.includes(addresseeAsPerson(addressee).id));

    return (
        <>
            <Field
                label={t`Знайти посаду або групу`}
                hint={t`Можна шукати й за назвою підрозділу. Хто саме діятиме, стане відомо, коли документ дійде до етапу.`}
            >
                {(ids) => <SearchInput {...ids} labelled value={term} placeholder={t`Назва`} onSearch={setTerm} />}
            </Field>
            {term.length >= 2 && found?.length === 0 && (
                <p className={styles.noResults} role="status">
                    {data?.length ? t`Усе знайдене вже додано до маршруту` : t`Нічого не знайдено`}
                </p>
            )}
            {term.length >= 2 && found && found.length > 0 && (
                <ul className={styles.results}>
                    {found.map((addressee) => (
                        <li key={addresseeAsPerson(addressee).id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onAdd(addressee);
                                    setTerm("");
                                }}
                            >
                                {isAddressee(addressee.kind) && <AddresseeName kind={addressee.kind} name={addressee.name} />}
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </>
    );
}
