import { Ref, Related, Table, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "account-lockout" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                After several mistakes in a row, the cabinet stops accepting sign-in attempts for a while. Find the message you see in the
                table.
            </p>
            <Table caption="Messages when a sign-in fails" columns={["Message", "What happened", "What to do"]}>
                <tr>
                    <th scope="row">“Too many failed sign-in attempts. Try again in … s.”</th>
                    <td>A wrong password was entered several times from this device or network.</td>
                    <td>Wait for the time shown. It doubles after every new mistake, up to 15 minutes.</td>
                </tr>
                <tr>
                    <th scope="row">“Too many attempts”</th>
                    <td>A wrong authenticator or recovery code was entered five times in a row.</td>
                    <td>Wait 15 minutes. After another mistake the pause is twice as long: 30 minutes, an hour, at most a day.</td>
                </tr>
                <tr>
                    <th scope="row">“Incorrect email or password…”</th>
                    <td>
                        There is a mistake in what you typed, or sign-in is still locked. During a lockout the cabinet refuses even the
                        right password.
                    </td>
                    <td>Check the address and the keyboard layout. If everything is right, wait 15 minutes and try again.</td>
                </tr>
                <tr>
                    <th scope="row">“This account is blocked. Contact your administrator.”</th>
                    <td>An administrator has blocked the account.</td>
                    <td>Contact the administrator of your organization. This block doesn't go away by itself.</td>
                </tr>
            </Table>
            <p>Mistakes in your profile count as wrong codes too: a wrong current password or a wrong confirmation code.</p>
            <h2>How to sign in without waiting</h2>
            <p>Try one of these:</p>
            <ul>
                <li>
                    Sign in with a <Ref to="account-sign-in">passkey</Ref> if you have added one: a lockout after wrong codes doesn't affect
                    it.
                </li>
                <li>
                    Use a browser you have signed in from before: a lockout caused by someone else guessing your password usually doesn't
                    affect it.
                </li>
                <li>Ask an administrator to lift the lockout.</li>
                <li>
                    If you have forgotten your password, don't guess it: <Ref to="account-forgot" />.
                </li>
            </ul>
            <h2>If it wasn't you</h2>
            <p>
                The cabinet asks for an authenticator code only after the right password. That's why you get an email about such mistakes:
            </p>
            <ul>
                <li>“ODC sign-in temporarily locked” — several wrong codes in a row;</li>
                <li>“A failed ODC sign-in with your password” — a wrong code in a browser you have never signed in from.</li>
            </ul>
            <Warning title="Someone may know your password">
                If these attempts weren't yours, <Ref to="account-change-password">change your password</Ref> at once. If you can't sign in,
                ask an administrator to reset it.
            </Warning>
            <Related topics={["account-sign-in", "account-forgot", "account-security-tips"]} />
        </>
    );
}
