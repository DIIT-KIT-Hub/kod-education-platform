import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-registration" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A registration journal lists the documents the organization received, sent or made for itself. Every entry has an index and
                a date. Indexes follow one another without gaps and start again from one every year.
            </p>

            <h2>Register an incoming document</h2>
            <Steps>
                <li>
                    Open <Ui>Journals</Ui> in the menu and click <Ui>Register an incoming document</Ui>.
                </li>
                <li>Add the scan or the electronic file.</li>
                <li>
                    Enter the correspondent and the number and date written on the document. You can choose the correspondent from the
                    directory.
                </li>
                <li>Choose the document type, the journal and the unit the document belongs to.</li>
                <li>
                    Click <Ui>Register</Ui>.
                </li>
            </Steps>
            <p>
                The cabinet reads the file and suggests the number, date, correspondent and type under the empty fields. To learn how to use
                the suggestions, see <Ref to="documents-capture">Data from the file</Ref>.
            </p>
            <p>
                If a document of this correspondent with the same number and date is already registered, the cabinet tells you its index and
                makes no second entry.
            </p>

            <h2>Register an outgoing or internal document</h2>
            <p>
                Open the card of the document and click <Ui>Register</Ui> in the block <Ui>Registration</Ui>. For an outgoing one you can
                name the incoming document it answers. Annexes are registered together with the main document.
            </p>
            <p>
                Documents of some types get their number only when they are registered. Once their route ends, they appear under{" "}
                <Ui>Waiting for registration</Ui>, unless a journal registered them by itself.
            </p>
            <Note>
                The index and the date of registration can't be changed, and a registered document can't be deleted. Check the journal
                before you click.
            </Note>

            <h2>Correct the details</h2>
            <p>
                You can change the correspondent, the summary and the number of sheets and annexes: click <Ui>Change the details</Ui> on the
                card of the document.
            </p>

            <h2>Find a document in a journal</h2>
            <p>
                Open the journal. Search by the index, title, summary or the correspondent's number, or choose the dates of registration.
                The buttons <Ui>Export CSV</Ui> and <Ui>Export XLSX</Ui> save the entries found to a file.
            </p>
            <p>
                A journal shows every index. If you have no access to a document, it says “No access to the document” instead of the
                details.
            </p>

            <Related topics={["documents-counterparties", "documents-fields", "admin-registration-journals"]} />
        </>
    );
}
