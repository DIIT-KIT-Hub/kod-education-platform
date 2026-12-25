import { useLingui } from "@lingui/react/macro";
import { CircleCheck, CircleX, ClipboardPen, Hourglass, PenLine } from "lucide-react";
import type { ResolutionState } from "@/shared/api/schema";
import { Badge } from "@/shared/ui/Badge";

/**
 * Props of {@link ResolutionStateBadge}.
 */
export interface ResolutionStateBadgeProps {
    /** Where the resolution stands. */
    readonly state: ResolutionState;
    /** Whether a report waits for the author's decision. */
    readonly hasReports: boolean;
}

/**
 * Where a resolution stands, as a badge; an open one with a report says that it waits for its author.
 * @param props The props.
 * @returns The badge.
 */
export function ResolutionStateBadge({ state, hasReports }: ResolutionStateBadgeProps) {
    const { t } = useLingui();
    if (state === "Done") {
        return (
            <Badge tone="success" icon={CircleCheck}>
                {t({ message: "Виконано", context: "resolution-state" })}
            </Badge>
        );
    }

    if (state === "Cancelled") {
        return (
            <Badge tone="neutral" icon={CircleX}>
                {t({ message: "Скасовано", context: "resolution-state" })}
            </Badge>
        );
    }

    if (state === "Draft") {
        return (
            <Badge tone="warning" icon={PenLine}>
                {t({ message: "Чекає на підпис", context: "resolution-state" })}
            </Badge>
        );
    }

    return hasReports ? (
        <Badge tone="inverse" icon={ClipboardPen}>
            {t({ message: "Звіт на розгляді", context: "resolution-state" })}
        </Badge>
    ) : (
        <Badge tone="outline" icon={Hourglass}>
            {t({ message: "Виконується", context: "resolution-state" })}
        </Badge>
    );
}
