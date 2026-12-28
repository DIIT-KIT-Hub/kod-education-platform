import { Code, Kbd, Note, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-files" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You download files on the document's page. They're available to everyone who{" "}
                <Ref to="documents-visibility">can see the document</Ref>.
            </p>
            <Table caption="Files you can download" columns={["What you need", "Where to download it"]}>
                <tr>
                    <th scope="row">The original without signatures</th>
                    <td>
                        In the “Document file” card, click <Ui>Download</Ui> next to the file name.
                    </td>
                </tr>
                <tr>
                    <th scope="row">The document with all signatures</th>
                    <td>
                        In the same card, click <Ui>Download</Ui> in the “Document with all signatures” row.
                    </td>
                </tr>
                <tr>
                    <th scope="row">The version after a certain signature</th>
                    <td>
                        In the “Signatures” card, click <Ui>Version after this signature</Ui> in the person's row.
                    </td>
                </tr>
            </Table>
            <p>To pass a signed document on to someone else, take the file with all signatures.</p>

            <h2>Read a file in the cabinet</h2>
            <p>
                Click <Ui>View</Ui> in the “Document file” card. The cabinet shows PDFs, JPG and PNG images, and TXT and XML texts. Download
                files of other formats.
            </p>
            <ul>
                <li>
                    The pages of a PDF are one under another. To go to a certain page, type its number and press <Kbd>Enter</Kbd>. Links and
                    form fields in the file don't work.
                </li>
                <li>
                    An image fits the width of the window. Press <Kbd>+</Kbd> and <Kbd>−</Kbd> to change its size, and <Kbd>0</Kbd> to go
                    back to the original one.
                </li>
                <li>Only the first 200 KB of a long text are shown. The cabinet tells you that this isn't the whole file.</li>
            </ul>
            <p>Download the PDF and open it in your own program if:</p>
            <ul>
                <li>you see the message “Could not show all of the content”;</li>
                <li>the cabinet warns you of hidden layers, print-only content or embedded files;</li>
                <li>the file is protected with a password or has more than 2,000 pages.</li>
            </ul>

            <h2>What's inside a signed file</h2>
            <p>
                The file type depends on the signature format the author chose. The examples in the table are for the documents{" "}
                <Code>contract.pdf</Code> and <Code>contract.docx</Code>.
            </p>
            <Table caption="Signed files by signature format" columns={["Format", "Example name", "What's in the file"]}>
                <tr>
                    <th scope="row">PAdES</th>
                    <td>
                        <Code>contract.pdf</Code>
                    </td>
                    <td>An ordinary PDF with the signatures kept inside. Any PDF program opens it.</td>
                </tr>
                <tr>
                    <th scope="row">CAdES</th>
                    <td>
                        <Code>contract.docx.p7s</Code>
                    </td>
                    <td>The document with its signatures, or only the signatures if the author chose to keep them in a separate file.</td>
                </tr>
                <tr>
                    <th scope="row">ASiC-E</th>
                    <td>
                        <Code>contract.asice</Code>
                    </td>
                    <td>A container that holds the document and all signatures.</td>
                </tr>
            </Table>
            <Note>
                If CAdES signatures are kept separately from the document, pass on both files: the original and the <Code>.p7s</Code> file.
                Without the original, the signatures can't be verified.
            </Note>
            <p>
                Older documents in the XAdES and ASiC-S formats have no common file. Download each person's signature with the{" "}
                <Ui>Signature file</Ui> button in the “Signatures” card.
            </p>

            <h2>Verify a downloaded file</h2>
            <p>
                Open <Ui>Document workflow</Ui> → <Ui>Sign a file</Ui> and go to the <Ui>Verify</Ui> tab. Learn more:{" "}
                <Ref to="signing-verify" />.
            </p>

            <Related topics={["signing-verify", "signing-formats", "documents-card"]} />
        </>
    );
}
