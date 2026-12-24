import { useLingui } from "@lingui/react/macro";
import { Paperclip } from "lucide-react";
import { Button } from "@/shared/ui/Button";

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
 * @returns The button.
 */
export function AnnexesFilter({ on, onChange }: AnnexesFilterProps) {
    const { t } = useLingui();
    return (
        <Button variant={on ? "primary" : "secondary"} size="sm" icon={Paperclip} aria-pressed={on} onClick={() => onChange(!on)}>
            {t`Показувати додатки окремо`}
        </Button>
    );
}
