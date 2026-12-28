import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-sessions" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>A session works only in the browser you signed in with. On another device you sign in separately.</p>
            <h2>When a session ends by itself</h2>
            <p>The cabinet asks you to sign in again:</p>
            <ul>
                <li>
                    <strong>After an hour of inactivity.</strong> Pointer movements, touches and key presses in any tab of the cabinet count
                    as activity. An open page alone doesn't prolong the session.
                </li>
                <li>
                    <strong>12 hours after you signed in</strong>, even if you have been working all the time.
                </li>
                <li>
                    <strong>When you close the browser</strong>, if you didn't check <Ui>Remember me on this device</Ui> when signing in.
                </li>
            </ul>
            <p>
                Two minutes before an inactive session ends, the window “Are you still here?” appears. Move the pointer or click{" "}
                <Ui>Continue working</Ui>.
            </p>
            <p>
                Five minutes before the 12-hour limit, the window “Your session is about to end” appears. This limit can't be extended, so
                save your work and sign in again.
            </p>
            <h2>How to sign out</h2>
            <Steps>
                <li>
                    Click <Ui>Sign out</Ui> next to your name at the bottom of the menu. On a phone or tablet, open <Ui>Menu</Ui> in the top
                    bar first.
                </li>
                <li>
                    In the window “Sign out of the cabinet?”, click <Ui>Sign out</Ui>.
                </li>
            </Steps>
            <p>
                This signs you out of this browser only. To end your other sessions, use the page <Ref to="profile-sessions" />.
            </p>
            <Note title="If you see “Sign-out not finished”">
                There is no connection to the server, so the session in this browser is still active. Don't close this tab: the cabinet
                finishes signing out as soon as the connection is back. Close the cabinet's other tabs: they still show your data.
            </Note>
            <h2>When sessions on other devices end</h2>
            <p>Other devices lose access within seconds if:</p>
            <ul>
                <li>you changed your password, replaced the authenticator or signed out on other devices;</li>
                <li>an administrator blocked your account, reset the password or the authenticator, or ended your sessions.</li>
            </ul>
            <Related topics={["profile-sessions", "account-sign-in", "account-security-tips"]} />
        </>
    );
}
