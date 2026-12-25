import { useLingui } from "@lingui/react/macro";
import { Check, Lock, Signature } from "lucide-react";
import type { AcquaintanceRoundDto } from "@/shared/api/schema";
import { Badge } from "@/shared/ui/Badge";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";

/**
 * The marks of a round: that it is signed, over, closed, or until when it asks.
 * @param props The round.
 * @returns The badges.
 */
export function RoundBadges({ round }: { readonly round: AcquaintanceRoundDto }) {
    const { t } = useLingui();
    return (
        <>
            {round.requiresSignature && (
                <Badge tone="outline" icon={Signature}>
                    {t`Під підпис`}
                </Badge>
            )}
            {round.completedAt && (
                <Badge tone="success" icon={Check}>
                    {t`Ознайомилися всі`}
                </Badge>
            )}
            {round.state === "Closed" && !round.completedAt && (
                <Badge tone="outline" icon={Lock}>
                    {t`Закрито`}
                </Badge>
            )}
            {round.state === "Open" && !round.completedAt && round.dueAt && <DeadlineBadge dueAt={round.dueAt} />}
        </>
    );
}
