import { Note, Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-annulment" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A signed document can't be changed or deleted. If it is no longer needed or has a mistake, its parties can annul it together.
                To do so they sign a separate document, the act of annulment.
            </p>

            <h2>Start the annulment</h2>
            <p>The author of the document or a person with the “Manage documents” permission can do this.</p>
            <Steps>
                <li>
                    Open a signed or approved document and click <Ui>Annul by agreement of the parties</Ui>.
                </li>
                <li>Check whose agreement is needed and enter the reason. All parties will see it.</li>
                <li>
                    Click <Ui>Send the act to the parties</Ui>.
                </li>
            </Steps>
            <p>
                The cabinet draws up the act itself: it holds the details of the document, the checksum of its file, the list of signatures and
                the reason. Everyone gets the act at the same time. A person who signed the document{" "}
                <Ref to="documents-external">without an account</Ref> gets an e-mail with a code.
            </p>

            <h2>Who must agree</h2>
            <ul>
                <li>If the document was signed: everyone who signed it. The act must be signed with a key too.</li>
                <li>If the document was only approved: everyone who approved it. They approve the act without a key.</li>
            </ul>
            <p>
                Those who only acknowledged the document or got a copy aren't asked. If one of the parties no longer works in the organization,
                the annulment can't be started: the cabinet names that person.
            </p>

            <h2>While the parties are deciding</h2>
            <p>
                The document stays in force. Its page shows how many parties have agreed and links to the act. The document can't be moved to
                the archive during this time.
            </p>
            <p>
                A party that doesn't agree declines to sign the act and gives a reason. Whoever started the annulment can
                withdraw the act until everyone has agreed. In both cases the document stays in force, and the annulment can be started again.
            </p>

            <h2>When everyone has agreed</h2>
            <p>
                The document and all its annexes get the “Annulled” status at once. The file, the signatures and the act are kept, and the
                parties get a notification. The annulment is marked on the{" "}
                <Ref to="documents-sheet">signature sheet, in the protocol and on the verification page</Ref>. The verification page doesn't
                show the reason.
            </p>
            <Warning>An annulment can't be undone. If you need the agreement again, create and sign a new document.</Warning>

            <h2>If there is no button</h2>
            <ul>
                <li>The document is still in progress: withdraw it or wait for the decision.</li>
                <li>
                    The document is in the archive: <Ref to="documents-archive">restore it</Ref> first.
                </li>
                <li>The document was signed outside the cabinet: agree with the parties where it was signed.</li>
                <li>It is an annex: the main document is annulled, and all its annexes with it.</li>
            </ul>
            <Note>The number of attempts is limited: usually no more than five acts can be drawn up for one document.</Note>

            <Related topics={["documents-lifecycle", "documents-archive", "documents-sheet"]} />
        </>
    );
}
