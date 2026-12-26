import { useLingui } from "@lingui/react/macro";
import { Checkbox } from "@/shared/ui/Checkbox";

/**
 * Props of {@link MyResolutionsFilter}.
 */
export interface MyResolutionsFilterProps {
    /** Whether only the documents with the user's own open resolutions are shown. */
    readonly on: boolean;
    /** Turns the filter on or off. */
    readonly onChange: (on: boolean) => void;
}

/**
 * The switch of the register that leaves only the documents with a resolution that waits for the user's report.
 * @param props The props.
 * @returns The check box.
 */
export function MyResolutionsFilter({ on, onChange }: MyResolutionsFilterProps) {
    const { t } = useLingui();
    return (
        <Checkbox checked={on} onChange={(event) => onChange(event.target.checked)}>
            {t`З моїми дорученнями`}
        </Checkbox>
    );
}
