import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-decide" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The author may ask you to approve a document or to read it. You don't need a key or its password for this. Such documents
                are on the <Ui>Waiting for me</Ui> tab once your stage of the route is open.
            </p>
            <Note title="This isn't an electronic signature">
                The cabinet records who approved or read the document and when. It doesn't create a qualified or advanced signature. If a
                signature is needed, the author gives the person the “Signs” role.
            </Note>

            <h2>Approve a document</h2>
            <Steps>
                <li>Open the document and read the file.</li>
                <li>
                    Click <Ui>Approve</Ui> at the top of the page.
                </li>
                <li>Add a comment if needed. Everyone who can open the document will see it.</li>
                <li>
                    Click <Ui>Approve</Ui> in the window.
                </li>
            </Steps>
            <p>You can't take an approval back.</p>

            <h2>Decline a document</h2>
            <p>
                If the document needs correcting, click <Ui>Decline</Ui> and give the reason. The document becomes “Rejected” and goes back
                to its author, and the other participants can no longer act.
            </p>
            <p>
                When the author sends the document again, everyone still on the route approves and reads it once more, even if the file
                hasn't changed.
            </p>

            <h2>Confirm that you have read a document</h2>
            <Steps>
                <li>Open the document and read the file.</li>
                <li>
                    Click <Ui>Confirm acknowledgement</Ui>, then the same button in the window.
                </li>
            </Steps>
            <p>You can't decline a document in this role. If you notice a mistake, write to the author before you confirm.</p>

            <h2>If you were sent a copy</h2>
            <p>You don't need to do anything: the route doesn't wait for you. The document stays on the “I'm on the route” tab.</p>

            <h2>If the action fails</h2>
            <ul>
                <li>
                    “The document was changed and sent again. Review it before you decide.” — reload the page, read the new version and try
                    again.
                </li>
                <li>
                    “The document is not awaiting your approval now.” — the document was withdrawn or declined, or your stage hasn't opened
                    yet. Reload the page.
                </li>
            </ul>
            <p>
                To learn how a route is built, see <Ref to="documents-route" />.
            </p>

            <Related topics={["documents-sign", "documents-card", "documents-lifecycle"]} />
        </>
    );
}
