import { useLingui } from "@lingui/react/macro";
import { CounterpartySearch } from "./CounterpartySearch";
import styles from "./RegisterFilters.module.css";

/**
 * Props of {@link CounterpartyFilter}.
 */
export interface CounterpartyFilterProps {
    /** Called with the identifier of the chosen counterparty. */
    readonly onCounterparty: (id: string) => void;
}

/**
 * Chooses the counterparty whose documents the register shows; the chip under the filters names it and takes it off.
 * @param props The props.
 * @returns The field.
 */
export function CounterpartyFilter({ onCounterparty }: CounterpartyFilterProps) {
    const { t } = useLingui();
    return (
        <div className={styles.person}>
            <CounterpartySearch
                label={t`Контрагент`}
                searchText={t`Контрагент: назва або код ЄДРПОУ`}
                onPick={({ id }) => onCounterparty(id)}
            />
        </div>
    );
}
