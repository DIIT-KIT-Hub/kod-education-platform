import { Note, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-reassignment" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>If an employee has left or moved to another job, hand their documents to another person in one action.</p>

            <h2>Replace a participant</h2>
            <Steps>
                <li>
                    On the “Documents overview” page, click <Ui>Replace a participant</Ui>.
                </li>
                <li>Choose who is replaced and who will act.</li>
                <li>Look through the documents waiting for this person.</li>
                <li>
                    Click <Ui>Replace in documents</Ui> and confirm.
                </li>
                <li>If the cabinet asks, confirm that it's you with a code or a passkey.</li>
            </Steps>
            <p>Up to 500 documents are changed at a time. If there are more, repeat the replacement.</p>

            <h2>What changes</h2>
            <p>
                The new person takes the same place: the stage, the role and the deadline stay. They are notified, and the replacement is shown
                in the document's history. Completed steps and signatures don't change.
            </p>

            <h2>Why a document was left unchanged</h2>
            <ul>
                <li>The new person is already on the route of this document.</li>
                <li>They lack the permission for this action.</li>
                <li>The document is being signed right now. Repeat the replacement a little later.</li>
            </ul>
            <Note>You don't need a replacement for a vacation: record an absence and choose a substitute.</Note>

            <Related topics={["profile-absence", "documents-overview", "documents-history"]} />
        </>
    );
}
