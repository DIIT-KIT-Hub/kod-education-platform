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
            <h2>How to end one session</h2>
            <p>
                The “Active sessions” card shows every session in force: the browser and system, the IP address, and the times of the
                sign-in and of the last activity. The one you are using now is marked “This device”.
            </p>
            <p>
                “Bound to the device” means that the browser renews the session with a key that cannot be copied from this device. You see
                it when the browser supports such binding. A session without the mark works as usual too.
            </p>
            <Steps>
                <li>
                    Next to the session you don't need, click <Ui>End</Ui>.
                </li>
                <li>
                    In the confirmation window, click <Ui>End session</Ui>. The cabinet may ask for a code from your authenticator app or a
                    passkey.
                </li>
            </Steps>
            <p>
                If you don't recognize a session, end it and change your password: <Ref to="account-change-password" />.
            </p>
            <h2>Why an older session does not end</h2>
            <p>
                For the first day after you sign in from a new browser, older sessions are marked “Protected” and cannot be ended from
                there. This way, someone who learned your password and code cannot lock you out of the cabinet. During that day the new
                browser also cannot change your password or authenticator while an older session is in force.
            </p>
            <p>
                End the unwanted session on a device you have used for longer: it has no such limit. If you have no such device at hand, ask
                your administrator. A session nobody uses also ends by itself after an hour.
            </p>
            <h2>If someone knows your password</h2>
            <p>
                Change the password: <Ref to="account-change-password" />. The sessions on other devices end by themselves, so you don't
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
