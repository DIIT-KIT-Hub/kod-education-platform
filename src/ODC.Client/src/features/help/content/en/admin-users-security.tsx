import { Ref, Related, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-security" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                All access actions are on the user's card, in the “Account security” block. Open the card from the{" "}
                <Ref to="admin-users-list">user list</Ref> and choose the action that fits the situation.
            </p>
            <h2>Which action to choose</h2>
            <Table caption="Access actions by situation" columns={["What happened", "What to click"]}>
                <tr>
                    <th scope="row">The person left, or someone else may have gained access</th>
                    <td>
                        <Ui>Block</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">The person is back at work</th>
                    <td>
                        <Ui>Unblock</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">The person forgot their password</th>
                    <td>
                        <Ui>Reset password</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">The person lost their phone and has no recovery codes</th>
                    <td>
                        <Ui>Reset authenticator</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">The person stayed signed in on someone else's device</th>
                    <td>
                        <Ui>Sign out all sessions</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">The owner made mistakes when signing in and is waiting for the lock to end</th>
                    <td>
                        <Ui>Lift the sign-in lock</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">The person didn't get the invitation email</th>
                    <td>
                        <Ui>Send the invitation again</Ui>
                    </td>
                </tr>
            </Table>
            <p>
                Blocking and unblocking need the “Manage users” permission; the other actions need “Account security”. Sometimes the cabinet
                also asks you to <Ref to="admin-overview">confirm that it is you</Ref>.
            </p>
            <Warning>
                Before you reset a password or an authenticator, make sure the owner is asking for it. Call them on a number you already
                knew.
            </Warning>
            <h2>Blocking</h2>
            <p>
                A blocked person can't sign in, and their sessions on all devices end within seconds. A page that is already open may show
                new messages for up to 5 more minutes. The person's documents and signatures stay in the cabinet.
            </p>
            <p>
                After you unblock the account, the person signs in as before. If the account still awaits activation, they get an email with
                the activation button.
            </p>
            <h2>Resetting a password</h2>
            <p>
                The cabinet removes the password and passkeys, ends all sessions, and sends the email “Your ODC password has been reset”.
                The button in the email lets the person <Ref to="account-forgot">set a new password</Ref>. The authenticator app stays
                linked.
            </p>
            <p>
                Until then, the account has the status “Awaiting activation”. You never see the new password. If the account is blocked, the
                person can set a password only after you unblock it.
            </p>
            <h2>Resetting an authenticator</h2>
            <p>
                The cabinet unlinks the app, cancels the recovery codes and passkeys, ends all sessions, and tells the owner by email. At
                the next sign-in, the person enters the password and a code from the email, then links a new app.
            </p>
            <p>
                If the person has lost access to their mailbox too, change the address on the card first. If they have recovery codes, no
                reset is needed: they <Ref to="account-recovery">sign in with a code</Ref> and replace the authenticator in the profile.
            </p>
            <h2>Signing out all sessions</h2>
            <p>
                The person is signed out on all devices; the password and authenticator don't change. This action doesn't lift a sign-in
                lock after failed attempts.
            </p>
            <h2>Lifting the sign-in lock</h2>
            <p>
                The button <Ui>Lift the sign-in lock</Ui> is on the card while a lock is in force. The count of failed attempts starts over,
                and the person's sessions go on. First make sure the owner made the mistakes, not somebody else.
            </p>
            <h2>Sending the invitation again</h2>
            <p>
                The button is there while an active account awaits activation. It sends the email again and lifts the activation limits. If
                you see “Sending email is not configured.”, ask the person to click <Ui>Activate</Ui> on the sign-in page.
            </p>
            <h2>Limits after failed attempts</h2>
            <p>
                The badge “Sign-in limited” on the card means that someone made many mistakes when signing in or activating the account.
                Every limit except long codes ends by itself at the time shown.
            </p>
            <Table caption="Sign-in and activation limits on a user's card" columns={["Label on the card", "Cause", "How to lift it now"]}>
                <tr>
                    <th scope="row">Sign-in locked until</th>
                    <td>Wrong authenticator codes or a wrong current password.</td>
                    <td>“Lift the sign-in lock”</td>
                </tr>
                <tr>
                    <th scope="row">Sign-in from new devices locked until</th>
                    <td>Many wrong passwords from unfamiliar devices. On their own devices, the person signs in as usual.</td>
                    <td>“Lift the sign-in lock”</td>
                </tr>
                <tr>
                    <th scope="row">Activation paused until</th>
                    <td>Wrong activation codes.</td>
                    <td>“Send the invitation again”</td>
                </tr>
                <tr>
                    <th scope="row">Long codes only: too many wrong attempts</th>
                    <td>A very large number of wrong activation codes. The person now gets 12-character codes.</td>
                    <td>“Send the invitation again”</td>
                </tr>
            </Table>
            <h2>Your own account</h2>
            <p>
                You can't block yourself or reset your own password on your card. It has the link{" "}
                <Ui>Change your own password or authenticator</Ui> instead, which opens the <Ref to="profile-security">ways to sign in</Ref>{" "}
                in your profile.
            </p>
            <Related topics={["account-forgot", "account-lockout", "account-activation", "admin-hierarchy"]} />
        </>
    );
}
