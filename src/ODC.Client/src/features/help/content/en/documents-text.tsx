import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-text" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You can write a short document, such as an application or a memo, right in the cabinet. The cabinet makes the PDF file
                itself.
            </p>

            <h2>Write a document</h2>
            <Steps>
                <li>
                    Open a new document and in the section <Ui>File</Ui> choose <Ui>Write the text</Ui>.
                </li>
                <li>Write or paste the text, or start with a ready-made one.</li>
                <li>Fill in the details and add people to the route.</li>
                <li>
                    Press <Ui>Make the document</Ui>. The cabinet saves a draft and shows the file.
                </li>
                <li>
                    Check the file and press <Ui>Send for signing</Ui>.
                </li>
            </Steps>

            <h2>Start with a ready-made text</h2>
            <p>
                Every type the cabinet has from the start comes with a beginning of its text, in Ukrainian. Choose the{" "}
                <Ui>Document type</Ui> and press <Ui>Start with a ready-made text</Ui> above the empty sheet.
            </p>
            <p>
                Replace every text in square brackets, for example “[вкажіть строк]”, with your own data. Delete what you do not need. If
                such places are left, the cabinet asks you before the document is sent.
            </p>
            <Note title="A ready-made text is not an approved form">
                It is an ordinary text that makes it easier to begin. Check that it follows the rules of your organization.
            </Note>

            <h2>Format the text</h2>
            <p>The buttons above the text add:</p>
            <ul>
                <li>headings of three sizes;</li>
                <li>bold, italic and underlined text;</li>
                <li>bulleted and numbered lists;</li>
                <li>alignment to an edge, to the centre or to both edges;</li>
                <li>simple tables.</li>
            </ul>
            <p>
                If the document type has a <Ref to="admin-letterheads">letterhead</Ref>, the cabinet prints the organization's name, the
                date, the number, the heading and the signers itself. Do not repeat them in the text.
            </p>
            <p>
                Pictures, links and colours of a pasted text go away, and the words stay. If you need them, prepare the file in your own
                program and upload it.
            </p>

            <h2>Correct the text</h2>
            <p>
                You can change the text while the document is a draft. After a change press <Ui>Make the document</Ui> again. A document
                that was sent cannot be changed until it is returned for correction or you withdraw it.
            </p>
            <p>If the text of a returned document changes, its signatures are annulled and the signers sign the new file.</p>

            <Related topics={["documents-create", "documents-templates", "documents-edit", "admin-letterheads"]} />
        </>
    );
}
