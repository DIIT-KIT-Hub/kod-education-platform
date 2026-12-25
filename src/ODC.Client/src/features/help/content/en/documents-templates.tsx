import { Code, Note, Ref, Related, Steps, Table, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-templates" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You do not have to write the same document from scratch every time. Choose a template and fill in the fields, and the cabinet
                makes the finished file.
            </p>

            <h2>Create a document from a template</h2>
            <Steps>
                <li>
                    Open a new document and choose the <Ui>Document type</Ui>.
                </li>
                <li>
                    In the section <Ui>File</Ui> choose <Ui>Create from a template</Ui>, then the template you need.
                </li>
                <li>Fill in the details, the fields of the document type and the route.</li>
                <li>
                    Press <Ui>Make the document</Ui>. The cabinet saves a draft and shows the file.
                </li>
                <li>
                    Check the file and press <Ui>Send for signing</Ui>.
                </li>
            </Steps>
            <p>
                If there is no <Ui>Create from a template</Ui>, no templates have been added for this document type yet.
            </p>

            <h2>Change a finished document</h2>
            <p>
                Open the draft, correct the fields and press <Ui>Make the document</Ui> again. The new file replaces the previous one. Once the
                document is sent, its file no longer changes.
            </p>
            <Note title="If the document was returned for correction">
                When the new file differs from the signed one, the signatures are annulled. They stay visible on the card of the document, and
                the new file has to be signed.
            </Note>
            <p>
                If the file is a DOCX, conversion to PDF is not set up in the cabinet. Download the file and read it in your own program.
            </p>

            <h2>Prepare a template</h2>
            <p>You need the permission to manage document types.</p>
            <Steps>
                <li>Create the document in a word processor and save it as DOCX.</li>
                <li>
                    Where the data should be, write the mark of a field in double curly braces, for example <Code>{"{{title}}"}</Code>.
                </li>
                <li>
                    Open the document type and press <Ui>Add a template</Ui>.
                </li>
                <li>Choose the file, check the name and save the template.</li>
            </Steps>
            <Table caption="Examples of marks" columns={["Mark", "What the document will show"]}>
                <tr>
                    <th scope="row">
                        <Code>{"{{title}}"}</Code>
                    </th>
                    <td>The title of the document.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>{"{{number}}"}</Code>
                    </th>
                    <td>The registration number.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>{"{{date_long}}"}</Code>
                    </th>
                    <td>The day of registration with the month in words, in Ukrainian.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>{"{{signer1_name}}"}</Code>
                    </th>
                    <td>The full name of the first signer of the route.</td>
                </tr>
            </Table>
            <p>
                All the marks, including the <Ref to="documents-fields">custom fields</Ref> of the type, are on the page of the type under{" "}
                <Ui>Fields you can put into a template</Ui>.
            </p>
            <Tip>Copy the mark from the page of the document type, so there is no mistake in it.</Tip>

            <h2>Correct unknown fields</h2>
            <p>
                A template may be marked <Ui>Unknown fields</Ui>. This means the cabinet does not know what data to put there. Authors do not
                see such a template. Correct the mark in the file and upload it again, or add the field to the document type.
            </p>
            <p>
                A template that documents were made from cannot be deleted. Press the pencil button and clear <Ui>Active</Ui>.
            </p>

            <Related topics={["documents-text", "documents-fields", "admin-document-types"]} />
        </>
    );
}
