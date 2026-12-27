import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CalendarClock } from "lucide-react";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { Alert } from "@/shared/ui/Alert";
import { appealDeadlineQuery, type AppealTerms } from "@/features/appeals/api/appealsApi";
import { DeadlineNote } from "./DeadlineNote";

/**
 * The deadline the appeal will get with the terms beside it (forwarding, a return, the notice of an extension), worked out
 * by the server as the form is filled in.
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

    const { dueOn, dueAt, lastWorkingDay, redirectBy, returnImproperBy, returnIncompleteBy, extensionNoticeBy } = deadline.data;
    const day = terms.isUrgent ? formatDateTime(dueAt) : formatDay(dueOn);
    const last = formatDay(redirectBy);
    const improper = formatDay(returnImproperBy);
    const incomplete = formatDay(returnIncompleteBy);
    const notice = formatDay(extensionNoticeBy);
    return (
        <div aria-busy={deadline.isPlaceholderData || undefined}>
            <Alert icon={CalendarClock} title={t`Відповідь потрібно дати до ${day}`}>
                {lastWorkingDay && (
                    <p>
                        <DeadlineNote dueOn={dueOn} lastWorkingDay={lastWorkingDay} />
                    </p>
                )}
                <p>{t`Якщо звернення стосується іншого органу, перешліть його до ${last}.`}</p>
                {returnImproperBy && returnIncompleteBy && (
                    <p>
                        {t`Якщо звернення оформлене неправильно, поверніть його до ${improper}, а якщо бракує даних для рішення — до ${incomplete}.`}
                    </p>
                )}
                {extensionNoticeBy && <p>{t`Якщо не встигаєте, письмово повідомте заявника про продовження до ${notice}.`}</p>}
            </Alert>
        </div>
    );
}
