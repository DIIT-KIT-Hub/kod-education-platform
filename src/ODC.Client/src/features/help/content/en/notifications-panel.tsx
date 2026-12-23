import { Figure, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "notifications-panel" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                <Ui>Notifications</Ui>, the entry with the bell, is in the menu, or in the top bar on a phone or tablet. The number beside
                it shows how many notifications you have not read yet.
            </p>
            <h2>The panel</h2>
            <p>
                Click <Ui>Notifications</Ui> to see the latest eight. Unread ones have a dot. Click any of them: the document, chat, post or
                request opens, and the notification becomes read.
            </p>
            <Figure
                name="notifications-panel"
                alt="The notifications panel: recent events with their time, marks on the unread ones and the buttons for the whole list"
            />
            <p>
                <Ui>Mark all as read</Ui> resets the number without deleting anything. <Ui>All notifications</Ui> opens the full list.
            </p>
            <h2>The page with all notifications</h2>
            <p>
                The <Ui>Unread</Ui> tab gathers what you have not got to yet. Each notification has two actions:
            </p>
            <ul>
                <li>
                    <Ui>Mark as read</Ui> takes it off the unread ones without opening it.
                </li>
                <li>
                    <Ui>Delete notification</Ui> removes it from the list at once, without a question.
                </li>
            </ul>
            <p>
                To clean up the list, click <Ui>Delete read</Ui> and confirm. The documents, chats and requests themselves do not change.
            </p>
            <Figure
                name="notifications-page"
                alt="The notifications page: the “All” and “Unread” tabs, the list of events with their time and buttons for the whole list"
            />
            <h2>How long notifications are kept</h2>
            <p>
                Read notifications are usually deleted after 180 days and unread ones after a year. The server administrator can set other
                periods.
            </p>
            <h2>If you work in several organizations</h2>
            <p>
                One list holds the notifications from all of them. A notification from another organization shows its name and opens there.
                The buttons for the whole list work on all organizations together.
            </p>
            <Related topics={["notifications-kinds", "intro-organizations"]} />
        </>
    );
}
