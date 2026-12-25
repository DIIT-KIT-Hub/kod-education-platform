import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CalendarClock } from "lucide-react";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { Alert } from "@/shared/ui/Alert";
import { appealDeadlineQuery, type AppealTerms } from "@/features/appeals/api/appealsApi";

/**
 * The deadline the appeal will get, worked out by the server as the form is filled in.
 * @param props What decides the deadline; null while the form does not say enough.
 * @returns The line, or nothing while there is no deadline to show.
 */
export function DeadlinePreview({ terms }: { readonly terms: AppealTerms | null }) {
    const { t } = useLingui();
    const deadline = useQuery({
        ...appealDeadlineQuery(terms ?? { kind: "Statement", receivedOn: "", isSimple: false, isUrgent: false }),
        enabled: terms !== null,
    });
    if (terms === null || !deadline.data) {
        return null;
    }

    const { dueOn, dueAt, redirectBy } = deadline.data;
    const day = terms.isUrgent ? formatDateTime(dueAt) : formatDay(dueOn);
    const last = formatDay(redirectBy);
    return (
        <div aria-busy={deadline.isPlaceholderData || undefined}>
            <Alert icon={CalendarClock} title={t`Відповідь потрібно дати до ${day}`}>
                {t`Якщо звернення стосується іншого органу, перешліть його до ${last}.`}
            </Alert>
        </div>
    );
}
