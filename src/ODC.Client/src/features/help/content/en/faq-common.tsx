import { Faq, Question, Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "faq-common" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <Faq>
            <Question title="How do I get access to the cabinet?">
                <p>
                    Contact HR or an administrator: there is no self-registration. Once your account is created, you get an invitation email
                    and choose the password yourself. Learn more: <Ref to="account-activation" />.
                </p>
            </Question>
            <Question title="What if I forgot my password?">
                <p>
                    Ask an administrator to reset it. Then set a new one with a code from an email. Learn more: <Ref to="account-forgot" />.
                </p>
            </Question>
            <Question title="Why doesn't the cabinet accept the authenticator code?">
                <p>
                    Most often the time on the phone is off: turn on automatic date and time. Each code works once, so wait for the next one
                    after a failed attempt. If the app has several entries for the cabinet, use the newest.
                </p>
            </Question>
            <Question title="How do I sign in if I lost my phone?">
                <p>
                    Sign in with a recovery code or a passkey, then replace the authenticator in your profile. If you have neither, an
                    administrator resets the authenticator. Learn more: <Ref to="account-recovery" />.
                </p>
            </Question>
            <Question title="Why does the cabinet ask me to sign in again?">
                <p>
                    A session ends after an hour without activity, and after 12 hours at the latest. The same happens if you closed the
                    browser without ticking <Ui>Remember me on this device</Ui>, or changed the password on another device. Learn more:{" "}
                    <Ref to="account-sessions" />.
                </p>
            </Question>
            <Question title="What does the maintenance message mean?">
                <p>
                    Work on the cabinet is planned. The banner shows when it begins and how long it should last. Save your changes and
                    finish signing before then. While the cabinet is view only, you can read documents, but not change or sign them.
                </p>
                <p>
                    The maintenance page means that the cabinet is closed for a while. Saved documents and signatures aren't lost. If you
                    were filling something in, keep the page open: what you typed stays there, and you can save it again afterwards. The
                    cabinet opens by itself.
                </p>
            </Question>
            <Question title="Why is a section missing from the menu?">
                <p>
                    The menu shows only the sections you have permission for. Check <Ui>My permissions</Ui> in your profile and ask an
                    administrator to add the one you need. Reload the page once they have done it. Learn more: <Ref to="intro-access" />.
                </p>
            </Question>
            <Question title="Why can't I see a document I was told about?">
                <p>
                    The participants of a route see a document only after its author sends it. Seeing the documents of a unit or the whole
                    organization takes a separate permission. Learn more: <Ref to="documents-visibility" />.
                </p>
            </Question>
            <Question title="My document was declined. What now?">
                <p>
                    Read the reason on the document's page, correct the document and send it again. If the file stays the same, those who
                    have already signed don't sign twice, but approvals and acknowledgements have to be given again. Learn more:{" "}
                    <Ref to="documents-edit" />.
                </p>
            </Question>
            <Question title="Can I change a document I've already sent?">
                <p>
                    Yes, as long as nobody has signed it: the author clicks <Ui>Withdraw</Ui> and edits the document. After the first
                    signature it can be changed only if someone it is waiting for declines it. Learn more: <Ref to="documents-author" />.
                </p>
            </Question>
            <Question title="Does my key or its password reach the server?">
                <p>
                    No. Only your browser uses the key file and the password, and the cabinet gets the finished signature. Learn more:{" "}
                    <Ref to="signing-how" />.
                </p>
            </Question>
            <Question title="Can I sign with a key on a token or in the cloud?">
                <p>
                    Not yet: this will be added later. For now you need a key file from your provider. Learn more: <Ref to="signing-keys" />
                    .
                </p>
            </Question>
            <Question title="Can I sign a document from my phone?">
                <p>
                    Yes, if the key file is saved on the phone. The steps are the same as on a computer. Learn more:{" "}
                    <Ref to="documents-sign" />.
                </p>
            </Question>
        </Faq>
    );
}
