import { Code, Ref, Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "documents-lifecycle" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You see the status in the document list and at the top of the document's page. It determines which buttons the author and
                the participants of the route have.
            </p>
            <Table caption="Document statuses" columns={["Status", "What it means", "What you can do"]}>
                <tr>
                    <th scope="row">Draft</th>
                    <td>The document hasn't been sent along its route yet.</td>
                    <td>The author edits the document, sends it along the route or deletes it.</td>
                </tr>
                <tr>
                    <th scope="row">In progress</th>
                    <td>The document has been sent, but not everyone has done their part yet.</td>
                    <td>
                        People of the current stage sign, approve or acknowledge the document. The author can withdraw it until the first
                        signature.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Signed</th>
                    <td>The route is complete, and all signers have signed. The document can no longer be changed.</td>
                    <td>You can download the file and the signatures. The document can be moved to the archive.</td>
                </tr>
                <tr>
                    <th scope="row">Approved</th>
                    <td>A route without signers is complete. The document can no longer be changed.</td>
                    <td>You can download the file. The document can be moved to the archive.</td>
                </tr>
                <tr>
                    <th scope="row">Rejected</th>
                    <td>Someone declined to sign or approve and gave a reason. The route has stopped.</td>
                    <td>The author corrects the document and sends it again, or moves it to the archive.</td>
                </tr>
                <tr>
                    <th scope="row">Annulled</th>
                    <td>All parties agreed that the document is no longer in force.</td>
                    <td>You can download the file and the signatures. The document can be moved to the archive.</td>
                </tr>
                <tr>
                    <th scope="row">Archived</th>
                    <td>The document is only on the “Archive” tab. Its files and signatures are kept.</td>
                    <td>The document can be restored. It then gets its former status back.</td>
                </tr>
            </Table>

            <h2>What changes the status</h2>
            <p>The status changes by itself after the author or a participant of the route does something:</p>
            <ul>
                <li>
                    the author <Ref to="documents-author">sent the document along its route</Ref> — “In progress”;
                </li>
                <li>the last participant did their part — “Signed” or, if the route has no signers, “Approved”;</li>
                <li>
                    someone <Ref to="documents-reject">declined to sign</Ref> or <Ref to="documents-decide">declined to approve</Ref> —
                    “Rejected”;
                </li>
                <li>the author withdrew the document — “Draft” again;</li>
                <li>
                    all parties signed the <Ref to="documents-annulment">act of annulment</Ref> — “Annulled”;
                </li>
                <li>
                    the document was <Ref to="documents-archive">moved to the archive</Ref> — “Archived”.
                </li>
            </ul>

            <h2>Status of a participant</h2>
            <p>On the document's page, every participant of the route has a status of their own.</p>
            <Table caption="Statuses of a participant on the route" columns={["Status", "What it means"]}>
                <tr>
                    <th scope="row">Not sent yet</th>
                    <td>The document is still a draft.</td>
                </tr>
                <tr>
                    <th scope="row">Awaiting signature, approval or acknowledgement</th>
                    <td>The person can act now.</td>
                </tr>
                <tr>
                    <th scope="row">Waiting for their turn</th>
                    <td>The earlier stages need to be completed first.</td>
                </tr>
                <tr>
                    <th scope="row">Signed, approved or acknowledged</th>
                    <td>The person has done their part.</td>
                </tr>
                <tr>
                    <th scope="row">Copy sent</th>
                    <td>The document is open to the person, who doesn't need to do anything.</td>
                </tr>
                <tr>
                    <th scope="row">Declined</th>
                    <td>The person declined to sign or approve.</td>
                </tr>
                <tr>
                    <th scope="row">Not signed, not approved or not acknowledged</th>
                    <td>The route stopped before the person did their part.</td>
                </tr>
            </Table>

            <h2>Registration number</h2>
            <p>
                A document usually gets a number as soon as it's created, even as a draft. The number consists of the year and a sequence
                number, for example <Code>2026/000123</Code>. It doesn't change when the document is edited or sent again.
            </p>
            <p>
                Documents of some types get a number only when they are <Ref to="documents-registration">registered in a journal</Ref>. Until
                then they are shown as “Draft, no number”.
            </p>

            <Related topics={["documents-list", "documents-card", "documents-author"]} />
        </>
    );
}
