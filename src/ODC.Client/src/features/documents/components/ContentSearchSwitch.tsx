import { useLingui } from "@lingui/react/macro";
import { TextSearch } from "lucide-react";
import { Button } from "@/shared/ui/Button";

/**
 * Props of {@link ContentSearchSwitch}.
 */
export interface ContentSearchSwitchProps {
    /** Whether the texts are searched. */
    readonly on: boolean;
    /** Turns it on or off. */
    readonly onChange: (on: boolean) => void;
}

/**
 * The switch of the register that looks for the words in the texts of the documents too, not only in titles and numbers. It
 * stands right after the search it belongs to; the tooltip says the whole of it.
 * @param props The props.
 * @returns The button.
 */
export function ContentSearchSwitch({ on, onChange }: ContentSearchSwitchProps) {
    const { t } = useLingui();
    return (
        <Button
            variant="secondary"
            size="sm"
            icon={TextSearch}
            pressed={on}
            title={t`Шукати ще й у тексті документів, а не лише в назві та номері`}
            onClick={() => onChange(!on)}
        >
            {t`Шукати в тексті`}
        </Button>
    );
}
