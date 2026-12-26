import { Figure, Ref, Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "documents-card" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To open the page, click a document's title in the list or a notification about it. At the top you see the title, status,
                type and the buttons you can use now.
            </p>
            <Figure
                name="documents-card"
                alt="A document's page: title, status, action buttons, the file, the details, and the route with each person's status."
                caption="The route shows who has done their part and whom the document is waiting for."
            />

            <h2>Cards on the page</h2>
            <p>Signatures, annulled signatures and earlier declines have cards only when there are any.</p>
            <Table caption="Cards on a document's page" columns={["Card", "What it holds"]}>
                <tr>
                    <th scope="row">Document file</th>
                    <td>
                        The original without signatures and the “Document with all signatures”. You can read a PDF, an image or a text right
                        here in the cabinet.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Document route</th>
                    <td>The stages with each person's position, role, status and date of decision. “Now” marks the current stage.</td>
                </tr>
                <tr>
                    <th scope="row">Details</th>
                    <td>The registration number, unit, author, dates, description, the custom fields of the type and tags.</td>
                </tr>
                <tr>
                    <th scope="row">Signatures</th>
                    <td>Who signed, when and with which certificate, the result of the check, and the signature files.</td>
                </tr>
                <tr>
                    <th scope="row">Annulled signatures</th>
                    <td>Signatures that no longer count, the reason, and the version of the document they signed.</td>
                </tr>
                <tr>
                    <th scope="row">Declined earlier</th>
                    <td>Decisions to decline after which the author changed the document or sent it again.</td>
                </tr>
                <tr>
                    <th scope="row">Linked documents</th>
                    <td>
                        What this document replaces, belongs to or answers. Learn more: <Ref to="documents-fields" />.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Comments</th>
                    <td>
                        The discussion of the document, once it was sent. Learn more: <Ref to="documents-comments" />.
                    </td>
                </tr>
                <tr>
                    <th scope="row">History</th>
                    <td>
                        What happened to the document and when. Learn more: <Ref to="documents-history" />.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Views</th>
                    <td>Who opened the document. Only the author and people who manage documents see it.</td>
                </tr>
            </Table>

            <h2>Action buttons</h2>
            <p>The buttons depend on the document's status and your part in it:</p>
            <ul>
                <li>
                    a signer whose turn has come can <Ref to="documents-sign">sign the document</Ref> or{" "}
                    <Ref to="documents-reject">decline</Ref>;
                </li>
                <li>
                    a person asked to approve or acknowledge can{" "}
                    <Ref to="documents-decide">approve or decline the document, or confirm that they have read it</Ref>;
                </li>
                <li>
                    the author can <Ref to="documents-edit">edit the document</Ref> and{" "}
                    <Ref to="documents-author">send it along its route or withdraw it</Ref>;
                </li>
                <li>
                    the author and people who manage the organization's documents can{" "}
                    <Ref to="documents-archive">archive or delete the document</Ref>.
                </li>
            </ul>

            <h2>The “Verified” mark</h2>
            <p>
                “Verified” next to a signature means that the cabinet itself checked the signature, the document and the certificate. Only
                old signatures, accepted without such a check, are “Not verified”. Download the file with such a signature and{" "}
                <Ref to="signing-verify">verify it</Ref>.
            </p>

            <h2>If there are many participants</h2>
            <p>
                The route and the signatures are shown ten at a time. To find a person on the route, type their name or position. Among the
                signatures, type a last name, first name or taxpayer ID.
            </p>

            <h2>If the document doesn't open</h2>
            <p>
                “Document not found” means that the document was deleted or you don't have access to it. Also check that you're in the right
                organization.
            </p>

            <Related topics={["documents-files", "documents-lifecycle", "documents-visibility"]} />
        </>
    );
}
