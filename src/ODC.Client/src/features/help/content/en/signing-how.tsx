import { Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-how" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                ODC applies an <strong>electronic signature based on a qualified certificate</strong> using IIT's official “CSK User”
                library — the same one used by the Diia portal (ID.GOV.UA). The page about keys explains how a signature made with a file
                key differs from a qualified one (QES).
            </p>
            <ul>
                <li>
                    <strong>The key and password never leave your device.</strong> The key file is read in the browser, in a separate
                    protected part of the page. Neither the key nor its password is sent to the server.
                </li>
                <li>
                    Only service requests go to the provider through the cabinet: whether your certificate is valid and the exact timestamp.
                    The document itself is never sent to the provider.
                </li>
                <li>
                    The key is released from memory right after signing, and also when you go back in the wizard, close the signing window
                    or leave the page.
                </li>
                <li>
                    The list of providers and their certificates is updated automatically, so keys with new or reissued certificates work
                    without any extra setup.
                </li>
            </ul>
            <p>Where the signature is used:</p>
            <ul>
                <li>
                    <strong>Signing documents</strong> in the “Documents” section — the signature is stored in the cabinet together with the
                    document (see “<Ref to="documents-sign">Signing a document</Ref>”).
                </li>
                <li>
                    <strong>Signing any files</strong> on the <Ui>File signing</Ui> page — the signature is made in your browser, and you
                    download the signed file to your device. The files and the signature are sent to the server only when you tick{" "}
                    <Ui>Keep a copy in the cabinet</Ui>: the server verifies the signature as yours and only then keeps the copy under{" "}
                    <Ui>My signed files</Ui> below the tool — only you see it, and you can download it again or delete it there. The space
                    for these copies is limited (250 MB per person by default); keeping and deleting them goes to the audit log. If several
                    people must sign along a route, create a document in the “Documents” section.
                </li>
                <li>
                    <strong>Verifying signed files</strong> on the <Ui>Verify</Ui> tab.
                </li>
            </ul>
            <h2>The taxpayer ID and its confirmation by a signature</h2>
            <p>
                The cabinet ties a signature to a person by the <strong>taxpayer ID</strong> (RNOKPP, the registration number of the
                taxpayer's card): the server accepts a signature only with a key whose certificate carries the taxpayer ID of your account.
                So even a namesake with another key cannot sign for you.
            </p>
            <ul>
                <li>
                    Your account must have a taxpayer ID. The administrator enters it on your employee card (see “
                    <Ref to="admin-users-create">Creating an account</Ref>”); a system administrator who manages every organization enters
                    their own number in the <Ui>Taxpayer ID</Ui> card of the profile. Your profile shows your number and whether it is
                    confirmed (see “<Ref to="profile-overview">My profile</Ref>”).
                </li>
                <li>
                    Before your first signature of a document (or the first copy of signed files you keep in the cabinet) the number must be{" "}
                    <strong>confirmed by a signature</strong>. After you click <Ui>Sign</Ui>, the signing window first shows a short
                    statement of the cabinet: the cabinet's name and address, your taxpayer ID, the account's email and identifier, a
                    one-time code and the time. The chosen key signs exactly this text, and only after you tick{" "}
                    <Ui>I have read the statement and am signing exactly this text</Ui> and click <Ui>Sign the statement</Ui>; the window
                    then sends the signed statement to the server. The server verifies that signature just like a document's and binds the
                    number to your account only if the key's certificate carries exactly that number. Only then is the document itself
                    signed.
                </li>
                <li>
                    This happens once: the profile then shows <Ui>Confirmed</Ui>. If the taxpayer ID on the card is changed, it must be
                    confirmed again — the signing window does it at the next signature.
                </li>
                <li>One taxpayer ID can be confirmed in one account of the cabinet only: one person signs from one account.</li>
            </ul>
            <p>
                What to do if the confirmation fails — see “<Ref to="signing-problems">Error messages and what to do</Ref>”.
            </p>
        </>
    );
}
