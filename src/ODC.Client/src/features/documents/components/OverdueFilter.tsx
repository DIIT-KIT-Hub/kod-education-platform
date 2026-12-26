import { useLingui } from "@lingui/react/macro";
import { TriangleAlert } from "lucide-react";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";

/**
 * Props of {@link OverdueFilter}.
 */
export interface OverdueFilterProps {
    /** Whether only the overdue documents are shown. */
    readonly on: boolean;
    /** Turns the filter on or off. */
    readonly onChange: (on: boolean) => void;
    /** A check box among the fields of the panel instead of the button of the row. */
    readonly inPanel?: boolean;
}

/**
 * The switch of the register that leaves only the documents somebody is late with.
 * @param props The props.
 * @returns The button, or the check box.
 */
export function OverdueFilter({ on, onChange, inPanel }: OverdueFilterProps) {
    const { t } = useLingui();
    if (inPanel) {
        return <Checkbox checked={on} onChange={(event) => onChange(event.target.checked)}>{t`Прострочені`}</Checkbox>;
    }

    return (
        <Button variant="secondary" size="sm" icon={TriangleAlert} pressed={on} onClick={() => onChange(!on)}>
            {t`Прострочені`}
        </Button>
    );
}
