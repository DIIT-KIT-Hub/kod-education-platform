import { CaseSearch } from "./CaseSearch";
import styles from "./RegisterFilters.module.css";

/**
 * Props of {@link CaseFilter}.
 */
export interface CaseFilterProps {
    /** Called with the identifier of the chosen case. */
    readonly onCase: (id: string) => void;
}

/**
 * Chooses the case whose documents the register shows; the chip under the filters names it and takes it off.
 * @param props The props.
 * @returns The field.
 */
export function CaseFilter({ onCase }: CaseFilterProps) {
    return (
        <div className={styles.person}>
            <CaseSearch onPick={({ id }) => onCase(id)} />
        </div>
    );
}
