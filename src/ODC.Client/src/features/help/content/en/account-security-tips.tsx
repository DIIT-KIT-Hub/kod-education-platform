import { Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-security-tips" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>A password alone isn't enough to sign in, but part of the protection is up to you.</p>
            <h2>Password and codes</h2>
            <ul>
                <li>Don't use your cabinet password in other services. Keep your passwords in a password manager.</li>
                <li>Never share your password, codes from emails, codes from the app or recovery codes. ODC staff never ask for them.</li>
                <li>Keep the recovery codes separately from your phone.</li>
                <li>
                    Add a <Ref to="profile-security">passkey</Ref>: it doesn't work on a fake site.
                </li>
            </ul>
            <h2>Your signing key</h2>
            <ul>
                <li>Don't send the key file or its password to anyone, not even colleagues. Everyone signs with their own key.</li>
                <li>Don't keep the password next to the key file.</li>
                <li>If the key is lost or someone could have copied it, contact the provider at once to suspend the certificate.</li>
            </ul>
            <p>
                When you sign, the key file and its password never leave your device. More on this: <Ref to="signing-how" />.
            </p>
            <h2>Someone else's or a shared computer</h2>
            <ul>
                <li>
                    Don't check <Ui>Remember me on this device</Ui>.
                </li>
                <li>Don't add a passkey on it.</li>
                <li>Don't leave your key file on it.</li>
                <li>
                    <Ref to="account-sessions">Sign out of the cabinet</Ref> when you finish.
                </li>
            </ul>
            <h2>If someone may have used your account</h2>
            <p>Act at once if you got an email about a change you didn't make, or lost a device:</p>
            <Steps>
                <li>
                    <Ref to="account-change-password">Change your password</Ref>. Sign-ins on other devices end.
                </li>
                <li>
                    On the <Ui>Security</Ui> tab of your profile, remove the passkeys you don't recognize and the one of the lost device.
                </li>
                <li>Create new recovery codes there: the previous ones stop working.</li>
                <li>Tell the administrator of your organization.</li>
            </Steps>
            <p>
                If you have just signed in from a new browser and the cabinet does not let you change the password, do it on a device you
                have used for longer. If you have no such device at hand, ask your administrator right away to end all your sessions:{" "}
                <Ref to="profile-sessions" />.
            </p>
            <Related topics={["profile-security", "profile-sessions", "signing-keys"]} />
        </>
    );
}
