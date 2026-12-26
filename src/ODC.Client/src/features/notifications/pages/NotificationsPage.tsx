import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bell, CheckCheck, Trash2 } from "lucide-react";
import { describeError } from "@/shared/api/problem";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Pagination } from "@/shared/ui/Pagination";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { toast } from "@/shared/ui/Toast";
import { notificationApi, notificationKeys, notificationListQuery } from "@/features/notifications/api/notificationsApi";
import { NotificationItem } from "@/features/notifications/components/NotificationItem";
import styles from "@/features/notifications/components/notifications.module.css";
import { useUnreadNotifications } from "@/features/notifications/components/NotificationSync";

/**
 * All notifications of the user, the newest first: all or only unread (in the view state), marking read and clearing.
 * @returns The page.
 */
export function NotificationsPage() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [params] = useViewParams();
    const unreadOnly = params.get("filter") === "unread";
    const page = Math.max(1, Number(params.get("page")) || 1);
    const pageSize = pageSizeOf(params);
    const unread = useUnreadNotifications();
    const list = useQuery(notificationListQuery({ page, pageSize, unreadOnly }));
    // The list of the unread ones does not tell whether read ones exist, so the button stays there.
    const deletable = list.data !== undefined && (unreadOnly || list.data.totalCount > unread);

    /**
     * Runs a change of many notifications and reports a failure.
     * @param change The change.
     */
    async function run(change: () => Promise<unknown>): Promise<void> {
        try {
            await change();
            await queryClient.invalidateQueries({ queryKey: notificationKeys.all });
        } catch (error) {
            toast(describeError(error, t`Не вдалося змінити сповіщення.`), { tone: "error" });
        }
    }

    /**
     * Deletes the read notifications after a confirmation.
     */
    async function clearRead(): Promise<void> {
        if (await confirm({ title: t`Видалити прочитані сповіщення?`, confirmText: t`Видалити`, danger: true })) {
            await run(notificationApi.removeRead);
        }
    }

    return (
        <>
            <PageHeader
                title={t`Сповіщення`}
                subtitle={t`Відповіді на Ваші коментарі, документи на підпис, нові повідомлення й відповіді у зверненнях до підтримки.`}
                actions={
                    <>
                        <Button
                            variant="secondary"
                            size="sm"
                            icon={CheckCheck}
                            disabled={unread === 0}
                            onClick={() => void run(notificationApi.markAllRead)}
                        >
                            {t`Позначити всі прочитаними`}
                        </Button>
                        {deletable && (
                            <Button variant="ghost" size="sm" icon={Trash2} onClick={() => void clearRead()}>
                                {t`Видалити прочитані`}
                            </Button>
                        )}
                    </>
                }
            />

            <Tabs label={t`Які сповіщення показати`}>
                <Tab to="/notifications" active={!unreadOnly}>
                    {t`Усі`}
                </Tab>
                <Tab to="/notifications?filter=unread" active={unreadOnly}>
                    {unread > 0 ? t`Непрочитані (${unread})` : t`Непрочитані`}
                </Tab>
            </Tabs>

            {list.isPending && <SkeletonList rows={8} media="icon" framed />}
            {list.data && list.data.items.length === 0 && (
                <EmptyState
                    icon={Bell}
                    title={unreadOnly ? t`Непрочитаних сповіщень немає` : t`Сповіщень немає`}
                    text={t`Тут з'являться відповіді, документи на підпис, повідомлення й звернення до підтримки.`}
                />
            )}
            {list.data && list.data.items.length > 0 && (
                <div className={layout.stack}>
                    <ul className={[styles.list, styles.pageList].join(" ")}>
                        {list.data.items.map((notification) => (
                            <NotificationItem key={notification.id} notification={notification} actions />
                        ))}
                    </ul>
                    <Pagination page={list.data.page} pageSize={list.data.pageSize} totalCount={list.data.totalCount} />
                </div>
            )}
        </>
    );
}
