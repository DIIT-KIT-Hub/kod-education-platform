import { Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-archive" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The author can archive and delete a document. So can people with the “Manage documents” permission: usually the head of the
                organization, records clerks and system administrators.
            </p>
            <Table caption="Differences between archiving and deleting" columns={["Action", "For which documents", "Can it be undone"]}>
                <tr>
                    <th scope="row">Archiving</th>
                    <td>Signed, approved and rejected documents, and drafts with annulled signatures.</td>
                    <td>Yes, at any time. The files and signatures are kept.</td>
                </tr>
                <tr>
                    <th scope="row">Deleting</th>
                    <td>Documents that nobody has ever signed, except approved ones.</td>
                    <td>No. The document and its file are gone for good.</td>
                </tr>
            </Table>

            <h2>Move to the archive</h2>
            <p>
                The archive takes finished documents off the working tabs of the list. Open the document and click{" "}
                <Ui>Move to the archive</Ui>. The cabinet does it at once, without a question.
            </p>
            <p>
                From then on, the document is only on the <Ui>Archive</Ui> tab. The same people as before have access to it.
            </p>

            <h2>Restore from the archive</h2>
            <Steps>
                <li>
                    On the “Documents” page, open the <Ui>Archive</Ui> tab.
                </li>
                <li>Find the document and click its title.</li>
                <li>
                    Click <Ui>Restore from the archive</Ui>.
                </li>
            </Steps>
            <p>The document gets the status it had before the archive and returns to its tabs.</p>

            <h2>Delete a document</h2>
            <Steps>
                <li>
                    Open the document and click <Ui>Delete</Ui>.
                </li>
                <li>Confirm in the “Delete the document?” window.</li>
            </Steps>
            <Warning>A deleted document and its file can't be restored. If you may still need the file, download it first.</Warning>

            <h2>If the button you need isn't there</h2>
            <p>The buttons depend on the document and your permissions:</p>
            <ul>
                <li>
                    There's no <Ui>Delete</Ui> button — someone has signed the document before, it's approved, or it's in the archive.
                </li>
                <li>
                    There's no <Ui>Move to the archive</Ui> button — the document is still in progress, or it's a draft without signatures.
                    Delete such a draft.
                </li>
                <li>
                    Both are missing — the document is still in progress or someone else created it. Wait until it's complete or contact its
                    author.
                </li>
            </ul>

            <Related topics={["documents-lifecycle", "documents-list", "documents-files"]} />
        </>
    );
}
