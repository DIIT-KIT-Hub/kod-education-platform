import { Note, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "chats-groups" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You <Ref to="chats-start">create a group chat</Ref> the same way as a one-to-one chat, but choose several people. A group
                can have up to 250 members. The person who creates the chat becomes its owner.
            </p>
            <p>
                To see who is in the group or change it, click <Ui>Members</Ui> at the top of the conversation.
            </p>
            <Table caption="Who can do what in a group chat" columns={["Action", "Who can do it", "How"]}>
                <tr>
                    <th scope="row">Add people</th>
                    <td>Any member</td>
                    <td>
                        Click <Ui>Add people</Ui>, choose colleagues and click <Ui>Add</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Rename the chat</th>
                    <td>Any member</td>
                    <td>
                        Fill in <Ui>Chat name</Ui> and click <Ui>Save</Ui>. Without a name, the chat is called by the names of its members.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Remove a person</th>
                    <td>Only the owner</td>
                    <td>Click the remove button beside the name and confirm</td>
                </tr>
                <tr>
                    <th scope="row">Leave</th>
                    <td>Any member</td>
                    <td>
                        Click <Ui>Leave the chat</Ui> and confirm
                    </td>
                </tr>
                <tr>
                    <th scope="row">Delete the chat</th>
                    <td>Only the owner</td>
                    <td>
                        More details: <Ref to="chats-delete" />
                    </td>
                </tr>
            </Table>
            <p>A short line in the conversation tells members when someone is added, is removed or leaves.</p>
            <Note title="Before you add a person">
                A new member sees the whole earlier conversation with its files. If it is not meant for them, create a separate chat.
            </Note>
            <h2>If you leave the chat</h2>
            <p>You no longer see the chat or its messages. You can return only if one of the members adds you again.</p>
            <p>
                When the owner leaves, the person who has been in the chat the longest becomes the owner. When the last member leaves, the
                chat is deleted.
            </p>
            <h2>Make a group from a one-to-one chat</h2>
            <p>
                Open the conversation, click <Ui>About the chat</Ui>, then <Ui>Create a group chat</Ui>. The one-to-one chat stays separate,
                and the new members do not see it.
            </p>
            <Related topics={["chats-start", "chats-delete", "chats-privacy"]} />
        </>
    );
}
