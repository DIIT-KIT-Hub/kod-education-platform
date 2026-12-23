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
                the signers have.
            </p>
            <Table caption="Document statuses" columns={["Status", "What it means", "What you can do"]}>
                <tr>
                    <th scope="row">Draft</th>
                    <td>The document hasn't been sent to the signers yet.</td>
                    <td>The author edits the document, sends it for signing or deletes it.</td>
                </tr>
                <tr>
                    <th scope="row">Being signed</th>
                    <td>The document has been sent, but not everyone has signed yet.</td>
                    <td>A signer signs or declines. The author can withdraw the document until the first signature.</td>
                </tr>
                <tr>
                    <th scope="row">Signed</th>
                    <td>All signers have signed. The document can no longer be changed.</td>
                    <td>You can download the file and the signatures. The document can be moved to the archive.</td>
                </tr>
                <tr>
                    <th scope="row">Rejected</th>
                    <td>One of the signers declined and gave a reason. The others can no longer sign.</td>
                    <td>The author corrects the document and sends it again, or moves it to the archive.</td>
                </tr>
                <tr>
                    <th scope="row">Archived</th>
                    <td>The document is only on the “Archive” tab. Its files and signatures are kept.</td>
                    <td>The document can be restored. It then gets its former status back.</td>
                </tr>
            </Table>

            <h2>What changes the status</h2>
            <p>The status changes by itself after the author or a signer does something:</p>
            <ul>
                <li>
                    the author <Ref to="documents-author">sent the document for signing</Ref> — “Being signed”;
                </li>
                <li>the last signer signed — “Signed”;</li>
                <li>
                    one of the signers <Ref to="documents-reject">declined</Ref> — “Rejected”;
                </li>
                <li>the author withdrew the document — “Draft” again;</li>
                <li>
                    the document was <Ref to="documents-archive">moved to the archive</Ref> — “Archived”.
                </li>
            </ul>

            <h2>Status of a signer</h2>
            <p>On the document's page, every signer has a status of their own.</p>
            <Table caption="Statuses of a signer on the route" columns={["Status", "What it means"]}>
                <tr>
                    <th scope="row">Not sent yet</th>
                    <td>The document is still a draft.</td>
                </tr>
                <tr>
                    <th scope="row">Awaiting signature</th>
                    <td>The person can sign the document now.</td>
                </tr>
                <tr>
                    <th scope="row">Waiting for their turn</th>
                    <td>People earlier on the route need to sign first.</td>
                </tr>
                <tr>
                    <th scope="row">Signed</th>
                    <td>The signature has been added to the document.</td>
                </tr>
                <tr>
                    <th scope="row">Declined</th>
                    <td>The person declined to sign.</td>
                </tr>
                <tr>
                    <th scope="row">Not signed</th>
                    <td>The route stopped before the person signed.</td>
                </tr>
            </Table>

            <h2>Registration number</h2>
            <p>
                Every document gets a number as soon as it's created, even as a draft. The number consists of the year and a sequence
                number, for example <Code>2026/000123</Code>. It doesn't change when the document is edited or sent again.
            </p>

            <Related topics={["documents-list", "documents-card", "documents-author"]} />
        </>
    );
}
