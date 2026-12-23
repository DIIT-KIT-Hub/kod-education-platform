import { Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-author" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Only the author of a document sees the <Ui>Send for signing</Ui> and <Ui>Withdraw</Ui> buttons. They're at the top of the
                document's page.
            </p>

            <h2>Send a draft</h2>
            <Steps>
                <li>
                    Open the draft: it's on the <Ui>Created by me</Ui> tab.
                </li>
                <li>Check the file, the details and the route.</li>
                <li>
                    Click <Ui>Send for signing</Ui>.
                </li>
            </Steps>
            <p>
                The document is sent at once, without another question. The cabinet notifies the people whose turn it is to sign. If the
                button isn't there, add at least one signer to the route.
            </p>

            <h2>Withdraw a document</h2>
            <p>Withdraw a document if you notice a mistake. You can do this until someone signs.</p>
            <Steps>
                <li>
                    Open the document and click <Ui>Withdraw</Ui>.
                </li>
                <li>Confirm in the “Withdraw the document?” window.</li>
            </Steps>
            <p>The document returns to drafts, and the signers no longer see it. Send it again after your changes.</p>
            <p>
                If someone has already signed, you can't withdraw the document. Ask a signer whose turn has come to{" "}
                <Ref to="documents-reject">decline to sign</Ref>. After that you can correct the document.
            </p>

            <h2>Send a rejected document</h2>
            <p>
                The reason for declining is at the top of the document's page. If the remark is right,{" "}
                <Ref to="documents-edit">correct the document</Ref> and send it. If no changes are needed, click <Ui>Send for signing</Ui>{" "}
                right away.
            </p>
            <p>
                People who have already signed this file don't sign again. Everyone else gets the document once more, including the person
                who declined.
            </p>

            <h2>If the action fails</h2>
            <p>Wait a while if you see one of these messages:</p>
            <ul>
                <li>“This document has been sent for signing too often. Try again later.” — wait an hour and try again.</li>
                <li>
                    “… is signing the document now.” — someone has the signing window open. Try to withdraw the document in a few minutes.
                </li>
            </ul>

            <Related topics={["documents-edit", "documents-route", "documents-lifecycle"]} />
        </>
    );
}
