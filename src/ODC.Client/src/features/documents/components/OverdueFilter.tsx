import { useLingui } from "@lingui/react/macro";
import { TriangleAlert } from "lucide-react";
import { Button } from "@/shared/ui/Button";

/**
 * Props of {@link OverdueFilter}.
 */
export interface OverdueFilterProps {
    /** Whether only the overdue documents are shown. */
    readonly on: boolean;
    /** Turns the filter on or off. */
    readonly onChange: (on: boolean) => void;
}

/**
 * The switch of the register that leaves only the documents somebody is late with.
 * @param props The props.
 * @returns The button.
 */
export function OverdueFilter({ on, onChange }: OverdueFilterProps) {
    const { t } = useLingui();
    return (
        <Button variant={on ? "primary" : "secondary"} size="sm" icon={TriangleAlert} aria-pressed={on} onClick={() => onChange(!on)}>
            {t`Прострочені`}
        </Button>
    );
}
