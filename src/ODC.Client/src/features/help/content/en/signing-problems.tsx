import { Ref, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-problems" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Table>
                <thead>
                    <tr>
                        <th>Message</th>
                        <th>What to do</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Wrong password or damaged key file.</td>
                        <td>
                            Check the keyboard layout and Caps Lock, and select the right file (the key file itself, for example Key-6.dat,
                            not a certificate).
                        </td>
                    </tr>
                    <tr>
                        <td>The key certificate could not be found. Select the provider manually or add certificate files.</td>
                        <td>
                            Select your provider in the list instead of “Detect automatically”, or add certificates via “Add certificates
                            manually”.
                        </td>
                    </tr>
                    <tr>
                        <td>The key certificate has expired or is not yet valid.</td>
                        <td>The key has expired — get a new one from your provider.</td>
                    </tr>
                    <tr>
                        <td>The key certificate has been revoked (it is on the revocation list).</td>
                        <td>The key has been blocked by the provider. Contact the provider to get a new one.</td>
                    </tr>
                    <tr>
                        <td>
                            Could not obtain a timestamp. Choose a basic signature format (CAdES-BES, XAdES-B-B or PAdES-B-B) or try again
                            later.
                        </td>
                        <td>
                            The provider's timestamp server is temporarily unavailable. Try again in a few minutes; if the signature is
                            urgent, choose a basic signature format (“CAdES-BES – basic verification…”, “XAdES-B-B – basic verification…” or
                            “PAdES-B-B – basic verification…”).
                        </td>
                    </tr>
                    <tr>
                        <td>Could not check the certificate status (OCSP). Try again later.</td>
                        <td>The provider's server is temporarily unavailable. Try again later.</td>
                    </tr>
                    <tr>
                        <td>No connection to the provider's server (CA). Check your connection and try again.</td>
                        <td>Check your internet connection and try again.</td>
                    </tr>
                    <tr>
                        <td>Files larger than 25 MB are not supported.</td>
                        <td>Reduce the file size (for example, compress the PDF) or split it into parts.</td>
                    </tr>
                    <tr>
                        <td>
                            The XAdES type “Signature and data in one file (enveloped)” places the signature inside the XML document itself:
                            … / Several files in XAdES are signed only with the type “Signature and data in separate files (detached)”.
                        </td>
                        <td>
                            Under the <Ui>Signature type</Ui> field: the enveloped type of XAdES suits a single XML file only. Choose{" "}
                            <Ui>Signature and data in separate files (detached)</Ui> or another format (for example the recommended ASIC-E).
                        </td>
                    </tr>
                    <tr>
                        <td>Couldn't load the signing module: the cabinet may have been updated. Reload the page.</td>
                        <td>The page was opened before the cabinet was updated. Reload it (F5) and start signing again.</td>
                    </tr>
                    <tr>
                        <td>Couldn't load the signing library.</td>
                        <td>Refresh the page. The library is several megabytes in size and loads when the signing panel opens.</td>
                    </tr>
                    <tr>
                        <td>This is a detached signature: also add the file that was signed.</td>
                        <td>When verifying, add the original document together with the signature file.</td>
                    </tr>
                    <tr>
                        <td>No signatures found in the file.</td>
                        <td>The selected file doesn't contain a signature — make sure you uploaded the signed file.</td>
                    </tr>
                    <tr>
                        <td>Your account has no taxpayer ID, so you cannot sign: …</td>
                        <td>
                            The server ties a signature to you only by the taxpayer ID, so without one on your employee card you cannot sign
                            (the signing window says so before you choose a key). Ask the administrator of the cabinet to enter your
                            taxpayer ID. A system administrator who manages every organization enters their own taxpayer ID themself, in the{" "}
                            <Ui>Taxpayer ID</Ui> card of the profile.
                        </td>
                    </tr>
                    <tr>
                        <td>Confirm your taxpayer ID with a signature before you sign for the first time: …</td>
                        <td>
                            Your taxpayer ID is not tied to your account yet (or it was changed). Click <Ui>Sign</Ui> again: the signing
                            window first confirms the number with your key (see “
                            <Ref to="signing-how">How electronic signatures work in ODC</Ref>”). Sign with your own key, whose certificate
                            carries the same taxpayer ID as your card.
                        </td>
                    </tr>
                    <tr>
                        <td>Your taxpayer ID has already been confirmed by a signature in another account of the cabinet: …</td>
                        <td>
                            The number is already bound to another account — one person signs from one account only. If you have another
                            account in the cabinet, sign from it; otherwise contact the administrator of all organizations.
                        </td>
                    </tr>
                    <tr>
                        <td>First confirm your e-mail address in the profile: …</td>
                        <td>
                            The taxpayer ID statement names your account by its e-mail address, so its owner must have confirmed the address
                            first. The signing window shows a warning with a link to the profile: there, in the <Ui>Confirm the address</Ui>{" "}
                            card, ask for a code and enter it from the e-mail (see “<Ref to="profile-overview">My profile</Ref>”), then
                            click <Ui>Sign</Ui> again.
                        </td>
                    </tr>
                    <tr>
                        <td>The taxpayer ID confirmation request is invalid or has expired. Confirm your taxpayer ID again.</td>
                        <td>
                            A confirmation request is valid for a few minutes and was not signed in time (or the number on the card was
                            changed). Click <Ui>Sign</Ui> again — the cabinet issues a new request.
                        </td>
                    </tr>
                    <tr>
                        <td>This taxpayer ID is already on another person's account: …</td>
                        <td>
                            When saving a taxpayer ID in the profile or on an employee card: another account already has this number. Check
                            the digits; if the number is right, contact the administrator of all organizations.
                        </td>
                    </tr>
                    <tr>
                        <td>The key certificate carries no taxpayer ID, so the signature cannot be tied to your account. …</td>
                        <td>Sign with a key whose certificate carries your taxpayer ID (qualified keys of persons are issued that way).</td>
                    </tr>
                    <tr>
                        <td>
                            The key certificate was issued to another person: the taxpayer ID in the certificate does not match the one on
                            the employee's card.
                        </td>
                        <td>
                            Your card has a taxpayer ID, and the server accepts only a key with the same one. Choose your own key; if the
                            number on your card is wrong, contact the administrator.
                        </td>
                    </tr>
                    <tr>
                        <td>The certificate was not issued by a qualified trust service provider of the trust list.</td>
                        <td>Sign with a qualified key (QES) of a listed provider.</td>
                    </tr>
                    <tr>
                        <td>The certificate is not meant for signing: choose the signing key, not the encryption key.</td>
                        <td>The key file holds several keys — choose the signing key or contact the provider.</td>
                    </tr>
                    <tr>
                        <td>The signature was made for another document: sign the current version of the document.</td>
                        <td>The document changed while you were signing. Close the window, open the document again and sign once more.</td>
                    </tr>
                    <tr>
                        <td>The server cannot verify this signature (…)</td>
                        <td>
                            Try again later or contact the administrator: the library that verifies the national algorithms is not working
                            or busy on the server.
                        </td>
                    </tr>
                    <tr>
                        <td>The file was changed after the last signature</td>
                        <td>
                            When verifying a PDF: something was appended after its last signature. The signatures cover the earlier version;
                            take the signed PDF from the document card. The long-term validation data (levels B-LT and B-LTA) the signing
                            tool appends after a signature and the archival document time-stamps (B-LTA) do not count as a change.
                        </td>
                    </tr>
                    <tr>
                        <td>The PDF's structure could not be checked</td>
                        <td>
                            When verifying a PDF: the library confirmed the signatures, but the browser could not read the file's structure
                            (it is encrypted, damaged or too complex), so it cannot tell whether anything was appended after the signature.
                            Do not take such signatures as valid; for a document of the cabinet, see the signature check on its card.
                        </td>
                    </tr>
                    <tr>
                        <td>The structure of the latest signed version of the PDF could not be read (…)</td>
                        <td>
                            When signing a PDF: the browser could not read the previous signed version, so it does not add your signature to
                            it. Contact the document's author or an administrator.
                        </td>
                    </tr>
                    <tr>
                        <td>The document time-stamp is damaged or does not match the file.</td>
                        <td>
                            A B-LTA signature: the archival time-stamp the signing tool appended after the signature does not match the
                            file. Sign again; if the error repeats, choose the signature format B-LT for the route.
                        </td>
                    </tr>
                    <tr>
                        <td>The document time-stamp was not issued by a trusted time-stamping authority.</td>
                        <td>
                            The archival time-stamp (B-LTA) comes from a time-stamping server that is not on the trust list. Sign again
                            through your qualified provider or choose the signature format B-LT.
                        </td>
                    </tr>
                    <tr>
                        <td>The “IIT CA User” extension was not found in this browser…</td>
                        <td>
                            Install the extension and the IIT web library from the links in the signing window and reload the page (see
                            “Signing with a hardware token”).
                        </td>
                    </tr>
                    <tr>
                        <td>
                            Could not connect to the IIT web library on this computer… / The IIT web library on this computer is out of
                            date…
                        </td>
                        <td>Install or update the IIT web library, restart the browser and click “Check again”.</td>
                    </tr>
                    <tr>
                        <td>Wrong PIN, or there is no key on the carrier.</td>
                        <td>Enter the carrier's PIN again. After several mistakes the carrier may lock — then contact your provider.</td>
                    </tr>
                </tbody>
            </Table>
        </>
    );
}
