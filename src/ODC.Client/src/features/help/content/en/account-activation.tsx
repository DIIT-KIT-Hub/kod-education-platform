import { Figure, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "account-activation" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An administrator creates your account, but without a password. You choose the password yourself, so nobody but you knows it.
            </p>
            <h2>What to prepare</h2>
            <p>You will need:</p>
            <ul>
                <li>access to your work email;</li>
                <li>a phone with an authenticator app, such as Google Authenticator or Microsoft Authenticator;</li>
                <li>a photo of yourself: the cabinet doesn't open without one.</li>
            </ul>
            <h2>Confirm your email</h2>
            <Steps>
                <li>
                    In the email “Your ODC account has been created”, click <Ui>Activate the account</Ui>. If there is no email, click{" "}
                    <Ui>Activate</Ui> on the sign-in page.
                </li>
                <li>
                    Enter your work address and click <Ui>Send code</Ui>.
                </li>
                <li>
                    Open the new email and enter the 6 digits in the <Ui>Code from the email</Ui> field. The cabinet checks the code as soon
                    as you type the last digit.
                </li>
            </Steps>
            <Figure
                name="activation"
                alt="The first step of activation: the field for a work email, the button that sends a code and all the steps at the top"
            />
            <p>
                The code is valid for 10 minutes and works only once. You can request a new one after a minute, and the previous one then
                stops working.
            </p>
            <h2>Choose a password</h2>
            <Steps>
                <li>
                    Enter the same password in the <Ui>New password</Ui> and <Ui>Confirm password</Ui> fields. It needs at least 12
                    characters; the other rules are on the page <Ref to="account-change-password" />.
                </li>
                <li>
                    Click <Ui>Save password</Ui>.
                </li>
            </Steps>
            <p>You have 15 minutes for this step after entering the code. If the time runs out, start the activation again.</p>
            <h2>Connect the authenticator</h2>
            <Steps>
                <li>In the authenticator app on your phone, add a new account.</li>
                <li>
                    Scan the QR code on the page “Secure your sign-in”. If you can't scan it, type the key shown on that page into the app.
                </li>
                <li>
                    Enter the 6-digit code from the app in the <Ui>Code from the app</Ui> field.
                </li>
                <li>
                    Click <Ui>Copy codes</Ui> and keep the 10 recovery codes in a password manager, or print them.
                </li>
                <li>
                    Click <Ui>Next</Ui>.
                </li>
            </Steps>
            <Warning>
                The recovery codes are shown only once. Without them you can't sign in with your password when your phone isn't at hand.
            </Warning>
            <h2>Add a photo</h2>
            <p>
                Choose a photo, place your face inside the circle and click <Ui>Save photo</Ui>. The cabinet opens with the message “Account
                activated”.
            </p>
            <h2>If something goes wrong</h2>
            <Table caption="Problems during activation and what to do" columns={["What happened", "What to do"]}>
                <tr>
                    <th scope="row">The email with the code didn't arrive</th>
                    <td>
                        Check the spam folder and the address you typed. Then contact your administrator: the account may not exist yet or
                        may be blocked.
                    </td>
                </tr>
                <tr>
                    <th scope="row">You mistyped the address</th>
                    <td>
                        Click <Ui>Use a different email</Ui>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">The code is refused</th>
                    <td>
                        After 5 mistakes a code stops working. Click <Ui>Send the code again</Ui> and enter the code from the newest email.
                    </td>
                </tr>
                <tr>
                    <th scope="row">The email has a long code of letters and digits</th>
                    <td>
                        Click <Ui>The email has a 12-character code</Ui> and enter all of it. Such codes are sent after many mistakes.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“Too many code requests for this address. Try again later.”</th>
                    <td>Wait an hour. The last code you were sent stays valid for its 10 minutes.</td>
                </tr>
                <tr>
                    <th scope="row">You closed the page halfway</th>
                    <td>
                        Open the activation in the same browser: it continues from the same step. If the password is already saved, sign in
                        with it on the sign-in page.
                    </td>
                </tr>
            </Table>
            <Related topics={["account-sign-in", "profile-photo", "account-security-tips"]} />
        </>
    );
}
