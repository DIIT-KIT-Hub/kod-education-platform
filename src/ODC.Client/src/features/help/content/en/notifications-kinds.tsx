import { Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "notifications-kinds" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>The cabinet tells you about events that concern you. You get no notifications about your own actions.</p>
            <Table caption="Events you are notified about" columns={["Notification", "Who gets it", "Where it leads"]}>
                <tr>
                    <th scope="row">The document is awaiting your signature</th>
                    <td>A signer, when their stage opens</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">The document is waiting for your approval</th>
                    <td>A person asked to approve, when their stage opens</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">Please read the document</th>
                    <td>A person asked to read it, when their stage opens</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">A document has been sent to you for information</th>
                    <td>A person who gets a copy, when their stage opens</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">The document is awaiting the organization's seal</th>
                    <td>The employee who applies the seal, when their stage opens</td>
                </tr>
                <tr>
                    <th scope="row">All signers signed the document</th>
                    <td>The author of the document</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">The document has been approved</th>
                    <td>The author of a document whose route has no signers</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">Document declined</th>
                    <td>The author of the document. The notification gives the reason.</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">The document waits for you until a certain day</th>
                    <td>A participant, when the deadline of their stage is near</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">Deadline passed: a document is waiting for you</th>
                    <td>A participant who missed the deadline</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">Participants are late with your document</th>
                    <td>The author of the document</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">New deadline of a document</th>
                    <td>The author and the people the document waits for. The notification gives the reason.</td>
                    <td>To the document</td>
                </tr>
                <tr>
                    <th scope="row">You were given an assignment</th>
                    <td>The assignee and, while they are absent, their substitute</td>
                    <td>To the assignment</td>
                </tr>
                <tr>
                    <th scope="row">Your assignment has a report</th>
                    <td>The author of the assignment</td>
                    <td>To the assignment</td>
                </tr>
                <tr>
                    <th scope="row">Your report on an assignment was returned</th>
                    <td>The person whose report was returned. The reason is in the assignment itself.</td>
                    <td>To the assignment</td>
                </tr>
                <tr>
                    <th scope="row">The assignment is done</th>
                    <td>The other people of the assignment, once the responsible person's report is accepted</td>
                    <td>To the assignment</td>
                </tr>
                <tr>
                    <th scope="row">Due date of an assignment: near, passed or changed</th>
                    <td>The assignee whose report is awaited. The author is told too when a tracked assignment is overdue.</td>
                    <td>To the assignment</td>
                </tr>
                <tr>
                    <th scope="row">A citizen's appeal was assigned to you</th>
                    <td>The assignee of the appeal</td>
                    <td>To the citizen's appeal</td>
                </tr>
                <tr>
                    <th scope="row">Deadline of a citizen's appeal: near or passed</th>
                    <td>The assignee and the person who registered or assigned the appeal</td>
                    <td>To the citizen's appeal</td>
                </tr>
                <tr>
                    <th scope="row">A citizen's appeal: return it, forward it or tell of an extension</th>
                    <td>The assignee and those who manage appeals, when that term is near</td>
                    <td>To the citizen's appeal</td>
                </tr>
                <tr>
                    <th scope="row">New comment on a document</th>
                    <td>The document's author and the people on the route, except the writer</td>
                    <td>To the comment</td>
                </tr>
                <tr>
                    <th scope="row">New message</th>
                    <td>Members of the chat, except the sender</td>
                    <td>To the chat</td>
                </tr>
                <tr>
                    <th scope="row">Reply to your comment</th>
                    <td>The author of the comment on a post</td>
                    <td>To the reply</td>
                </tr>
                <tr>
                    <th scope="row">New reply in a support request</th>
                    <td>The author of the request or, when the author writes, the assignee</td>
                    <td>To the support request</td>
                </tr>
                <tr>
                    <th scope="row">Support request status</th>
                    <td>The author of the request or, when the author closes it, the assignee</td>
                    <td>To the support request</td>
                </tr>
                <tr>
                    <th scope="row">New support request</th>
                    <td>
                        Everyone who <Ref to="admin-requests">handles requests</Ref>
                    </td>
                    <td>To the support request</td>
                </tr>
                <tr>
                    <th scope="row">A support request is assigned to you</th>
                    <td>The person assigned</td>
                    <td>To the support request</td>
                </tr>
                <tr>
                    <th scope="row">You were added to a deal, or it has a new document</th>
                    <td>A member of the deal</td>
                    <td>To the deal</td>
                </tr>
                <tr>
                    <th scope="row">An offered file awaits a decision in a deal</th>
                    <td>The leads of the deal</td>
                    <td>To the deal</td>
                </tr>
                <tr>
                    <th scope="row">The file you offered was accepted or declined</th>
                    <td>The person who offered the file</td>
                    <td>To the deal</td>
                </tr>
                <tr>
                    <th scope="row">The export file is ready, or it could not be made</th>
                    <td>The person who asked for a large file</td>
                    <td>
                        To the file in <Ref to="exchange">Files and imports</Ref>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Import: the file is checked, the import is finished or has failed</th>
                    <td>The person who gave the file</td>
                    <td>To the report of the import</td>
                </tr>
            </Table>
            <p>If a support request has no assignee yet, everyone who handles requests is told what its author does.</p>
            <h2>How many notifications come</h2>
            <ul>
                <li>
                    You are told about a document waiting for you once each time it is sent. If your stage isn't the first, the notification
                    comes when the earlier ones are complete.
                </li>
                <li>Unread messages of one chat are gathered into one notification with their number.</li>
                <li>Unread comments on one document are gathered into one notification too.</li>
            </ul>
            <h2>How you notice them</h2>
            <p>
                A notification arrives at once, without reloading the page. The number beside <Ui>Notifications</Ui> grows, and a short
                message appears on the screen for a moment. For chats there is no such message, only the number changes.
            </p>
            <p>
                When you open a document, a request or a post's discussion, the notifications about it become read. So do those about a chat
                you read to the end.
            </p>
            <Related topics={["notifications-panel", "documents-sign", "requests-follow"]} />
        </>
    );
}
