import { Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "notifications-email" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The cabinet can also send notifications to your e-mail. You choose what to get e-mails about: immediately, once a day or
                never. Every notification stays in the cabinet itself.
            </p>
            <h2>How to change the settings</h2>
            <Steps>
                <li>
                    Open your profile and the <Ui>Notifications</Ui> tab.
                </li>
                <li>
                    For every kind of notification, choose <Ui>Don't send</Ui>, <Ui>Immediately</Ui> or <Ui>In the digest</Ui>.
                </li>
                <li>
                    Change the hour of the digest if you need to, and click <Ui>Save</Ui>.
                </li>
            </Steps>
            <p>
                To get no e-mails about notifications at all, clear <Ui>Send e-mails about notifications</Ui>. Your choice for every kind is
                kept.
            </p>
            <Table caption="What is chosen until you change it" columns={["Kind of notification", "E-mails"]}>
                <tr>
                    <th scope="row">Documents waiting for you</th>
                    <td>Immediately</td>
                </tr>
                <tr>
                    <th scope="row">Progress of your documents</th>
                    <td>In the digest</td>
                </tr>
                <tr>
                    <th scope="row">Deals</th>
                    <td>Don't send</td>
                </tr>
                <tr>
                    <th scope="row">Chats</th>
                    <td>Don't send</td>
                </tr>
                <tr>
                    <th scope="row">Replies in the news</th>
                    <td>Don't send</td>
                </tr>
                <tr>
                    <th scope="row">Support requests</th>
                    <td>Immediately</td>
                </tr>
                <tr>
                    <th scope="row">Files and imports</th>
                    <td>Immediately</td>
                </tr>
            </Table>
            <h2>When the e-mails come</h2>
            <ul>
                <li>An immediate e-mail comes within a few minutes, and only if you have not read the notification in the cabinet yet.</li>
                <li>When a lot happens, some of it goes to the next digest, so that your mailbox is not flooded.</li>
                <li>
                    The digest is one e-mail a day about the unread notifications of all your organizations. It comes at 9:00 Kyiv time
                    unless you choose another hour. When there is nothing new, no digest comes.
                </li>
            </ul>
            <p>
                An e-mail holds the title of the document or request and a link to it, but no text of messages or comments and no files. To
                see those, you have to sign in to the cabinet.
            </p>
            <h2>How to unsubscribe from an e-mail</h2>
            <p>
                Every such e-mail has an unsubscribe link at the bottom. It works for 90 days and needs no sign-in: open it and click{" "}
                <Ui>Turn the e-mails off</Ui>. You can turn the e-mails on again in your profile.
            </p>
            <h2>If no e-mails come</h2>
            <ul>
                <li>
                    Check that your e-mail address is confirmed: <Ref to="profile-overview" />. E-mails about notifications are not sent to
                    an unconfirmed address.
                </li>
                <li>Look in the spam folder.</li>
                <li>If the tab says that the cabinet sends no e-mails, contact your administrator.</li>
            </ul>
            <p>
                E-mails about the security of your account always come. So do e-mails about new support requests to everyone who handles
                them: these settings do not change them.
            </p>
            <Related topics={["notifications-devices", "notifications-kinds", "notifications-panel"]} />
        </>
    );
}
