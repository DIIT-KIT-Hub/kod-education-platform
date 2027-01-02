import { Note, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-cases" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A file gathers the completed documents of one matter and sets how long they are kept. The list of an organization's files
                for a year is called the file plan. A records clerk or the head of the organization keeps it.
            </p>

            <h2>Draw up the file plan</h2>
            <Steps>
                <li>
                    On the “Files” page, click <Ui>New file</Ui>.
                </li>
                <li>Enter the year, the index, the title and the unit.</li>
                <li>Choose how long to keep the documents and name the article of the schedule.</li>
                <li>
                    Click <Ui>Save the file</Ui>.
                </li>
            </Steps>
            <p>
                Next year, there's no need to enter everything again. The <Ui>Copy to the next year</Ui> button copies the open files that
                you keep. The documents stay in their files.
            </p>

            <h2>Add a document to a file</h2>
            <p>Only signed and approved documents go into a file. Annexes move together with their main document.</p>
            <Steps>
                <li>
                    Open the document and click <Ui>Add to a file</Ui> in the “File” section.
                </li>
                <li>Find the file by its index or title and choose it.</li>
                <li>
                    Click <Ui>Add to a file</Ui>.
                </li>
            </Steps>
            <p>
                To add several documents at once, open the <Ui>All accessible</Ui> or <Ui>Archive</Ui> tab of the list. Click{" "}
                <Ui>Sort into files</Ui> and tick up to 50 documents.
            </p>

            <h2>Close a file</h2>
            <p>
                When the year is over, open the file and click <Ui>Close the file</Ui>. The retention period is counted from 1 January of
                the next year.
            </p>
            <Warning>A closed file can't be opened again, and its documents can't be moved.</Warning>

            <h2>Transfer a file to the archive</h2>
            <p>
                In a closed file, click <Ui>Prepare the archive package</Ui> and download it on the{" "}
                <Ref to="exchange">Files and imports</Ref> page. It holds the inventory, the contents and the signatures of all the
                documents. After the handover, click <Ui>Transferred to the archive</Ui>.
            </p>
            <Note>A transferred file can't be added to an act of destruction. Its documents stay in the cabinet.</Note>

            <h2>Watch over long-term storage</h2>
            <Table caption="What the “Long-term storage” page shows" columns={["Tab", "What is on it"]}>
                <tr>
                    <th scope="row">Signature dates</th>
                    <td>Documents whose signatures may be hard to verify later.</td>
                </tr>
                <tr>
                    <th scope="row">Damaged files</th>
                    <td>Documents whose content or signature has changed or can't be read.</td>
                </tr>
            </Table>
            <p>
                The dates of the signatures are estimates: the cabinet neither changes nor renews the signatures themselves. If a document
                is damaged, tell the server administrator: they may have a backup.
            </p>

            <h2>Verify the evidence of preservation</h2>
            <p>
                If the server administrator turned time-stamps on, the cabinet creates evidence for every closed file by itself. It proves
                that the documents in the file existed and haven't changed since the first time-stamp. The cabinet renews the evidence in
                advance, while the certificate of the time-stamping service is in force.
            </p>
            <Steps>
                <li>Open a closed file and find the “Evidence of preservation” section.</li>
                <li>
                    Click <Ui>Verify the evidence</Ui>. The cabinet reads every document in the file, so a large file takes longer.
                </li>
            </Steps>
            <Note>
                The evidence doesn't extend the validity of the signatures, nor does it make an invalid signature valid. It doesn't cover
                annulled signatures. The archive package holds the evidence record in the RFC 4998 format and explains how to verify it
                without the cabinet.
            </Note>

            <h2>The long-term copy of a signed document</h2>
            <p>
                The service that issues time-stamps has a certificate too, and one day it ends. So that the signatures can be verified after
                that, the cabinet may keep a long-term copy beside the original. It adds validation data and an archive time-stamp to the
                copy, and later adds a new one in good time. The original doesn't change.
            </p>
            <p>The cabinet makes a copy by itself when:</p>
            <ul>
                <li>the server administrator turned long-term copies on;</li>
                <li>the document is in a closed file that is kept longer than the signatures can be verified without a copy;</li>
                <li>the cabinet supports the signature format: a PDF with the signature inside and, if turned on, CAdES, XAdES and ASiC.</li>
            </ul>
            <p>
                Open the document and find the <Ui>Long-term storage</Ui> section. There you can download the original and the copy and see
                the date of the next extension. If there is no copy, the reason is given there. When a signature is verified many years
                later, use the copy.
            </p>
            <Note>
                A copy doesn't make an invalid signature valid. If the cabinet didn't extend it before the certificate of the time-stamping
                service ended, it can't be extended any more.
            </Note>
            <p>
                When the retention period is over, draw up an <Ref to="documents-destruction">act of destruction</Ref>.
            </p>

            <Related topics={["documents-destruction", "documents-archive", "documents-filters"]} />
        </>
    );
}
