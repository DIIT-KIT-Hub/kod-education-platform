import documentsSignImage from "@/features/help/images/en/documents-sign.webp";
import { Code, Figure, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-sign" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>You can sign a document when it's your turn in the route and you have the “Sign documents” permission.</p>
            <Figure src={documentsSignImage} alt="The signing window" caption="The signing window opens with the “Sign” button." />
            <Steps>
                <li>
                    Open the document (the <Ui>Awaiting my signature</Ui> tab or the <Ui>Sign</Ui> button in the registry) and read the file
                    carefully: a PDF with the <Ui>View</Ui> button in the “Document file” card, other formats with <Ui>Download</Ui> (see “
                    <Ref to="documents-files">Downloading the file and signatures</Ref>”).
                </li>
                <li>
                    Click <Ui>Sign</Ui> at the top of the page. The “Sign the document” window opens with the number and file name.
                </li>
                <li>
                    Everything happens in one window. First the browser downloads the file and compares its SHA-256 fingerprint with the
                    registered one. If everything is fine — “Integrity confirmed”, and when somebody has already signed the document, a line
                    saying that your signature will be added to the existing ones. If the fingerprint doesn't match — “The file's checksum
                    does not match the registered one, so it cannot be signed. Tell your administrator.” You can read the checked PDF here
                    too: <Ui>View</Ui> shows the very file you are about to sign. If your account has no taxpayer ID, the window says so at
                    once, and you cannot sign until the number is entered (see “
                    <Ref to="signing-how">How electronic signatures work in ODC</Ref>”).
                </li>
                <li>
                    Once the file is checked and it is your turn, the key form appears. Select the key file, enter the <Ui>Key password</Ui>
                    , click <Ui>Read key</Ui> and check the owner's details (the key card with its certificates is described in “
                    <Ref to="signing-wizard">Signing files: the step-by-step wizard</Ref>”). More about keys — “
                    <Ref to="signing-keys">Keys and providers</Ref>”.
                </li>
                <li>
                    You don't choose the file format, the signature type or the signature format: the author set them on the route (see “
                    <Ref to="documents-route">Signing route</Ref>”). To see them, unfold <Ui>Signature settings</Ui> under the key. There
                    you can also choose the <Ui>Signature algorithm</Ui> — <Ui>DSTU 4145 with DSTU 7564</Ui> (the default) or{" "}
                    <Ui>DSTU 4145 with GOST 34.311</Ui>; it applies to DSTU 4145 keys.
                </li>
                <li>
                    Click <Ui>Sign</Ui> at the bottom of the window. The button is enabled when the file is checked, it is your turn and the
                    key is read.
                </li>
                <li>
                    If you sign for the first time (or your taxpayer ID was changed), the same key first confirms your taxpayer ID: the
                    window shows a short statement of the cabinet (the cabinet's name and address, your taxpayer ID, the account's email and
                    identifier, the time). Read it, tick <Ui>I have read the statement and am signing exactly this text</Ui> and click{" "}
                    <Ui>Sign the statement</Ui>; the server checks that the certificate carries exactly your number. If you click{" "}
                    <Ui>Cancel</Ui>, nothing is signed.
                </li>
                <li>
                    “Document signed” appears — “The signature has been saved.”, and below it the details of your signature and the
                    verification report button (see “<Ref to="signing-verify">Verifying a signature</Ref>”). The signature appears in the
                    “Signatures” card, and your step in the route becomes “Signed”. The window stays open until you click <Ui>Done</Ui>;{" "}
                    <Ui>Back to documents to sign</Ui> leads to the other documents awaiting your signature.
                </li>
            </Steps>
            <p>
                If you are the last signer, the document gets the “Signed” status. With sequential order, the next signer receives the
                document in their queue.
            </p>
            <p>
                <strong>All signatures in one file.</strong> Each next signer adds their signature to the file the previous signers signed:
                CAdES gives one <Code>.p7s</Code> with every signature, PAdES one PDF with every signature, ASiC-E one container. The
                signing window shows how many signatures the file already has. XAdES and ASiC-S cannot do this, so they are not offered for
                a new route; in documents that were set to them earlier, every participant signs the document itself in a signature file of
                their own.
            </p>
            <p>
                <strong>Taking turns in a parallel route.</strong> While one signer is signing the document (up to 10 minutes), the others
                see “… is signing the document right now” and wait — the window checks again every few seconds. This keeps two signatures
                from landing on the same version. If someone signed the document in the meantime, you'll see “Another signer signed the
                document while you were signing…”: the latest version is loaded, so just click <Ui>Sign</Ui> again.
            </p>
            <p>
                Closing the signing window (the close button or a click outside the window) releases the key — the next time you open it,
                you'll need to read the key again.
            </p>
            <p>
                Possible errors: “The document is not awaiting your signature now.” (it isn't your turn yet or the document has changed —
                refresh the page), “The PAdES format is available only for PDF documents.”, “Another user has just changed this data.
                Refresh the page and try again.”, as well as key errors (see “<Ref to="signing-problems">Error messages</Ref>”).
            </p>
        </>
    );
}
