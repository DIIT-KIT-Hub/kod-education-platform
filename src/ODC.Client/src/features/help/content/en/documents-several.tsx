import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-several" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                When many documents wait for you, handle them together. To sign, you read your key only once, but every document gets a
                signature of its own.
            </p>

            <h2>Select documents</h2>
            <Steps>
                <li>
                    On the “Documents” page, open the <Ui>Waiting for me</Ui> tab.
                </li>
                <li>
                    Tick the documents you need, or <Ui>Select all on this page</Ui>.
                </li>
                <li>
                    Click <Ui>Sign selected</Ui>, <Ui>Approve selected</Ui> or <Ui>Confirm reading selected</Ui>.
                </li>
            </Steps>
            <p>
                The button appears when all the selected documents wait for the same action. Your selection stays when you go to another
                page of the list.
            </p>

            <h2>Sign the selected documents</h2>
            <Steps>
                <li>Look through the list. A title opens its document in a new tab.</li>
                <li>Remove the documents you don't want to sign yet.</li>
                <li>
                    Tick <Ui>I have reviewed the list and am signing these documents</Ui> and click <Ui>Next</Ui>.
                </li>
                <li>
                    Choose the key file, enter its password and click <Ui>Read key</Ui>.
                </li>
                <li>
                    Click <Ui>Sign</Ui>.
                </li>
            </Steps>
            <p>
                The documents are signed one after another, and each shows its result. If you don't want to sign the next ones, click{" "}
                <Ui>Stop</Ui>: the current document will be finished, and the rest stay unchanged.
            </p>
            <Note title="The key doesn't stay in the browser">
                The cabinet releases the key once the last document is signed or the window is closed. The same happens after 5 minutes
                without any activity.
            </Note>

            <h2>Approve or confirm reading</h2>
            <p>
                You don't need a key for this. The window lists the documents, and you can add one comment for all approvals. You can't take
                a decision back, so read the documents first.
            </p>
            <p>
                <Ui>Stop</Ui> works here too. The cabinet finishes the current document and says how many are approved and how many are left
                unchanged. Those stay selected, so you can go on later.
            </p>

            <h2>If some documents weren't completed</h2>
            <p>
                A problem with one document doesn't stop the others. The reason is under its title. Fix it and click <Ui>Sign the rest</Ui>,{" "}
                <Ui>Approve the rest</Ui> or <Ui>Confirm the rest</Ui>.
            </p>
            <p>
                If the key has been released, click <Ui>Review the rest and read the key</Ui>. Open and read again any document that was
                changed after you selected it. Signing messages are explained in <Ref to="signing-problems" />.
            </p>

            <Related topics={["documents-sign", "documents-decide", "signing-keys"]} />
        </>
    );
}
