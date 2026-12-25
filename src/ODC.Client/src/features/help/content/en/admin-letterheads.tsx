import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-letterheads" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A letterhead adds the organization's name, the date, the number, the signers and other details to a document. The cabinet
                uses it for documents <Ref to="documents-text">written in the editor</Ref>.
            </p>
            <Note>
                A letterhead does not change uploaded files or files made from <Ref to="documents-templates">DOCX templates</Ref>. Those
                files set their own layout.
            </Note>

            <h2>Create a letterhead</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Document types</Ui> → <Ui>Letterheads</Ui> and click <Ui>New letterhead</Ui>.
                </li>
                <li>Enter a name and choose the purpose and the layout of the details.</li>
                <li>Fill in the details of the organization. Empty lines are not printed.</li>
                <li>
                    Click <Ui>View a sample</Ui> and check the layout.
                </li>
                <li>
                    Click <Ui>Save</Ui>.
                </li>
            </Steps>
            <Table caption="Purposes of a letterhead" columns={["Purpose", "What is on it"]}>
                <tr>
                    <th scope="row">General</th>
                    <td>The organization's name. The name of the type, such as “НАКАЗ”, is set in the document type.</td>
                </tr>
                <tr>
                    <th scope="row">For letters</th>
                    <td>The organization's name, address, contacts and EDRPOU code. No type name and no place of issue.</td>
                </tr>
                <tr>
                    <th scope="row">For one document type</th>
                    <td>The organization's name and a fixed type name.</td>
                </tr>
            </Table>
            <p>
                The details are placed as in the layout of DSTU 4163:2020. Check the sample against your organization's own records
                management rules. The font is always the same, and you can't add a picture, such as an emblem or a logo.
            </p>

            <h2>Choose a letterhead for a document type</h2>
            <Steps>
                <li>
                    Open the document type and choose a letterhead in the section <Ui>Letterhead</Ui>.
                </li>
                <li>Tick the details to print.</li>
                <li>If the author should type a detail, click the button with its name. The type gets such a field.</li>
                <li>
                    Click <Ui>Save</Ui>.
                </li>
            </Steps>
            <Table caption="Where the details come from" columns={["Detail", "Source"]}>
                <tr>
                    <th scope="row">Date and index</th>
                    <td>The registration of the document. Until then the letterhead has blank lines.</td>
                </tr>
                <tr>
                    <th scope="row">Addressee</th>
                    <td>The “Addressee” field, otherwise the counterparties of the document.</td>
                </tr>
                <tr>
                    <th scope="row">“На № … від …” (reply to No. … of …)</th>
                    <td>The fields with the number and the date, otherwise the document the letter answers.</td>
                </tr>
                <tr>
                    <th scope="row">Signers</th>
                    <td>The people on the route who sign, with their positions. People invited without an account are not listed.</td>
                </tr>
                <tr>
                    <th scope="row">Prepared by</th>
                    <td>
                        The author of the letter. A phone number appears only if the field “Phone of the person who prepared it” is filled
                        in.
                    </td>
                </tr>
            </Table>

            <h2>Change or remove a letterhead</h2>
            <p>
                Changes do not affect finished files. A file the author makes afterwards gets the new look. You can't delete a letterhead
                that a document type uses. Clear <Ui>Active</Ui> so that nobody chooses it again.
            </p>

            <Related topics={["documents-text", "admin-document-types", "documents-templates", "documents-registration"]} />
        </>
    );
}
