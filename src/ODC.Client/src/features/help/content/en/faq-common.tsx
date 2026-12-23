import { Faq, Question, Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "faq-common" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Faq>
                <Question title="How do I get access to ODC?">
                    <p>
                        There is no self-registration. Contact the HR department or the system administrator — they will create an account
                        for you, and an invitation email will arrive at your work address. You choose the password yourself: click the
                        button in the email (or <Ui>Activate</Ui> in the “New to ODC, or your password was reset?” block on the sign-in
                        page). Then see “<Ref to="account-activation">Account activation</Ref>”.
                    </p>
                </Question>
                <Question title="The authenticator code is not accepted.">
                    <p>The most common reasons:</p>
                    <ul>
                        <li>the time on your phone is inaccurate — turn on automatic date and time;</li>
                        <li>the code has already been used — each code works once, wait for the next one (up to 30 seconds);</li>
                        <li>
                            the app has several “ODC” entries — use the newest one (after setting up the authenticator again, the old
                            entries can be deleted).
                        </li>
                    </ul>
                    <p>
                        If nothing helps, sign in with a recovery code and replace the authenticator on the <Ui>Security</Ui> tab of your
                        profile.
                    </p>
                </Question>
                <Question title="I lost my phone or deleted the authenticator app.">
                    <p>
                        Sign in with a recovery code (<Ui>Sign in with a recovery code</Ui> on the code page) or a passkey and, on the{" "}
                        <Ui>Security</Ui> tab of your profile, click <Ui>Replace the authenticator</Ui>: another recovery code serves
                        instead of a code from the old phone. If you have no recovery codes, ask the administrator to reset the
                        authenticator. After the reset you enter a code from an email when you sign in and link the new phone.
                    </p>
                </Question>
                <Question title="Why was I signed out of the cabinet?">
                    <ul>
                        <li>an hour passed without activity or 12 hours since sign-in — this is a security limit, just sign in again;</li>
                        <li>you closed the browser and didn't check “Remember me on this device” when signing in;</li>
                        <li>
                            you changed your password or clicked <Ui>Sign out on other devices</Ui> on another device — the sign-ins on the
                            other devices end within a few minutes;
                        </li>
                        <li>
                            an administrator blocked the account, reset the password or the authenticator, or signed out all your sessions
                            (after a password reset you receive an email and set a new password through the activation).
                        </li>
                    </ul>
                </Question>
                <Question title="A section I need is missing from the menu.">
                    <p>
                        The menu shows only the sections you have permissions for. Check your permissions in <Ui>Profile</Ui> →{" "}
                        <Ui>My permissions</Ui> and create a request (<Ui>Support</Ui>) or write to the administrator. Changes to
                        permissions take effect within 5 minutes at most, without signing in again.
                    </p>
                </Question>
                <Question title="My document was rejected. What should I do?">
                    <p>
                        Open the document, read the reason at the top of its card, click <Ui>Edit</Ui>, correct the file, the details or the
                        route, and click <Ui>Save and send for signing</Ui>. Those who have already signed the current file don't sign
                        again; if you replace the file, everyone will have to sign it. Details — “
                        <Ref to="documents-edit">Editing a draft or a rejected document</Ref>”.
                    </p>
                </Question>
                <Question title="Can I change a document that is already in signing?">
                    <p>
                        As long as nobody has signed it, the author can click <Ui>Withdraw</Ui> — the document returns to drafts and can be
                        edited. If someone has already signed it, the document can be changed only after one of the signers declines.
                    </p>
                </Question>
                <Question title="Is my key or key password sent to the server?">
                    <p>
                        No. The key is read only in your browser, in a separate protected part of the page, and is released from memory
                        right after signing. Only the finished signature (for documents, and once the signature of the cabinet's short
                        statement that confirms your taxpayer ID) and service requests to the provider reach the server: the certificate
                        status check and the timestamp (only a hash of the data).
                    </p>
                </Question>
                <Question title="Which signature format should I choose?">
                    <p>
                        Unless the recipient requires something else — the recommended <strong>ASiC-E</strong> (selected by default). For a
                        PDF that must open in a regular viewer — <strong>PAdES</strong>; for a single file in the format most common in
                        Ukraine — <strong>CAdES</strong>. Details — “<Ref to="signing-formats">Signature formats and levels</Ref>”.
                    </p>
                </Question>
                <Question title="My key is on a token (Almaz, Crystal) or in the cloud (Diia.Signature). Can I sign?">
                    <p>
                        Not yet: for now the cabinet signs with file keys (see “<Ref to="signing-keys">Keys and providers</Ref>”). Support
                        for cloud keys and tokens will be added later. Most providers, including Diia and the State Tax Service, issue file
                        keys free of charge.
                    </p>
                </Question>
                <Question title="Can I sign a document from my phone?">
                    <p>
                        Yes, if the key file is on your phone: the interface fully works on mobile devices. Signing is done in the browser
                        the same way as on a computer.
                    </p>
                </Question>
                <Question title="How do I print or save a page of the manual?">
                    <p>
                        Open the page of the manual and press Ctrl + P (⌘ + P on a Mac): only the text of the page is printed, without the
                        menu and the search. To keep it as a file, choose the “Save as PDF” printer.
                    </p>
                </Question>
            </Faq>
        </>
    );
}
