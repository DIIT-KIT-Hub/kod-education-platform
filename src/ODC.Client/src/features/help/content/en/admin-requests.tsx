import requestsAdminImage from "@/features/help/images/en/requests-admin.webp";
import { Figure, Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-requests" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                <Ui>Administration</Ui> → <Ui>Support requests</Ui> lists the requests of all users of the cabinet. You get a notification
                about every new request (see “<Ref to="notifications-kinds">What notifications are about</Ref>”).
            </p>
            <Figure
                src={requestsAdminImage}
                alt="Requests for those who handle them"
                caption="Handling requests: tabs, filters, assignees and statuses."
            />
            <ul>
                <li>
                    The <Ui>Open</Ui> (the page starts with it), <Ui>Assigned to me</Ui> and <Ui>All</Ui> tabs; search by number, subject or
                    author, status and category filters. If a search on one tab finds nothing, the <Ui>Search all</Ui> button repeats it
                    among all requests. The <Ui>Priority</Ui>, <Ui>Status</Ui> and <Ui>Updated</Ui> headers sort the list.
                </li>
                <li>
                    The <Ui>Awaiting reply</Ui> mark next to the number means the author wrote last — it is your turn.
                </li>
            </ul>
            <p>
                On the page of a request the <Ui>Assign to me</Ui> button beside the subject makes you the assignee. On the right, above the{" "}
                <Ui>Details</Ui>, is the <Ui>Handling</Ui> card:
            </p>
            <ul>
                <li>
                    <Ui>Status</Ui>: <Ui>New</Ui>, <Ui>In progress</Ui>, <Ui>Waiting for the author</Ui>, <Ui>Resolved</Ui>, <Ui>Closed</Ui>
                    . The author is notified about every change. A closed request can be opened again by changing its status.
                </li>
                <li>
                    <Ui>Assignee</Ui> — who takes care of the request (only people with the “Handling requests” permission). Your first
                    answer in a new request moves it to <Ui>In progress</Ui> and assigns you when nobody has it yet. From then on only the
                    assignee gets the author's answers.
                </li>
                <li>
                    <Ui>Category</Ui> and <Ui>Priority</Ui> — correct them if the author chose inaccurately.
                </li>
            </ul>
            <p>
                Write your answer in the box under the history, with files if needed; the author gets a notification. The “Handling
                requests” permission applies to the whole cabinet; the system administrator always has it.
            </p>
        </>
    );
}
