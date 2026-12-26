import { Figure, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-requests" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Support requests come from users of all organizations. People with the “Handling support requests” permission work on them
                and get a notification about every new request.
            </p>
            <h2>Answer a request</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Support requests</Ui>.
                </li>
                <li>Click the subject of the request.</li>
                <li>
                    To become the assignee, click <Ui>Assign to me</Ui>.
                </li>
                <li>Write your answer in the field below the conversation and attach files if needed.</li>
                <li>Send the answer.</li>
            </Steps>
            <p>
                The author gets a notification. The first answer to a new request changes its status to “In progress”. If nobody was
                assigned yet, you become the assignee.
            </p>
            <h2>Find a request</h2>
            <p>
                The page opens on the <Ui>Open</Ui> tab. <Ui>Assigned to me</Ui> shows your requests, and <Ui>All</Ui> adds the resolved and
                closed ones. Search by number, subject, or author, or choose a status and category.
            </p>
            <p>The badge “Awaiting reply” means that the author wrote last and it is your turn.</p>
            <Figure
                name="requests-admin"
                alt="The list of support requests: tabs, search, filters, and the author, priority, status, and assignee of each request"
            />
            <h2>Assignee, category, and priority</h2>
            <p>The “Handling” card on the request's page saves every change at once:</p>
            <ul>
                <li>
                    <Ui>Assignee</Ui> — who works on the request. They get a notification, and later the author's replies. While there is no
                    assignee, replies go to everyone who handles requests.
                </li>
                <li>
                    <Ui>Category</Ui> and <Ui>Priority</Ui> — correct them if the author's choice wasn't accurate.
                </li>
                <li>
                    <Ui>Status</Ui> — the stage the request is at. The author is notified of every status change.
                </li>
            </ul>
            <h2>Statuses</h2>
            <Table caption="Request statuses" columns={["Status", "When to set it", "What happens next"]}>
                <tr>
                    <th scope="row">New</th>
                    <td>The request has just arrived.</td>
                    <td>It becomes “In progress” after the first answer.</td>
                </tr>
                <tr>
                    <th scope="row">In progress</th>
                    <td>You are looking into the question.</td>
                    <td>The status stays until you change it.</td>
                </tr>
                <tr>
                    <th scope="row">Waiting for the author</th>
                    <td>You need more details.</td>
                    <td>When the author replies, the status goes back to “In progress”.</td>
                </tr>
                <tr>
                    <th scope="row">Resolved</th>
                    <td>The question is settled.</td>
                    <td>If the author writes again, the status goes back to “In progress”.</td>
                </tr>
                <tr>
                    <th scope="row">Closed</th>
                    <td>The conversation is over.</td>
                    <td>Nobody can write in the request. To continue, change the status.</td>
                </tr>
            </Table>
            <Related topics={["requests-follow", "notifications-kinds", "roles-permissions"]} />
        </>
    );
}
