import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BellOff, RotateCw, TriangleAlert } from "lucide-react";
import { useEffect } from "react";
import { useNavigate, useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import { inOrganization, isElsewhere } from "@/shared/api/organization";
import { useOrganization } from "@/shared/session/session";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { EmptyState } from "@/shared/ui/EmptyState";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { notificationApi, notificationQuery } from "@/features/notifications/api/notificationsApi";

/**
 * Where the button of a message in Telegram leads: the message names nothing, so this page finds the notification, marks it
 * read and opens its item in its place, in another organization when it lives there.
 * @returns The page.
 */
export function OpenNotificationPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    const navigate = useNavigate();
    const code = useOrganization()?.code;
    const { data: notification, error, isFetching, refetch } = useQuery(notificationQuery(id));

    useEffect(() => {
        if (!notification) {
            return;
        }

        const keptIn = isElsewhere(notification.organizationCode, code) ? notification.organizationCode : undefined;
        // The item opens even when the mark is not saved: its own page marks it too.
        const marking = notification.readAt ? Promise.resolve() : notificationApi.markRead(notification.id, keptIn).catch(() => undefined);
        // The news are the cabinet's own: they open in the organization of the page.
        if (keptIn && notification.kind !== "NewsReply") {
            void marking.then(() => window.location.replace(inOrganization(keptIn, notification.link)));
        } else {
            void navigate(notification.link, { replace: true });
        }
    }, [notification, code, navigate]);

    if (isRefusal(error)) {
        return (
            <EmptyState
                page
                icon={BellOff}
                title={t`Сповіщення не знайдено`}
                text={t`Його вже видалено, або воно належить іншому обліковому запису.`}
            >
                <ButtonLink to="/notifications" variant="secondary">
                    {t`Усі сповіщення`}
                </ButtonLink>
            </EmptyState>
        );
    }

    // Why it could not be read is a toast (the query cache); a limit or a lost connection is no "not found".
    if (error && !notification) {
        return (
            <EmptyState page icon={TriangleAlert} title={t`Не вдалося завантажити сторінку`}>
                <Button icon={RotateCw} busy={isFetching} onClick={() => void refetch()}>
                    {t`Спробувати ще раз`}
                </Button>
            </EmptyState>
        );
    }

    return <SkeletonPage />;
}
