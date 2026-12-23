import { Figure, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "requests-follow" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                In the menu, open <Ui>Communication</Ui> → <Ui>Support</Ui> to see all your requests. Find one by its number or subject, or
                use the <Ui>All statuses</Ui> filter to list requests with one status.
            </p>
            <Figure
                name="requests-list"
                alt="The user's list of requests: number and subject, category, status and the date of the last update"
            />
            <h2>The conversation</h2>
            <p>
                Open a request to see its description, the replies and the status changes. Replies from support are marked “Support”. You
                get a notification about every reply and status change.
            </p>
            <p>
                To add something, fill in the field below the history and click <Ui>Send</Ui>. You can attach files to your reply.
            </p>
            <Figure
                name="requests-card"
                alt="The page of a request: the description, the conversation with support, the reply field, the assignee and the priority"
            />
            <p>Only you and the people who handle requests can see the request and its files.</p>
            <h2>What the status means</h2>
            <Table caption="Statuses of a request" columns={["Status", "What is happening", "What you do"]}>
                <tr>
                    <th scope="row">New</th>
                    <td>Nobody has taken the request yet</td>
                    <td>Wait for a reply</td>
                </tr>
                <tr>
                    <th scope="row">In progress</th>
                    <td>Support has replied or is working on it</td>
                    <td>Wait or add details</td>
                </tr>
                <tr>
                    <th scope="row">Waiting for the author</th>
                    <td>Support needs information from you</td>
                    <td>Reply: the request goes back to work on its own.</td>
                </tr>
                <tr>
                    <th scope="row">Resolved</th>
                    <td>Support considers the question settled</td>
                    <td>Check it. If the problem remains, reply and the work goes on.</td>
                </tr>
                <tr>
                    <th scope="row">Closed</th>
                    <td>The conversation is over</td>
                    <td>Create a new request for a new question</td>
                </tr>
            </Table>
            <h2>Close a request</h2>
            <p>
                If the question is settled or no longer matters, click <Ui>Close request</Ui> and confirm. After that you cannot reply in
                it, but the conversation stays in your list.
            </p>
            <p>
                If you closed it by mistake, <Ref to="requests-new">create a new request</Ref> and mention the number of the earlier one.
            </p>
            <Related topics={["requests-new", "notifications-kinds"]} />
        </>
    );
}
