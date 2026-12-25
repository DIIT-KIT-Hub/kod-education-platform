import { Note, Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-deadlines" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A deadline tells the participants by which day their decision is expected. It blocks nothing: a document can still be
                signed, approved or declined after it.
            </p>

            <h2>Set the deadline of a stage</h2>
            <ol>
                <li>
                    Open the <Ref to="documents-route">document's route</Ref> while creating or editing the document.
                </li>
                <li>Under the participants of a stage, fill in the deadline field: from 1 to 365 calendar days.</li>
                <li>Leave the field empty if you need no deadline.</li>
            </ol>
            <p>
                The days are counted from the moment the stage opens, not from when the document was sent. The deadline is the end of the
                last day, Kyiv time. For example, if a 3-day stage opens on Monday, people can act until the end of Thursday.
            </p>
            <p>
                <Ref to="documents-saved-routes">Saved routes</Ref> keep the deadlines too.
            </p>

            <h2>When reminders come</h2>
            <ul>
                <li>To the participants: a day before the deadline and on the last day.</li>
                <li>Once the deadline has passed: to the participants and the author once a day, five times at most.</li>
            </ul>
            <p>
                The server's administrator can change these numbers. There are no reminders on the day a document reaches someone or its
                deadline is changed.
            </p>

            <h2>Change the deadline of the current stage</h2>
            <ol>
                <li>
                    On the <Ref to="documents-card">document's page</Ref>, click <Ui>Change deadline</Ui> or <Ui>Set deadline</Ui>.
                </li>
                <li>Choose the new day and give the reason.</li>
                <li>
                    Click <Ui>Save deadline</Ui>.
                </li>
            </ol>
            <p>
                The author and people who manage documents can do this. Everyone the document waits for gets a notification with the reason,
                and the change stays in the <Ref to="documents-history">document's history</Ref>.
            </p>

            <h2>Find overdue documents</h2>
            <p>
                In the document list, click <Ui>Overdue</Ui>. When the page has documents with a deadline, the <Ui>Deadline</Ui> column
                appears, and you can sort the list by it.
            </p>
            <Note>Documents sent before deadlines were introduced have none. The author can set one on the document's page.</Note>

            <Related topics={["documents-route", "documents-author", "notifications-kinds"]} />
        </>
    );
}
