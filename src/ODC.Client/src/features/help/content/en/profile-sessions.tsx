import { Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-sessions" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>Use this if you forgot to sign out on someone else's computer or lost your phone or laptop.</p>
            <Steps>
                <li>
                    Open your profile and the <Ui>Security</Ui> tab.
                </li>
                <li>
                    In the “Other devices” card, click <Ui>Sign out on other devices</Ui>.
                </li>
                <li>Confirm. The message “Sign-ins on other devices have ended” appears.</li>
            </Steps>
            <p>You stay signed in in this browser. Other devices lose access within seconds, and you have to sign in there again.</p>
            <h2>If someone knows your password</h2>
            <p>
                Change the password: <Ref to="account-change-password" />. The sign-ins on other devices end by themselves, so you don't
                need to sign out separately.
            </p>
            <h2>If a device is lost</h2>
            <p>
                After you sign out, remove the passkey of that device. If it had your authenticator app, replace the authenticator:{" "}
                <Ref to="profile-security" />.
            </p>
            <Related topics={["account-sessions", "account-security-tips"]} />
        </>
    );
}
