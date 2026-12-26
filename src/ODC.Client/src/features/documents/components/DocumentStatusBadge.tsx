import { useLingui } from "@lingui/react/macro";
import { Archive, BadgeCheck, CircleX, FileX2, Hourglass, Pencil, Stamp, type LucideIcon } from "lucide-react";
import type { DocumentStatus } from "@/shared/api/schema";
import { documentStatusNames } from "@/shared/i18n/display";
import { Badge, type BadgeTone } from "@/shared/ui/Badge";

/**
 * The look of each state: a finished document is quiet, what was declined or annulled warns. The filled look is left to
 * what waits for the person.
 */
const looks: Record<DocumentStatus, { readonly tone: BadgeTone; readonly icon: LucideIcon }> = {
    Draft: { tone: "dashed", icon: Pencil },
    InSigning: { tone: "outline", icon: Hourglass },
    Signed: { tone: "success", icon: BadgeCheck },
    Rejected: { tone: "danger", icon: CircleX },
    Archived: { tone: "neutral", icon: Archive },
    Approved: { tone: "success", icon: Stamp },
    Annulled: { tone: "danger", icon: FileX2 },
};

/**
 * The life-cycle state of a document as a badge.
 * @param props The state.
 * @returns The badge.
 */
export function DocumentStatusBadge({ status }: { readonly status: DocumentStatus }) {
    const { t } = useLingui();
    return (
        <Badge tone={looks[status].tone} icon={looks[status].icon}>
            {t(documentStatusNames[status])}
        </Badge>
    );
}
