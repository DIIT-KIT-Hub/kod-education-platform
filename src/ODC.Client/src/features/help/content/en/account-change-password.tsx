import { Ref, Related, Steps, Table, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-change-password" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>Change your password at once if someone else may have learned it or if you have used it in another service.</p>
            <Steps>
                <li>
                    Open <Ui>Profile</Ui> → <Ui>Security</Ui> and click <Ui>Change password</Ui>.
                </li>
                <li>
                    Enter your <Ui>Current password</Ui>.
                </li>
                <li>
                    Enter the same new password in the <Ui>New password</Ui> and <Ui>Confirm new password</Ui> fields.
                </li>
                <li>
                    Click <Ui>Save password</Ui>. The message “Password changed” appears.
                </li>
            </Steps>
            <p>
                Sign-ins on all other devices end within seconds, while you stay signed in in this browser. You get the email “Your ODC
                password was changed”.
            </p>
            <h2>What the password must be like</h2>
            <p>Requirements for a new password:</p>
            <ul>
                <li>It has 12 to 128 characters.</li>
                <li>Letters of any language are fine. Capitals, digits and symbols are not required.</li>
                <li>It isn't made only of common words, sequences, years or names.</li>
                <li>It doesn't appear in known data breaches.</li>
                <li>It differs from the current one.</li>
            </ul>
            <Tip>A phrase of several unrelated words is the easiest to remember.</Tip>
            <h2>If the password is refused</h2>
            <Table caption="Messages when changing a password" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“Incorrect current password.”</th>
                    <td>
                        Enter the password you sign in with now. After 5 mistakes in a row, sign-in is{" "}
                        <Ref to="account-lockout">temporarily locked</Ref>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“This password is easy to guess…”</th>
                    <td>Add a few more unusual words to the phrase.</td>
                </tr>
                <tr>
                    <th scope="row">“This password appears in known data breaches. Choose a different one.”</th>
                    <td>Think of another one. If you use this password in other services, change it there too.</td>
                </tr>
            </Table>
            <p>
                If you don't remember your current password, an administrator resets it: <Ref to="account-forgot" />.
            </p>
            <Related topics={["account-sessions", "account-security-tips", "profile-security"]} />
        </>
    );
}
