import { Code, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-recovery" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>You received recovery codes when you connected the authenticator app. Each of them works once.</p>
            <Steps>
                <li>
                    On the sign-in page, enter your email and password and click <Ui>Continue</Ui>.
                </li>
                <li>
                    Instead of entering a code from your phone, click <Ui>Sign in with a recovery code</Ui>.
                </li>
                <li>
                    Enter one of your codes in the <Ui>Recovery code</Ui> field and click <Ui>Sign in</Ui>. A code looks like{" "}
                    <Code>XXXX-XXXX-XXXXX</Code>.
                </li>
            </Steps>
            <p>This session ends when you close the browser, even if you asked to be remembered on the device.</p>
            <h2>What to do after signing in</h2>
            <p>It depends on what happened to your phone:</p>
            <ul>
                <li>
                    If the phone is lost or replaced, <Ref to="profile-security">connect a new authenticator</Ref>. You will need one more
                    recovery code for that.
                </li>
                <li>If the phone turns up, you don't need to change anything.</li>
                <li>
                    If only a few codes are left, create new ones in your profile. The cabinet asks for a code from the authenticator app.
                </li>
            </ul>
            <p>
                You get the email “An ODC recovery code was used” with the number of codes left. If it wasn't you who entered the code,
                contact your administrator at once.
            </p>
            <h2>If you have no recovery codes</h2>
            <p>
                Sign in with a passkey if you have added one. If you haven't, an administrator can restore your access:{" "}
                <Ref to="account-forgot" />.
            </p>
            <Related topics={["profile-security", "account-sign-in"]} />
        </>
    );
}
