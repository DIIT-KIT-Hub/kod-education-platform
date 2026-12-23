import { Related, Table, Tip } from "@/features/help/components/Manual";

/**
 * The manual page "chats-privacy" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Only the members of a chat can see its messages and files. A manager or administrator who is not a member cannot open the
                chat in the cabinet.
            </p>
            <h2>Who sees a conversation</h2>
            <Table caption="Access to chats" columns={["Who", "What they see"]}>
                <tr>
                    <th scope="row">A member of the chat</th>
                    <td>Messages and files, except deleted ones and history they have cleared for themselves</td>
                </tr>
                <tr>
                    <th scope="row">A new member of a group</th>
                    <td>The whole earlier conversation, not only new messages</td>
                </tr>
                <tr>
                    <th scope="row">A person who left the group or was removed</th>
                    <td>Nothing: access to the chat and its files ends at once.</td>
                </tr>
                <tr>
                    <th scope="row">A person who no longer works in the organization</th>
                    <td>Nothing from the chats of that organization</td>
                </tr>
                <tr>
                    <th scope="row">A person from another organization</th>
                    <td>Only the chats they take part in</td>
                </tr>
            </Table>
            <p>
                A link to a file in a chat does not open for anyone who is not a member. Still, a person can pass on a downloaded copy
                outside the cabinet.
            </p>
            <h2>If there are no chats in the menu</h2>
            <p>
                Chats require the “Chats” permission. It comes from the role of your position, so contact your organization's administrator.
                The “External user” role does not include it. If the permission is taken away and then returned, your earlier chats come
                back.
            </p>
            <Tip>Do not send passwords, key files or sign-in codes in a chat. Nobody but you needs them.</Tip>
            <Related topics={["chats-groups", "chats-delete", "roles-permissions"]} />
        </>
    );
}
