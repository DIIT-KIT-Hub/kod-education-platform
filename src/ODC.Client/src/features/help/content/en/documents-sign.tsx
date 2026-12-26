import { Figure, Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-sign" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Have your <Ref to="signing-keys">key file</Ref> and its password ready. Your account must have your taxpayer ID, the same
                one as in the key's certificate.
            </p>
            <Steps>
                <li>
                    On the “Documents” page, open the <Ui>Waiting for me</Ui> tab and click the document's title.
                </li>
                <li>
                    Read the file: click <Ui>View</Ui> or <Ui>Download</Ui>.
                </li>
                <li>
                    Click <Ui>Sign</Ui> at the top of the page. The “Sign the document” window opens.
                </li>
                <li>Choose the key file and enter its password.</li>
                <li>
                    Click <Ui>Read key</Ui> and check the owner's name.
                </li>
                <li>
                    Click <Ui>Sign</Ui> at the bottom of the window.
                </li>
            </Steps>
            <p>
                The message “Document signed” means that your signature has been saved. To go on to the next document, click{" "}
                <Ui>To the documents waiting for me</Ui>. Once the last person completes the route, the document becomes “Signed” and the
                author is notified.
            </p>
            <Figure
                name="documents-sign"
                alt="The window for signing a document: the state of the taxpayer ID, a field for the key file, a password field and “Read key”."
            />
            <Note title="Your key never leaves your device">
                Only your browser uses the key file and password. The cabinet gets the finished signature, and once you close the window the
                key has to be read again.
            </Note>

            <h2>First signature: the taxpayer ID statement</h2>
            <p>
                Before your first signature, confirm that the taxpayer ID in the cabinet is yours. When you click <Ui>Sign</Ui>, the “Sign
                the taxpayer ID statement?” window opens.
            </p>
            <Steps>
                <li>Read the statement.</li>
                <li>
                    Tick <Ui>I have read the statement and am signing exactly this text</Ui>.
                </li>
                <li>
                    Click <Ui>Sign the statement</Ui>. The cabinet then signs the document itself too.
                </li>
            </Steps>
            <p>
                You sign the statement once. You'll need it again only if the number changes. If you click <Ui>Cancel</Ui>, the document
                stays unsigned.
            </p>
            <p>The taxpayer ID line at the top of the signing window shows whether your number is ready:</p>
            <ul>
                <li>“Confirmed” — there's nothing to do;</li>
                <li>
                    “Not confirmed” — the statement will appear when you sign. If there's a <Ui>Confirm email</Ui> button, confirm your
                    email address first;
                </li>
                <li>“Not entered” — ask the administrator to add the number to your user card.</li>
            </ul>

            <h2>If someone else is signing the document</h2>
            <p>
                Only one person signs a document at a time. If you see “Waiting for your turn”, don't close the window. It lets you sign as
                soon as your colleague finishes.
            </p>
            <p>If you decide not to sign, close the window so that you don't hold others up.</p>

            <h2>Signature algorithm</h2>
            <p>
                The author of the document chooses the signature format. With some keys you can change the algorithm under{" "}
                <Ui>Signature settings</Ui>. Keep the suggested one unless the recipient of the document requires another.
            </p>

            <h2>If you can't sign</h2>
            <p>
                These messages are about the document itself. For problems with the key or certificate, see <Ref to="signing-problems" />.
            </p>
            <Table caption="Messages when you sign a document" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“Another signer signed the document while you were signing…”</th>
                    <td>
                        Click <Ui>Sign</Ui> again: the cabinet has already loaded the latest version.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“The document is not awaiting your signature now.”</th>
                    <td>Refresh the page. The document may have been withdrawn or declined.</td>
                </tr>
                <tr>
                    <th scope="row">“The file's checksum does not match the registered one…”</th>
                    <td>Don't sign the document, and tell your administrator.</td>
                </tr>
            </Table>

            <Related topics={["documents-reject", "documents-decide", "signing-problems"]} />
        </>
    );
}
