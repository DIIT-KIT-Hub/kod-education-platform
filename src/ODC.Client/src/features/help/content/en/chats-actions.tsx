import { Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "chats-actions" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Point at a message, and the action buttons appear beside it. On a phone, tap the message or the <Ui>Message actions</Ui>{" "}
                button next to it.
            </p>
            <Table caption="Message actions" columns={["Action", "Which messages", "What happens"]}>
                <tr>
                    <th scope="row">React</th>
                    <td>Any</td>
                    <td>All members see your reaction. Another one replaces it, and the same one again removes it.</td>
                </tr>
                <tr>
                    <th scope="row">Forward</th>
                    <td>Any</td>
                    <td>A copy of the message with its files appears in another chat</td>
                </tr>
                <tr>
                    <th scope="row">Edit</th>
                    <td>Only your own, except forwarded ones</td>
                    <td>Members see the new text and the “edited” mark. Attached files do not change.</td>
                </tr>
                <tr>
                    <th scope="row">Delete</th>
                    <td>Your own for everyone, other people's only for yourself</td>
                    <td>
                        More details: <Ref to="chats-delete" />
                    </td>
                </tr>
            </Table>
            <h2>Forward a message</h2>
            <Steps>
                <li>
                    Open the message actions and click <Ui>Forward</Ui>.
                </li>
                <li>
                    In the <Ui>Chat or person</Ui> field, type the name of a chat or a person.
                </li>
                <li>Choose the chat or person from the list. The message is sent at once, without a confirmation.</li>
            </Steps>
            <p>
                “Forwarded from: …” above the text names the first author. Forwarded files stay available even if the original message is
                deleted.
            </p>
            <h2>See whether your message was read</h2>
            <p>In a one-to-one chat, “Seen” appears under your last message that was read. Group chats do not have these marks.</p>
            <p>
                A chat counts as read when its end is visible on the screen. If you are scrolling through old messages,{" "}
                <Ui>New messages</Ui> takes you back to the latest ones.
            </p>
            <Related topics={["chats-write", "chats-delete", "chats-groups"]} />
        </>
    );
}
