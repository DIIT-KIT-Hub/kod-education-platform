import { Note, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-destruction" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Documents are destroyed only under an act. One person draws it up, and two others approve it: the expert and the head. None
                of them can act for another.
            </p>
            <Table caption="Who does what" columns={["Person", "What they do", "Permission needed"]}>
                <tr>
                    <th scope="row">Preparer</th>
                    <td>Chooses the files and draws up the act.</td>
                    <td>File plan</td>
                </tr>
                <tr>
                    <th scope="row">Expert</th>
                    <td>Checks that the documents are no longer needed.</td>
                    <td>File plan</td>
                </tr>
                <tr>
                    <th scope="row">Head</th>
                    <td>Decides whether the documents may be destroyed.</td>
                    <td>Destruction of documents</td>
                </tr>
            </Table>

            <h2>Draw up an act</h2>
            <Steps>
                <li>
                    On the “Files” page, open <Ui>Retention period over</Ui> and click <Ui>Draw up an act of destruction</Ui>.
                </li>
                <li>Tick the files and review the act.</li>
                <li>
                    Click <Ui>Send for approval</Ui>.
                </li>
            </Steps>

            <p>
                A file with a contract still in force cannot be destroyed. Wait until the term of the contract ends, or mark in its card
                that it was carried out or terminated.
            </p>

            <h2>Approve or decline an act</h2>
            <p>
                The acts that wait for you are on the “Acts of destruction” page under the <Ui>Waiting for me</Ui> button. The cabinet sends
                no separate notification. Open the act, look through every file, then approve the act or decline it with a reason. To
                approve, you may be asked for a code or a passkey.
            </p>

            <h2>Destroy the documents</h2>
            <p>An approved act is executed by the person who drew it up or by the head who approved it. They have 30 days.</p>
            <Steps>
                <li>
                    In the act, click <Ui>Destroy the documents</Ui>.
                </li>
                <li>Type the number of the act.</li>
                <li>
                    Click <Ui>Destroy for good</Ui>.
                </li>
            </Steps>
            <Warning>
                Destruction that has begun can't be stopped, and the documents can't be recovered in the cabinet. Older backups of the
                server still hold them until those backups are deleted.
            </Warning>
            <p>
                The act, the numbers and titles of the documents and the entries of the audit log remain. The page of a linked document
                names the act.
            </p>

            <h2>Forbid destruction</h2>
            <p>
                If documents are needed for a dispute, an inspection or a request, open the file or the document and click{" "}
                <Ui>Forbid destruction</Ui>. Enter the reason. A hold on one document protects the whole file. People with the “Destruction
                of documents” permission place and lift holds.
            </p>

            <h2>Why a file is not in the list</h2>
            <ul>
                <li>It isn't closed yet, or its retention period isn't over.</li>
                <li>It's kept permanently or has been transferred to the archive.</li>
                <li>It's already in another act.</li>
            </ul>
            <Note>
                The act isn't signed electronically in the cabinet. If your organization needs a signed act, create it as an ordinary{" "}
                <Ref to="documents-create">document</Ref>.
            </Note>

            <Related topics={["documents-cases", "documents-archive", "documents-overview"]} />
        </>
    );
}
