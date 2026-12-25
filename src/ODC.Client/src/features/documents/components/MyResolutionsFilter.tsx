import { useLingui } from "@lingui/react/macro";
import { ClipboardList } from "lucide-react";
import { Button } from "@/shared/ui/Button";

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
 * @returns The button.
 */
export function MyResolutionsFilter({ on, onChange }: MyResolutionsFilterProps) {
    const { t } = useLingui();
    return (
        <Button variant={on ? "primary" : "secondary"} size="sm" icon={ClipboardList} aria-pressed={on} onClick={() => onChange(!on)}>
            {t`З моїми дорученнями`}
        </Button>
    );
}
