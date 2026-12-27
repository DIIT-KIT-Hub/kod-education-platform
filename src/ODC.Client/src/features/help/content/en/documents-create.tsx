import { Figure, Ref, Related, Steps, Table, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-create" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A document consists of a file, its details and a route — the people who will approve, sign or read it. Start with a finished
                file.
            </p>
            <Steps>
                <li>
                    Open <Ui>Document workflow</Ui> → <Ui>Documents</Ui> and click <Ui>New document</Ui>. The home page has the same button.
                </li>
                <li>Drag the file into the field at the top of the form, or click the field and choose a file.</li>
                <li>Fill in the details: title, document type, unit and, if needed, a description.</li>
                <li>
                    Add <Ref to="documents-route">participants of the route</Ref> or choose a{" "}
                    <Ref to="documents-saved-routes">saved route</Ref>.
                </li>
                <li>
                    Click <Ui>Create and send for signing</Ui>. If the route has no signers, the button says{" "}
                    <Ui>Create and send along the route</Ui>.
                </li>
            </Steps>
            <p>
                The cabinet opens the page of the new document and notifies the people of the first stage. If the document isn't ready yet,
                click <Ui>Save draft</Ui>. You can save a draft without a route.
            </p>
            <Figure
                name="documents-new"
                alt="The form of a new document: a field for the file and the details — title, document type, unit and description."
                caption="If the title is empty, the cabinet fills it in from the file name."
            />

            <h2>Which files you can add</h2>
            <p>One file of up to 25 MB. The cabinet accepts these types:</p>
            <ul>
                <li>PDF;</li>
                <li>Microsoft Office documents: DOC, DOCX, XLS, XLSX, PPT, PPTX;</li>
                <li>other documents and texts: ODT, ODS, RTF, TXT, XML;</li>
                <li>JPG, JPEG and PNG images, and ZIP archives.</li>
            </ul>
            <Tip>
                Choose a PDF if you can: people read it page by page right in the cabinet. The participants of the route have to download
                Office, ODT, ODS, RTF and ZIP files.
            </Tip>

            <p>
                The cabinet can also make the file itself: <Ref to="documents-templates">from a template</Ref> or{" "}
                <Ref to="documents-text">from a text you write</Ref>.
            </p>

            <h2>Details</h2>
            <p>
                Required fields are marked with an asterisk. Under some empty fields the cabinet may suggest{" "}
                <Ref to="documents-capture">data from the file</Ref>.
            </p>
            <Table caption="Details of a document" columns={["Field", "What to enter"]}>
                <tr>
                    <th scope="row">Title</th>
                    <td>A short title that people will recognize in the list. Up to 300 characters.</td>
                </tr>
                <tr>
                    <th scope="row">Document type</th>
                    <td>
                        An order, a contract, an application or another type. “Memo” is selected at first. A type can add{" "}
                        <Ref to="documents-fields">custom fields</Ref> to the form and fill in the route.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Unit</th>
                    <td>The unit on whose behalf you create the document. The unit of your main position is selected at first.</td>
                </tr>
                <tr>
                    <th scope="row">Description</th>
                    <td>An explanation for the participants of the route. Up to 4,000 characters.</td>
                </tr>
                <tr>
                    <th scope="row">Tags</th>
                    <td>Words that make the document easy to find. Optional.</td>
                </tr>
            </Table>
            <p>
                The unit isn't the addressee of the document. It affects <Ref to="documents-visibility">who can see the document</Ref>, and
                only the people on the route decide on it.
            </p>

            <h2>If the document can't be saved</h2>
            <p>The cabinet explains the reason under the field or in a message.</p>
            <Table caption="Messages when you create a document" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“This file type is not supported. …”</th>
                    <td>Save the file as one of the types listed above, for example as a PDF.</td>
                </tr>
                <tr>
                    <th scope="row">“The file is larger than 25 MB. Choose a smaller one.”</th>
                    <td>Make the file smaller, for example by compressing its images.</td>
                </tr>
                <tr>
                    <th scope="row">“The content of the file … does not match its type.”</th>
                    <td>Open the file in your own program and save it again. Don't change the extension by hand.</td>
                </tr>
                <tr>
                    <th scope="row">“The file contains malicious code and can't be saved.”</th>
                    <td>Don't open this file. Scan your computer with an antivirus and tell the administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“The file can't be checked for malicious code right now…”</th>
                    <td>Try again in a minute. If the message keeps appearing, contact the administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“Your space for document files is used up…”</th>
                    <td>Delete drafts you no longer need or contact the administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“Some participants of the route are blocked…”</th>
                    <td>Remove these people from the route or change their role.</td>
                </tr>
            </Table>

            <Related topics={["documents-route", "documents-saved-routes", "documents-author"]} />
        </>
    );
}
