import { Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-forgot" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An administrator resets a forgotten password, and you choose the new one yourself. You can usually connect a new phone
                without an administrator.
            </p>
            <h2>If you forgot your password</h2>
            <Steps>
                <li>Ask the administrator of your organization to reset the password.</li>
                <li>
                    In the email “Your ODC password has been reset”, click <Ui>Choose a new password</Ui>. If there is no email, click{" "}
                    <Ui>Activate</Ui> on the sign-in page.
                </li>
                <li>Confirm your email with the code you are sent and choose a new password.</li>
                <li>Enter a code from the authenticator app: it stays connected.</li>
            </Steps>
            <p>
                A reset ends all your sign-ins and removes your passkeys. <Ref to="profile-security">Add them again</Ref> after you sign in.
            </p>
            <p>
                If you sign in with the password of your organization's directory, recover it where you always do: ODC neither keeps nor
                changes that password.
            </p>
            <h2>If you changed your phone</h2>
            <p>
                Sign in as usual while you still have the old phone, or with a <Ref to="account-recovery">recovery code</Ref>. Then{" "}
                <Ref to="profile-security">replace the authenticator</Ref> in your profile. That takes a code from the old phone or one more
                recovery code.
            </p>
            <h2>If you lost your phone</h2>
            <Steps>
                <li>Sign in with a recovery code, or with a passkey on another device.</li>
                <li>
                    On the <Ui>Security</Ui> tab of your profile, click <Ui>Replace the authenticator</Ui> and enter a recovery code.
                </li>
                <li>Remove the passkey of the lost phone if there was one.</li>
            </Steps>
            <p>Once you connect the new authenticator, sign-ins on other devices end.</p>
            <h2>If you have neither the phone nor recovery codes</h2>
            <p>
                Ask an administrator to reset the authenticator. At the next sign-in you enter your password, then a code from an email, and
                connect a new app. The steps are on the page <Ref to="account-sign-in" />.
            </p>
            <Related topics={["account-activation", "account-recovery", "profile-security"]} />
        </>
    );
}
