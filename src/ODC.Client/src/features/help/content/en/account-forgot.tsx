import { Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-forgot" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                ODC has no self-service password recovery — this way nobody can take over your access knowing only your email. You set a new
                password after an administrator resets the old one.
            </p>
            <ul>
                <li>
                    <strong>Forgot your password</strong> — contact the HR department or the system administrator. After the password is
                    reset, you receive the email “Your ODC password has been reset”. Open it (or click <Ui>Activate</Ui> on the sign-in
                    page) and go through the activation: email → code from the email → new password → authenticator code (it stays linked) —
                    and you are in the cabinet (see “<Ref to="account-activation">Account activation</Ref>”).
                </li>
                <li>
                    <strong>Changed or lost your phone</strong> — link the new one yourself: on the <Ui>Security</Ui> tab of your profile,
                    click <Ui>Replace the authenticator</Ui> and enter a code from the old phone or a recovery code (see “
                    <Ref to="profile-security">Security: password, 2FA, recovery codes</Ref>”). Without the phone you can sign in with a
                    recovery code or a passkey. If you have none of these, the administrator resets the authenticator: at the next sign-in
                    you enter a code from an email and link a new one.
                </li>
                <li>
                    <strong>Suspect someone else knows your password</strong> — change your password immediately: the sign-ins on all other
                    devices end within a few minutes (see “<Ref to="account-change-password">Changing your password</Ref>”).
                </li>
            </ul>
        </>
    );
}
