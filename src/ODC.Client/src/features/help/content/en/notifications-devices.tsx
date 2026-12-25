import { Note, Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "notifications-devices" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You can learn of a new task without opening the cabinet or your mailbox. A notification appears on the screen of your
                computer or phone, or comes in Telegram. Both ways are off until you turn them on yourself.
            </p>
            <h2>Notifications in the browser</h2>
            <Steps>
                <li>
                    Open your profile and the <Ui>Notifications</Ui> tab.
                </li>
                <li>
                    Under <Ui>Notifications in the browser</Ui>, click <Ui>Turn on for this device</Ui>.
                </li>
                <li>Allow notifications when the browser asks.</li>
                <li>
                    Click <Ui>Send a test notification</Ui> to check.
                </li>
            </Steps>
            <p>
                Turn the notifications on separately on every device. The list shows all such browsers, and you can turn any of them off.
                When you sign out of the cabinet, the notifications in that browser are turned off.
            </p>
            <Note title="On iPhone and iPad">
                First add the cabinet to the Home Screen: tap “Share”, then “Add to Home Screen”. Open it from there and turn the
                notifications on.
            </Note>
            <h2>Notifications in Telegram</h2>
            <Steps>
                <li>
                    On the same tab, click <Ui>Connect Telegram</Ui>, then <Ui>Open Telegram</Ui>.
                </li>
                <li>In the chat with the bot, tap “Start”. The bot confirms the connection, and the cabinet e-mails you about it.</li>
            </Steps>
            <p>
                The link works for 10 minutes and only once. To stop the messages, click <Ui>Disconnect Telegram</Ui> or send the bot the
                command /stop.
            </p>
            <Warning>Give the link to nobody. Whoever opens it first will get the notifications about your work.</Warning>
            <h2>What a notification shows</h2>
            <ul>
                <li>
                    A notification in the browser names the event and the document or request. It holds no text of messages or comments and
                    no files. It is encrypted, so the notification service of the browser cannot read it.
                </li>
                <li>
                    Telegram itself can read a message in Telegram. That is why it holds only the kind of event and a link: no titles,
                    numbers, names of people or name of the organization.
                </li>
            </ul>
            <p>
                To see the rest, you have to sign in to the cabinet. For each way, tick the kinds of notifications you want. The daily
                digest comes by e-mail only: <Ref to="notifications-email" />.
            </p>
            <h2>If no notifications come</h2>
            <ul>
                <li>They come within a few minutes, and only about what you have not read in the cabinet yet.</li>
                <li>Check that the browser may show notifications in the settings of your system.</li>
                <li>If the browser blocks the notifications of the cabinet, change the permission next to the address of the site.</li>
                <li>If the tab has no section about the browser or Telegram, that way is not set up. Contact your administrator.</li>
            </ul>
            <Related topics={["notifications-email", "notifications-kinds", "profile-overview"]} />
        </>
    );
}
