import { Figure, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-sign-in" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Before the first sign-in, you need to <Ref to="account-activation">activate</Ref> your account. After that, you sign in in
                one of two ways.
            </p>
            <h2>Sign in with a password</h2>
            <Steps>
                <li>
                    Enter your <Ui>Email</Ui> and <Ui>Password</Ui>.
                </li>
                <li>
                    On your own device, check <Ui>Remember me on this device</Ui> to stay signed in after you close the browser.
                </li>
                <li>
                    Click <Ui>Continue</Ui>.
                </li>
                <li>
                    Open the authenticator app on your phone and enter the 6-digit code in the <Ui>Verification code</Ui> field.
                </li>
            </Steps>
            <p>After the last digit, the home page opens, or the page your link led to.</p>
            <Figure
                name="login"
                alt="The sign-in form: email, password, the “Remember me” check box and the buttons “Continue” and “Sign in with a passkey”"
            />
            <h2>Sign in with a passkey</h2>
            <p>
                A passkey replaces the email, the password and the code. You add it in your profile first: <Ref to="profile-security" />.
            </p>
            <Steps>
                <li>
                    On the sign-in page, click <Ui>Sign in with a passkey</Ui>.
                </li>
                <li>Confirm the way you unlock the device: with a fingerprint, your face or a PIN.</li>
            </Steps>
            <p>
                If the button isn't there, this browser doesn't support passkeys. Sign in with your password or open the cabinet in another
                browser.
            </p>
            <h2>If the code is refused</h2>
            <p>Check the following:</p>
            <ul>
                <li>Each code works once. If you have just used it, wait until the app shows the next one.</li>
                <li>Codes depend on the time. Turn on automatic date and time on your phone.</li>
                <li>Make sure you took the code of the “ODC” entry, not of another service.</li>
                <li>
                    If your phone isn't at hand, use a <Ref to="account-recovery">recovery code</Ref>.
                </li>
            </ul>
            <h2>If an administrator reset your authenticator</h2>
            <p>After the password, the page “Confirm that it is you” opens.</p>
            <Steps>
                <li>
                    Click <Ui>Send code</Ui>.
                </li>
                <li>
                    Enter the code from the email and click <Ui>Confirm the code</Ui>.
                </li>
                <li>
                    Connect the authenticator app and keep the new recovery codes, as <Ref to="account-activation">during activation</Ref>.
                </li>
            </Steps>
            <p>If you have no access to that mailbox, ask an administrator to change the address of your account.</p>
            <Related topics={["account-recovery", "account-lockout", "account-sessions"]} />
        </>
    );
}
