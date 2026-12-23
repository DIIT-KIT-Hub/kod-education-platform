import { Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-security" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The “Account security” card on the user's page. Every action except <Ui>Send the invitation again</Ui> requires
                confirmation.
            </p>
            <p>
                If more than 10 minutes have passed since the sign-in or the last confirmation, the cabinet resets, blocks and unblocks only
                after the second factor: a code from the app or a passkey. It protects saving the card, creating and importing users,
                changes to roles and actions with organizations the same way.
            </p>
            <Table>
                <thead>
                    <tr>
                        <th>Button</th>
                        <th>Required permission</th>
                        <th>What happens</th>
                        <th>When to use</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Block</td>
                        <td>Manage users</td>
                        <td>A new sign-in becomes impossible, the sign-ins on all devices end within a few minutes. “Account blocked”.</td>
                        <td>Dismissal, long absence, suspected compromise.</td>
                    </tr>
                    <tr>
                        <td>Unblock</td>
                        <td>Manage users</td>
                        <td>
                            Sign-in is allowed again. An owner who has not activated the account yet, or whose password was reset meanwhile,
                            gets an email with the activation button. “Account unblocked”.
                        </td>
                        <td>The employee returns.</td>
                    </tr>
                    <tr>
                        <td>Send the invitation again</td>
                        <td>Account security</td>
                        <td>
                            The user gets the invitation email with the “Activate the account” button again. The button is shown only for
                            active accounts awaiting activation. “Invitation sent to …”.
                        </td>
                        <td>The user didn't receive or deleted the invitation email.</td>
                    </tr>
                    <tr>
                        <td>Reset password</td>
                        <td>Account security</td>
                        <td>
                            The password and the passkeys are removed, the sign-ins on all devices end within a few minutes. The user
                            receives the email “Your ODC password has been reset” and sets a new password through the activation (email →
                            code → password → code from the authenticator, which stays linked). Until then the account is marked “Awaiting
                            activation”. The administrator never sees the new password. “The password has been reset. The user will get an
                            email with instructions.” The owner of a blocked account is only told: the activation does not work until the
                            account is unblocked, and an email with the activation button follows then.
                        </td>
                        <td>The user forgot their password.</td>
                    </tr>
                    <tr>
                        <td>Reset authenticator</td>
                        <td>Account security</td>
                        <td>
                            2FA is turned off, recovery codes are revoked, the passkeys are removed, the sign-ins on all devices end within
                            a few minutes. At the next sign-in the user enters the password and a code sent to the account's email, then
                            links a new phone. The owner is told of the reset by email. “Authenticator reset”.
                        </td>
                        <td>The user lost the phone and has no recovery codes. Everyone else replaces the authenticator in the profile.</td>
                    </tr>
                    <tr>
                        <td>Sign out all sessions</td>
                        <td>Account security</td>
                        <td>
                            All of the user's sign-ins on all devices end within a few minutes; the temporary lockout after failed sign-in
                            attempts is also lifted. “Sessions signed out”.
                        </td>
                        <td>The user forgot to sign out on someone else's device; the account needs unlocking after failed sign-ins.</td>
                    </tr>
                </tbody>
            </Table>
            <p>
                “Within a few minutes” means at most 5 minutes: nothing can be opened or changed within seconds, and only new messages may
                keep arriving on a page that is already open.
            </p>
            <p>
                Before resetting a password or an authenticator, make sure the request really comes from the account owner (in person or via
                a known phone number). If they have no access to their mailbox, change the address on the card first: a new authenticator
                cannot be linked without the code from the email. Below the card are the “Created” and “Last sign-in” dates and, if the user
                added any, the number of passkeys.
            </p>
            <p>
                You cannot block your own account on the card, nor change its email, password or authenticator: that is done in the profile,
                where the cabinet checks that it is you. Your own card has no reset buttons but the link{" "}
                <Ui>Change your own password or authenticator</Ui>.
            </p>
            <p>
                When failed attempts limit an account, the card's header shows <Ui>Sign-in limited</Ui>, and below the buttons until when:{" "}
                <Ui>Sign-in locked until</Ui> (wrong authenticator codes), <Ui>Sign-in from new devices locked until</Ui> (password guessing
                from many places; on devices the user has signed in on before they sign in as usual), <Ui>Activation paused until</Ui>{" "}
                (wrong activation codes) or <Ui>Long codes only: too many wrong attempts</Ui> (too many wrong activation codes in total:
                from then on only 12-character codes that cannot be guessed are sent and there are no more pauses — an outsider cannot lock
                the owner out). <Ui>Sign out all sessions</Ui> lifts the sign-in locks, <Ui>Send the invitation again</Ui> the activation
                limits; otherwise they end by themselves. The activation page does not tell the user about a pause, so an outsider cannot
                find out whether the account exists.
            </p>
        </>
    );
}
