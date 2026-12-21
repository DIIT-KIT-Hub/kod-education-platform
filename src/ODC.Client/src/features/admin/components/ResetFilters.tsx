import { useLingui } from "@lingui/react/macro";
import { X } from "lucide-react";
import { Button } from "@/shared/ui/Button";

/**
 * Props of {@link ResetFilters}.
 */
export interface ResetFiltersProps {
    /** Clears the search and every filter. */
    readonly onReset: () => void;
    /** The quiet look of a toolbar; otherwise the button of an empty list. */
    readonly quiet?: boolean;
}

/**
 * The way out of a list narrowed too far: every filter and the search at once.
 * @param props The props.
 * @returns The button.
 */
export function ResetFilters({ onReset, quiet = false }: ResetFiltersProps) {
    const { t } = useLingui();
    return (
        <Button variant={quiet ? "ghost" : "secondary"} size={quiet ? "sm" : "md"} icon={X} onClick={onReset}>
            {t`Скинути фільтри`}
        </Button>
    );
}
