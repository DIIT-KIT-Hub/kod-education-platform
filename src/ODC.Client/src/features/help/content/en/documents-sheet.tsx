import { Note, Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-sheet" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The signature sheet is printed together with a paper copy of a document. It holds the details of the document, all its
                signatures, approvals and acknowledgements, and a QR code that lets anyone verify the copy.
            </p>

            <h2>Print the sheet</h2>
            <Steps>
                <li>
                    Open the <Ref to="documents-card">document's page</Ref> and click <Ui>Signature sheet</Ui>. The button appears once
                    somebody has signed, approved or acknowledged the document.
                </li>
                <li>
                    If you need a QR code, click <Ui>Create a verification code</Ui>. A document has one code, and everyone who can see the
                    document sees it from then on. People of the organization create it once there is at least one signature.
                </li>
                <li>
                    Click <Ui>Print</Ui>. The finished PDF opens in a new tab: print it from there.
                </li>
            </Steps>
            <p>
                To save the sheet as a file, click <Ui>Prepare PDF</Ui>, then download it on the <Ref to="exchange">Files and imports</Ref>{" "}
                page.
            </p>
            <Note>
                The paper is only a copy. The original is the electronic document with its signatures:{" "}
                <Ref to="documents-files">download the file with all signatures</Ref> to pass it on to someone else.
            </Note>

            <h2>What the QR code shows</h2>
            <p>Anyone can open the verification page without signing in. It shows:</p>
            <ul>
                <li>the organization's name and the document's number, registration date and kind;</li>
                <li>whether the document is in force, still being signed, taken back for corrections or annulled;</li>
                <li>the signers' names and roles, the signing times and the details of their certificates;</li>
                <li>the size and the checksum of the file.</li>
            </ul>
            <p>The page doesn't show the title, the description, the file, the comments or the people who haven't signed yet.</p>

            <h2>Compare your file</h2>
            <p>
                If you have the document's electronic file, drop it on the verification page. You'll see “It is the same file” or “The file
                is different”. Your browser compares the file; it isn't sent to the cabinet.
            </p>
            <p>Compare the file without signatures: a PDF with signatures added already differs from the registered one.</p>

            <h2>Revoke the code</h2>
            <p>
                The document's author and people who manage documents can click <Ui>Revoke the code</Ui> on the page of the sheet. A new
                code can be created after that.
            </p>
            <Warning>The QR code on sheets already printed stops working once it's revoked. It can't be restored.</Warning>

            <h2>Verification protocol</h2>
            <p>
                In the “Signatures” card, click <Ui>Verification protocol</Ui>. It shows what the server established when it received each
                signature: the result, the time and where it came from, the certificate and the level. Annulled signatures are listed
                separately. You can download the protocol as a PDF or print it too.
            </p>

            <Related topics={["documents-files", "documents-card", "signing-verify"]} />
        </>
    );
}
