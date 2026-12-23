import { Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "chats-delete" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You delete messages and chats either for everyone or only for yourself. Before you confirm, look at the check box in the
                question.
            </p>
            <Warning>What is deleted for everyone cannot be restored, neither the text nor the files.</Warning>
            <h2>Messages</h2>
            <Steps>
                <li>
                    Open the <Ref to="chats-actions">message actions</Ref> and click <Ui>Delete</Ui>.
                </li>
                <li>
                    To delete your own message for others too, keep <Ui>Also delete for the other person</Ui> selected. In a group the check
                    box is called <Ui>Delete for all members</Ui>.
                </li>
                <li>To delete it only for yourself, clear the check box.</li>
                <li>
                    Click <Ui>Delete</Ui>.
                </li>
            </Steps>
            <p>
                “Message deleted” takes the place of a message deleted for everyone. Copies that someone has already forwarded to other
                chats stay there.
            </p>
            <p>You can delete another person's message only for yourself. Its author and the other members still see it.</p>
            <h2>One-to-one chats</h2>
            <p>
                Open the conversation, click <Ui>About the chat</Ui>, then <Ui>Delete chat</Ui>. The result depends on{" "}
                <Ui>Also delete for the other person</Ui>:
            </p>
            <ul>
                <li>
                    If it is not selected, the history disappears only for you. When either of you writes again, the chat returns to your
                    list with the new messages only.
                </li>
                <li>If it is selected, the chat with all its messages and files disappears for both of you.</li>
            </ul>
            <p>The check box is not selected at first.</p>
            <h2>Group chats</h2>
            <p>
                Open the conversation and click <Ui>Members</Ui>. You have two options there:
            </p>
            <ul>
                <li>
                    <Ui>Clear history</Ui> removes the earlier messages only for you. You stay in the chat and get new ones.
                </li>
                <li>
                    <Ui>Delete chat for everyone</Ui> removes the chat with its messages and files for all members. Only the owner sees this
                    button.
                </li>
            </ul>
            <p>
                To stop getting the group's messages, <Ref to="chats-groups">leave the chat</Ref>.
            </p>
            <Related topics={["chats-actions", "chats-groups", "chats-privacy"]} />
        </>
    );
}
