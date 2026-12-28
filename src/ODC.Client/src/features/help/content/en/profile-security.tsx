import { Figure, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-security" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open your profile and the <Ui>Security</Ui> tab. You usually sign in with a password and a code from the app. A passkey
                replaces both, and a recovery code replaces only the code from the app.
            </p>
            <Figure
                name="profile-security"
                alt="The Security tab: the cards of the password, two-factor authentication and passkeys"
                caption="Every way to sign in has a card of its own."
            />
            <h2>Password</h2>
            <p>
                Click <Ui>Change password</Ui>. Which password will do: <Ref to="account-change-password" />.
            </p>
            <h2>A new phone</h2>
            <p>Move the authenticator app to a new phone yourself:</p>
            <Steps>
                <li>
                    In the “Two-factor authentication” card, click <Ui>Replace the authenticator</Ui>.
                </li>
                <li>
                    Enter a code from the previous app or a recovery code and click <Ui>Continue</Ui>.
                </li>
                <li>Scan the QR code with the new app.</li>
                <li>
                    Enter the <Ui>Code from the new app</Ui> and click <Ui>Link the new authenticator</Ui>.
                </li>
                <li>
                    Save the 10 new recovery codes from the page “New recovery codes” and click <Ui>Back to the profile</Ui>. They won't be
                    shown again.
                </li>
            </Steps>
            <p>
                You have 15 minutes, and the previous app works all that time. After the replacement, its codes and the old recovery codes
                stop working. Sign-ins on other devices end, and passkeys stay.
            </p>
            <p>
                If you have neither the old phone nor recovery codes, you need the administrator: <Ref to="account-recovery" />.
            </p>
            <h2>Recovery codes</h2>
            <p>The card shows how many codes are left. Create new ones if you're running low or someone else may have seen them:</p>
            <Steps>
                <li>
                    Click <Ui>Create new codes</Ui>.
                </li>
                <li>
                    Enter the <Ui>Code from the authenticator app</Ui> and click <Ui>Create new codes</Ui> again.
                </li>
                <li>
                    Confirm with <Ui>Create codes</Ui>. The previous codes stop working.
                </li>
                <li>
                    On the page “New recovery codes”, click <Ui>Copy codes</Ui> and keep them in a safe place.
                </li>
                <li>
                    Click <Ui>Back to the profile</Ui>. After that the codes won't be shown again.
                </li>
            </Steps>
            <h2>Passkeys</h2>
            <p>
                With a passkey, the device itself checks that it's you: by your fingerprint, face or PIN. This data never reaches the
                cabinet.
            </p>
            <Steps>
                <li>
                    Click <Ui>Add passkey</Ui>.
                </li>
                <li>
                    Enter the <Ui>Name of the new passkey</Ui>, such as “Work laptop”, and a code from the authenticator app.
                </li>
                <li>
                    Click <Ui>Add passkey</Ui> again and confirm in the window of the browser or device.
                </li>
            </Steps>
            <p>
                The “Synced” mark means the passkey is available on several of your devices. One without it works on a single device, so add
                another. You can have up to 10 passkeys.
            </p>
            <p>
                If you lose a device, remove its passkey from the list and <Ref to="profile-sessions">sign out on other devices</Ref>. If an
                administrator resets your password or authenticator, you'll have to add all passkeys again.
            </p>
            <h2>Emails about changes</h2>
            <p>
                The cabinet emails you when your password, authenticator, recovery codes or passkeys change. You also get an email when
                someone uses a recovery code or enters your password in a new browser with a wrong code. If it wasn't you, change the
                password and contact the administrator.
            </p>
            <Related topics={["account-sign-in", "account-recovery", "account-lockout", "profile-sessions"]} />
        </>
    );
}
