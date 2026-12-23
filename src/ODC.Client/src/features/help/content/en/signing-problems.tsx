import { Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-problems" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Find your situation, then the text of the message in the table. Long messages are shortened: an ellipsis marks what is left
                out.
            </p>

            <h2>Key and certificate</h2>
            <Table caption="Messages about the key and its certificate, and what to do" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“Wrong password or damaged key file.”</th>
                    <td>
                        Check the keyboard layout, Caps Lock and that you chose the right file. Replace a damaged file with its backup copy.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“Could not find the key certificate. …”</th>
                    <td>
                        Choose the provider under <Ui>Provider and certificates</Ui>. If that doesn't help, add the certificate files the
                        provider gave you there.
                    </td>
                </tr>
                <tr>
                    <th scope="row">
                        “The key certificate has expired or is not yet valid.”
                        <br />
                        “The key certificate was not in force at the signing time. …”
                    </th>
                    <td>Sign with a key whose certificate is in force. If you have none, get a new key from your provider.</td>
                </tr>
                <tr>
                    <th scope="row">
                        “The key certificate has been revoked (it is on the revocation list).”
                        <br />
                        “The key certificate has been revoked or suspended. …”
                        <br />
                        “The provider replied that the key certificate is not valid (OCSP).”
                    </th>
                    <td>You can't sign with this key. Get a new one, or contact the provider if you didn't revoke the certificate.</td>
                </tr>
                <tr>
                    <th scope="row">“The certificate's issuer is not on the trust list. …”</th>
                    <td>
                        Get a key from a qualified provider: <Ref to="signing-keys" />.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“The certificate is not meant for signing: choose the signing key, not the encryption key.”</th>
                    <td>Choose another key file: the provider may have issued separate keys for signing and for encryption.</td>
                </tr>
                <tr>
                    <th scope="row">“The certificate was issued for an electronic seal or a website, not for a signature. …”</th>
                    <td>Sign with a personal key issued in your name.</td>
                </tr>
                <tr>
                    <th scope="row">“The certificate is not qualified. …”</th>
                    <td>Ask the provider for a qualified certificate or sign with another key.</td>
                </tr>
            </Table>

            <h2>Provider, network and server</h2>
            <Table
                caption="Messages about the connection to the provider and the server, and what to do"
                columns={["Message", "What to do"]}
            >
                <tr>
                    <th scope="row">“Could not obtain a timestamp. Try again later. …”</th>
                    <td>
                        Sign again in a few minutes. For your own file you can choose a <Ref to="signing-formats">level</Ref> without a
                        timestamp.
                    </td>
                </tr>
                <tr>
                    <th scope="row">
                        “Could not check the certificate status (OCSP). Try again later.”
                        <br />
                        “The certificate status could not be checked with its provider. Try again later.”
                    </th>
                    <td>The provider's server didn't answer. Try again in a few minutes.</td>
                </tr>
                <tr>
                    <th scope="row">“No connection to the provider's server. …”</th>
                    <td>Check your internet connection. If other sites open, try again later.</td>
                </tr>
                <tr>
                    <th scope="row">“The signature has the level …, while the document is signed at the level …”</th>
                    <td>The provider didn't supply some of the data for the signature. Sign again a little later.</td>
                </tr>
                <tr>
                    <th scope="row">
                        “Could not load the signing module: the cabinet may have been updated. …”
                        <br />
                        “Could not load the signing library.”
                        <br />
                        “The signing library is not running. …”
                    </th>
                    <td>Reload the page and choose the key again.</td>
                </tr>
                <tr>
                    <th scope="row">
                        “The server is checking many signatures now. …”
                        <br />
                        “The server is handling many signing requests right now. …”
                    </th>
                    <td>Wait a minute and sign again.</td>
                </tr>
                <tr>
                    <th scope="row">“The server cannot verify this signature now: …”</th>
                    <td>Try again later. If the message comes back, tell your administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“The signing library file … does not match the checked version. …”</th>
                    <td>Don't sign, and tell your administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“The signing library reported an unknown error. …”</th>
                    <td>
                        Try again. If the error comes back, <Ref to="requests-new">create a request</Ref>.
                    </td>
                </tr>
            </Table>

            <h2>Taxpayer ID</h2>
            <p>
                The taxpayer ID (РНОКПП, the number of your taxpayer registration card) ties your key to your account. Learn more:{" "}
                <Ref to="signing-how" />.
            </p>
            <Table caption="Messages about the taxpayer ID, and what to do" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“Your account has no taxpayer ID, so you cannot sign: …”</th>
                    <td>
                        Ask your administrator to enter the number on your card. The administrator of all organizations enters their own in
                        the profile.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“First confirm your email address in your profile. …”</th>
                    <td>
                        Open your profile, send yourself a code and enter it in the <Ui>Confirm the address</Ui> card. Then sign again.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“You did not sign the taxpayer ID statement, so the document was not signed.”</th>
                    <td>
                        Click <Ui>Sign</Ui> again, read the statement and sign it.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“The taxpayer ID statement is invalid or has expired. …”</th>
                    <td>A statement is valid for 10 minutes. Start signing again: the cabinet prepares a new one.</td>
                </tr>
                <tr>
                    <th scope="row">“The key certificate was issued to another person: …”</th>
                    <td>Sign with your own key. If the key is yours, ask your administrator to check the taxpayer ID on your card.</td>
                </tr>
                <tr>
                    <th scope="row">“The key certificate carries no taxpayer ID, …”</th>
                    <td>Sign with another key, or get a certificate with your taxpayer ID from the provider.</td>
                </tr>
                <tr>
                    <th scope="row">“Your taxpayer ID has already been confirmed by a signature in another account of the cabinet: …”</th>
                    <td>Sign in to that account. If it isn't yours, contact the administrator of all organizations.</td>
                </tr>
            </Table>

            <h2>Document and turn</h2>
            <Table caption="Messages about the document and the signing turn, and what to do" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“… is signing the document right now. You can add your signature as soon as they finish.”</th>
                    <td>Keep the window open: it continues by itself when your turn comes.</td>
                </tr>
                <tr>
                    <th scope="row">“The document is not awaiting your signature now.”</th>
                    <td>Reload the document's page. It may have been withdrawn or rejected, or your turn in the route hasn't come yet.</td>
                </tr>
                <tr>
                    <th scope="row">“Another signer signed the document while you were signing. …”</th>
                    <td>
                        The cabinet has already loaded the latest version. Click <Ui>Sign</Ui> again.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“The author changed the document while you were signing. …”</th>
                    <td>Open the document again, look through the changes and sign.</td>
                </tr>
                <tr>
                    <th scope="row">“The file's checksum does not match the registered one, …”</th>
                    <td>Don't sign this file, and tell your administrator.</td>
                </tr>
                <tr>
                    <th scope="row">
                        “The PDF is too complex for the server to check: …”
                        <br />
                        “The structure of the PDF could not be read: the file is damaged. …”
                    </th>
                    <td>Ask the author to save the document as a new PDF, replace the file and send it for signing again.</td>
                </tr>
                <tr>
                    <th scope="row">“The structure of the latest signed version of the PDF could not be read, …”</th>
                    <td>Tell the document's author: a signature can't be added to this version.</td>
                </tr>
            </Table>

            <h2>Your own files</h2>
            <Table caption="Messages while signing your own files, and what to do" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“Files over 25 MB were not added: …”</th>
                    <td>Make the file smaller or split it into parts.</td>
                </tr>
                <tr>
                    <th scope="row">
                        “The XAdES type “Signature and data in one file (enveloped)” places the signature inside the XML document itself: …”
                        <br />
                        “Several files in XAdES are signed only with the type “Signature and data in separate files (detached)”.”
                    </th>
                    <td>
                        In the <Ui>Signature placement</Ui> field choose <Ui>Signature and data in separate files (detached)</Ui>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“There is not enough space for your signed files: …”</th>
                    <td>
                        Delete the copies you don't need under <Ui>My signed files</Ui>, or sign without keeping a copy.
                    </td>
                </tr>
                <tr>
                    <th scope="row">
                        “The cabinet keeps a signature of several files only in the XAdES format or in an ASiC-E container.”
                    </th>{" "}
                    <td>To keep a copy, choose ASiC-E or XAdES.</td>
                </tr>
            </Table>

            <h2>Verifying someone's signature</h2>
            <Table caption="Messages while verifying a signed file, and what to do" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“This is a detached signature: also add the file that was signed.”</th>
                    <td>The signature is kept apart from the data. Add the original, or ask the sender for it.</td>
                </tr>
                <tr>
                    <th scope="row">“No signatures found in the file.”</th>
                    <td>Check that you chose the right file. Ask the sender for the signed file itself.</td>
                </tr>
                <tr>
                    <th scope="row">“This PDF has no signatures. …”</th>
                    <td>
                        You may have taken the original without signatures. On the document's page, download the signed PDF from the{" "}
                        <Ui>Signatures</Ui> section.
                    </td>
                </tr>
                <tr>
                    <th scope="row">
                        “The file was changed after the last signature”
                        <br />
                        “The PDF's structure could not be checked”
                    </th>
                    <td>Don't rely on such a file. Ask the sender for the signed file again.</td>
                </tr>
            </Table>

            <Related topics={["signing-keys", "signing-how", "signing-verify", "faq-support"]} />
        </>
    );
}
