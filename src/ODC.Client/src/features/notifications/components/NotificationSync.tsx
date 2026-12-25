import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect } from "react";
import { useLocation } from "react-router";
import type { NotificationDto } from "@/shared/api/schema";
import { renewPush } from "@/shared/push/pushDevice";
import { useLiveEvent } from "@/shared/realtime/live";
import { useAuthContext } from "@/shared/session/session";
import { toast } from "@/shared/ui/Toast";
import { applyUnreadCount, notificationKeys, unreadCountQuery } from "@/features/notifications/api/notificationsApi";
import { notificationTitle } from "@/features/notifications/lib/display";

/**
 * Keeps the notifications current while the user is signed in, on every page: a new one updates the badge and the
 * lists, refreshes the page it is about (a request, a document) and shows a short message — except chat messages, which
 * the chats show themselves. Renders nothing.
 * @returns Nothing.
 */
export function NotificationSync() {
    const { i18n } = useLingui();
    const queryClient = useQueryClient();
    const { pathname } = useLocation();
    const several = useAuthContext().organizations.length > 1;

    /**
     * Applies a new unread count.
     * @param unreadCount The count the server tells.
     */
    function onChanged(unreadCount: number): void {
        if (several) {
            // Some changes (a document signed by others, a deleted chat) tell the count of their own organization only.
            void queryClient.invalidateQueries({ queryKey: unreadCountQuery.queryKey });
            void queryClient.invalidateQueries({ queryKey: notificationKeys.lists });
        } else {
            applyUnreadCount(queryClient, unreadCount);
        }
    }

    /**
     * Applies a new notification.
     * @param notification The notification.
     */
    function onReceived(notification: NotificationDto): void {
        // The count it carries is that of its own organization: the badge counts every organization of the user.
        void queryClient.invalidateQueries({ queryKey: unreadCountQuery.queryKey });
        void queryClient.invalidateQueries({ queryKey: notificationKeys.lists });
        if (notification.kind.startsWith("Ticket")) {
            void queryClient.invalidateQueries({ queryKey: ["tickets"] });
        } else if (/^(Document|Resolution|Acquaintance|Contract)/.test(notification.kind)) {
            void queryClient.invalidateQueries({ queryKey: ["documents"] });
            void queryClient.invalidateQueries({ queryKey: ["dashboard"] });
            if (notification.kind.startsWith("Contract")) {
                void queryClient.invalidateQueries({ queryKey: ["contracts"] });
            }
        } else if (notification.kind.startsWith("Appeal")) {
            void queryClient.invalidateQueries({ queryKey: ["appeals"] });
        }

        // The page of the notification is open: it refreshes itself, no message needed.
        if (notification.kind !== "ChatMessage" && pathname !== notification.link.split("#")[0]) {
            toast(`${notificationTitle(notification, i18n)}: ${notification.subject}`, { tone: "info" });
        }
    }

    useLiveEvent("NotificationReceived", onReceived, () => void queryClient.invalidateQueries({ queryKey: notificationKeys.all }));
    useLiveEvent("NotificationsChanged", onChanged);

    // A sign-in that ended by itself took the notifications of this browser with it: they come back with the person.
    useEffect(() => void renewPush(), []);

    return null;
}

/**
 * The number of unread notifications (the badge of the bell).
 * @returns The number.
 */
export function useUnreadNotifications(): number {
    return useQuery(unreadCountQuery).data ?? 0;
}
