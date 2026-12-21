import { Bell, CheckCheck, Trash2 } from "lucide-react";
import { Icon } from "@/shared/ui/Icon";
import { Figure, Ui } from "@/features/help/components/Manual";
import notificationsPanelImage from "@/features/help/images/en/notifications-panel.webp";
import notificationsPageImage from "@/features/help/images/en/notifications-page.webp";

/**
 * The manual page "notifications-panel" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The bell <Icon icon={Bell} /> (in the left menu on a computer, in the top bar on phones and tablets) opens a panel with the
                latest notifications. Unread ones are marked with a dot; clicking a notification opens the document, the post, the chat or
                the request. <Ui>Mark all as read</Ui> <Icon icon={CheckCheck} /> marks all of them read; <Ui>All notifications</Ui> leads
                to the full list.
            </p>
            <Figure
                src={notificationsPanelImage}
                alt="The notification panel"
                caption="The notification panel opens with the bell in the menu."
            />
            <Figure src={notificationsPageImage} alt="The notifications page" caption="The “Notifications” page with the whole history." />
            <p>
                The <Ui>Notifications</Ui> page has the <Ui>All</Ui> and <Ui>Unread</Ui> tabs. The buttons next to each notification mark it
                read or delete it <Icon icon={Trash2} />, and <Ui>Delete read</Ui> clears the read ones (on the <Ui>All</Ui> tab the button
                is there only when there are read ones).
            </p>
        </>
    );
}
