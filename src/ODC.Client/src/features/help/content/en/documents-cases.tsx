import { Note, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-cases" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A case gathers the completed documents of one matter and sets how long they are kept. The list of an organization's cases
                for a year is called the nomenclature. A records clerk or the head of the organization keeps it.
            </p>

            <h2>Draw up the nomenclature</h2>
            <Steps>
                <li>
                    On the “Cases” page, click <Ui>New case</Ui>.
                </li>
                <li>Enter the year, the index, the title and the unit.</li>
                <li>Choose how long to keep the documents and name the article of the schedule.</li>
                <li>
                    Click <Ui>Save the case</Ui>.
                </li>
            </Steps>
            <p>
                Next year, there's no need to enter everything again. The <Ui>Copy to the next year</Ui> button copies the open cases that
                you keep. The documents stay in their cases.
            </p>

            <h2>Put a document into a case</h2>
            <p>Only signed and approved documents go into a case. Annexes move together with their main document.</p>
            <Steps>
                <li>
                    Open the document and click <Ui>Put into a case</Ui> in the “Case” section.
                </li>
                <li>Find the case by its index or title and choose it.</li>
                <li>
                    Click <Ui>Put into a case</Ui>.
                </li>
            </Steps>
            <p>
                To file several documents, open the <Ui>All accessible</Ui> or <Ui>Archive</Ui> tab of the list. Click{" "}
                <Ui>File into cases</Ui> and tick up to 50 documents.
            </p>

            <h2>Close a case</h2>
            <p>
                When the year is over, open the case and click <Ui>Close the case</Ui>. The retention period is counted from 1 January of
                the next year.
            </p>
            <Warning>A closed case can't be opened again, and its documents can't be moved.</Warning>

            <h2>Transfer a case to the archive</h2>
            <p>
                In a closed case, click <Ui>Download the archive package</Ui>. It holds the inventory, the files and the signatures of all
                the documents. After the handover, click <Ui>Transferred to the archive</Ui>.
            </p>
            <Note>A transferred case can't be added to an act of destruction. Its documents stay in the cabinet.</Note>

            <h2>Watch over long-term storage</h2>
            <Table caption="What the “Long-term storage” page shows" columns={["Tab", "What is on it"]}>
                <tr>
                    <th scope="row">Signature dates</th>
                    <td>Documents whose signatures may be hard to verify later.</td>
                </tr>
                <tr>
                    <th scope="row">Damaged files</th>
                    <td>Documents whose file or signature has changed or can't be read.</td>
                </tr>
            </Table>
            <p>
                The dates of the signatures are estimates: the cabinet neither changes nor renews the signatures themselves. If a file is
                damaged, tell the server administrator: they may have a backup.
            </p>

            <h2>Verify the evidence of preservation</h2>
            <p>
                If the server administrator turned time-stamps on, the cabinet creates evidence for every closed case by itself. It proves
                that the files of the case existed and haven't changed since the first time-stamp. The cabinet renews the evidence in
                advance, while the certificate of the time-stamping service is in force.
            </p>
            <Steps>
                <li>Open a closed case and find the “Evidence of preservation” section.</li>
                <li>
                    Click <Ui>Verify the evidence</Ui>. The cabinet reads every file of the case, so a large case takes longer.
                </li>
            </Steps>
            <Note>
                The evidence doesn't extend the validity of the signatures, nor does it make an invalid signature valid. It doesn't cover
                annulled signatures. The archive package holds the evidence record in the RFC 4998 format and explains how to verify it
                without the cabinet.
            </Note>
            <p>
                When the retention period is over, draw up an <Ref to="documents-destruction">act of destruction</Ref>.
            </p>

            <Related topics={["documents-destruction", "documents-archive", "documents-filters"]} />
        </>
    );
}
