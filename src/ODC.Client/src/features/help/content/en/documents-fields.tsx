import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-fields" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Besides the title and the description, a document can have the custom fields of its type, tags and links to other documents.
                All of it is shown on the <Ref to="documents-card">document page</Ref>.
            </p>

            <h2>Fill in the custom fields</h2>
            <p>
                Choose a document type, and its fields appear under the description: the counterparty, the amount or the end date, for
                example. Your organization's administrator decides which fields there are. Fields with an asterisk are required: without
                them you can't save even a draft.
            </p>
            <p>
                When you create a document <Ref to="documents-templates">from a template</Ref>, the fields it contains stand right under the
                template.
            </p>
            <p>
                Some types have a default route. The cabinet adds it to a new document if you haven't made a route yourself yet. You can
                change its stages and participants.
            </p>

            <h2>Add tags</h2>
            <p>
                A tag is a word or a short phrase that makes the document easy to find. Type it in the <Ui>Tags</Ui> field and press Enter.
                As you type, the cabinet suggests tags already used in the documents you can see.
            </p>
            <p>
                A document can have up to 10 tags of up to 40 characters each. Click a tag on the document page to see all documents with
                it, or use the <Ref to="documents-filters">filters of the document list</Ref>.
            </p>

            <h2>Link documents</h2>
            <Steps>
                <li>
                    Open the document and click <Ui>Link a document</Ui> on the <Ui>Linked documents</Ui> card.
                </li>
                <li>Choose how the documents are related.</li>
                <li>Type at least two characters of the title or number and choose the document.</li>
                <li>
                    Click <Ui>Link</Ui>.
                </li>
            </Steps>
            <Table caption="Kinds of links" columns={["On the page of your document", "On the page of the other document"]}>
                <tr>
                    <th scope="row">Related to</th>
                    <td>Related to</td>
                </tr>
                <tr>
                    <th scope="row">Replaces</th>
                    <td>Replaced by</td>
                </tr>
                <tr>
                    <th scope="row">Annex to</th>
                    <td>Has an annex</td>
                </tr>
                <tr>
                    <th scope="row">Reply to</th>
                    <td>Answered in</td>
                </tr>
            </Table>
            <Note>
                A link doesn't give access. Everyone sees only the documents they can open, so the list may differ from person to person.
            </Note>

            <h2>Who can change this</h2>
            <p>
                You change fields and tags in the editor while the document is <Ref to="documents-edit">a draft or declined</Ref>. Whoever
                can edit a document adds and removes its links. A link is removed on the page of the document it was made from.
            </p>

            <Related topics={["documents-create", "documents-filters", "documents-card"]} />
        </>
    );
}
