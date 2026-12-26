import { useLingui } from "@lingui/react/macro";
import { Checkbox } from "@/shared/ui/Checkbox";

/**
 * Props of {@link AnnexesFilter}.
 */
export interface AnnexesFilterProps {
    /** Whether the annexes are rows of their own. */
    readonly on: boolean;
    /** Turns it on or off. */
    readonly onChange: (on: boolean) => void;
}

/**
 * The switch of the register that shows the annexes of documents as rows of their own.
 * @param props The props.
 * @returns The check box.
 */
export function AnnexesFilter({ on, onChange }: AnnexesFilterProps) {
    const { t } = useLingui();
    return (
        <Checkbox checked={on} onChange={(event) => onChange(event.target.checked)}>
            {t`Показувати додатки окремо`}
        </Checkbox>
    );
}
