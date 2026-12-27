import { useLingui } from "@lingui/react/macro";
import { CircleAlert, CircleCheck, CircleQuestionMark } from "lucide-react";
import type { CaptureLevel } from "@/shared/api/schema";
import { Badge } from "@/shared/ui/Badge";
import { captureLevelNames } from "@/features/documents/lib/capture";

/** How each level looks; the words and the icon tell it without the colour. */
const looks = {
    Reliable: { tone: "success", icon: CircleCheck },
    Check: { tone: "warning", icon: CircleAlert },
    Possible: { tone: "outline", icon: CircleQuestionMark },
} as const;

/**
 * How much speaks for a value found in a file, in a word.
 * @param props The level.
 * @returns The badge.
 */
export function CaptureLevelBadge({ level }: { readonly level: CaptureLevel }) {
    const { t } = useLingui();
    const { tone, icon } = looks[level];
    return (
        <Badge tone={tone} icon={icon}>
            {t(captureLevelNames[level])}
        </Badge>
    );
}
