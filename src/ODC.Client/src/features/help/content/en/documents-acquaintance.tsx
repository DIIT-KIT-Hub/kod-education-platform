import { Note, Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-acquaintance" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Once its route is complete, a document can be given to employees to read: to a unit, the whole organization or a few people.
                The cabinet remembers who read it and when, and makes an acknowledgement sheet.
            </p>

            <h2>If you are asked to read a document</h2>
            <Steps>
                <li>
                    Open the document from the notification, the home page or the tab <Ui>Waiting for me</Ui>.
                </li>
                <li>
                    Press <Ui>View</Ui> or <Ui>Download</Ui> and read the file. Until then the confirmation button is not active.
                </li>
                <li>
                    Press <Ui>Acknowledge</Ui> and confirm.
                </li>
            </Steps>
            <p>
                Several documents can be confirmed together: <Ref to="documents-several" />.
            </p>

            <h2>Acknowledgement with a signature</h2>
            <p>
                Sometimes you are asked to sign the acknowledgement. Press <Ui>Acknowledge with a signature</Ui>, read your key, read the
                statement and sign it.
            </p>
            <Note title="This does not sign the document">
                You sign a statement that you have read the document. You neither sign the document itself nor agree with what it says.
            </Note>

            <h2>Send a document to be read</h2>
            <p>
                The author, whoever manages the documents, and whoever may ask the employees of the unit to acknowledge documents can do
                this. The document must be signed or approved.
            </p>
            <Steps>
                <li>
                    In the card <Ui>Employee acknowledgement</Ui> press <Ui>Send for acknowledgement</Ui>.
                </li>
                <li>
                    Find units, positions, groups or people. For a unit, decide whether to add the units under it. The cabinet shows at once
                    how many employees will be asked.
                </li>
                <li>If you need to, set the last day, a note and whether a signature is required.</li>
                <li>
                    Press <Ui>Send for acknowledgement</Ui>.
                </li>
            </Steps>
            <p>
                Up to 2,000 employees of your organization can be asked at once. They will see only this document and its annexes. The
                cabinet does not ask again those who have already read this very file.
            </p>

            <h2>Follow the acknowledgement</h2>
            <p>
                Press <Ui>Acknowledgement sheet</Ui>. You can filter it by unit and status and save it with <Ui>Export</Ui>. For the whole
                sheet on paper, press <Ui>Download PDF</Ui>. On the same page you can:
            </p>
            <ul>
                <li>
                    <Ui>Remind those who have not read it</Ui>, once a day;
                </li>
                <li>
                    <Ui>Add new employees</Ui> who joined the chosen units later;
                </li>
                <li>
                    <Ui>Close the acknowledgement round</Ui> when it is no longer needed.
                </li>
            </ul>
            <Warning>
                A closed acknowledgement round cannot be opened again. Those who did not read the document in time lose the access it gave.
                Those who did will still see it.
            </Warning>

            <Related topics={["documents-decide", "documents-several", "documents-sheet"]} />
        </>
    );
}
