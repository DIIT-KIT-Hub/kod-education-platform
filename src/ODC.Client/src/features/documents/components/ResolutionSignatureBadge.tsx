import { useLingui } from "@lingui/react/macro";
import { FileWarning, Signature } from "lucide-react";
import { Badge } from "@/shared/ui/Badge";

/**
 * Props of {@link ResolutionSignatureBadge}.
 */
export interface ResolutionSignatureBadgeProps {
    /** Whether the author has signed the resolution. */
    readonly isSigned: boolean;
    /** Whether it has changed since the last signature. */
    readonly isChanged: boolean;
}

/**
 * Whether the author's signature stands under the resolution as it is now.
 * @param props The props.
 * @returns The badge; nothing for one nobody signed.
 */
export function ResolutionSignatureBadge({ isSigned, isChanged }: ResolutionSignatureBadgeProps) {
    const { t } = useLingui();
    if (!isSigned) {
        return null;
    }

    return isChanged ? (
        <Badge tone="warning" icon={FileWarning}>
            {t`Змінено після підпису`}
        </Badge>
    ) : (
        <Badge tone="outline" icon={Signature}>
            {t`Підписано автором`}
        </Badge>
    );
}
