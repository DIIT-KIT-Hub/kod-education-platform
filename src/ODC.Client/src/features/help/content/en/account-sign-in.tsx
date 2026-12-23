import loginImage from "@/features/help/images/en/login.webp";
import { Figure, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-sign-in" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Steps>
                <li>
                    Enter your <Ui>Email</Ui> and <Ui>Password</Ui>.
                </li>
                <li>
                    If you wish, check <Ui>Remember me on this device</Ui> — the sign-in is then kept after the browser is closed (without
                    it, the sign-in ends as soon as you close the browser). Don't do this on shared computers.
                </li>
                <li>
                    Click <Ui>Continue</Ui>.
                </li>
                <li>
                    On the <Ui>Authenticator code</Ui> page, enter the 6-digit code from the app in the <Ui>Verification code</Ui> field and
                    click <Ui>Sign in</Ui>.
                </li>
            </Steps>
            <Figure
                src={loginImage}
                alt="The sign-in page"
                caption="The sign-in page: email, password and, on the next step, the authenticator code."
            />
            <h2>Signing in with a passkey</h2>
            <p>
                If you added a passkey in your profile, click <Ui>Sign in with a passkey</Ui> and confirm the way you unlock the device:
                with a fingerprint, your face or a PIN. The email, the password and the authenticator code are not needed then. How to add a
                passkey is described in “<Ref to="profile-security">Security: password, 2FA, recovery codes</Ref>”.
            </p>
            <h2>The authenticator code</h2>
            <p>
                Each code can be used <strong>only once</strong>. If a code has just been used (for example, you signed out and are signing
                in again right away), wait for the next code in the app — the cabinet will say “The code is incorrect or has expired. Try
                the next code.”
            </p>
            <p>
                If codes are not accepted, make sure automatic time is turned on on your phone: the codes depend on the clock, and the
                allowed drift is up to 30 seconds.
            </p>
            <p>
                Has the administrator reset your authenticator? After the password the page <Ui>Confirm that it is you</Ui> opens: click{" "}
                <Ui>Send code</Ui>, enter the code from the email and link the new app. If you have no access to that mailbox, the
                administrator first changes the address of your account.
            </p>
            <p>
                After signing in you return to the page that redirected you to sign in, or to <Ui>Home</Ui>.
            </p>
        </>
    );
}
