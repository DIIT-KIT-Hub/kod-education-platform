import { Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-overview" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To open your profile, click your name at the bottom of the main menu. On a phone or tablet, open the menu with the{" "}
                <Ui>Menu</Ui> button first.
            </p>
            <p>
                Your data and the look of the cabinet are on the <Ui>Profile</Ui> tab. The password and other ways to sign in are on the{" "}
                <Ui>Security</Ui> tab: <Ref to="profile-security" />.
            </p>
            <Figure
                name="profile"
                alt="The Profile tab: the photo, the email, the time of the last sign-in and the form of personal details"
                caption="To change the photo, click it in the first card."
            />
            <h2>Contact details and personal data</h2>
            <p>
                In the “Contact details” card, enter your <Ui>Phone</Ui> and click <Ui>Save</Ui>. The administrator of your organization
                changes your name, email and positions.
            </p>
            <p>
                If you manage users yourself, the card may be called “Personal data”. There you also change your own name and email. A new
                address needs a code from the authenticator app. After you save, sign in with the new address.
            </p>
            <h2>Confirming your address</h2>
            <p>The “Confirm the address” card appears when your address is new or changed:</p>
            <Steps>
                <li>
                    Click <Ui>Send code</Ui>.
                </li>
                <li>
                    Enter the six digits in the <Ui>Code from the email</Ui> field. The code is valid for 10 minutes.
                </li>
                <li>
                    Click <Ui>Confirm</Ui>. The message “Email confirmed” appears.
                </li>
            </Steps>
            <p>
                Until then, you can't confirm your taxpayer ID for the first signature. If you handle support requests, you get no emails
                about new ones.
            </p>
            <p>
                If the email doesn't come, click <Ui>Send the code again</Ui>. You can get up to 5 codes an hour.
            </p>
            <h2>Taxpayer ID</h2>
            <p>
                You can't sign documents without a taxpayer ID (RNOKPP, the Ukrainian taxpayer number). The administrator enters it. An
                administrator of all organizations enters their own in this card.
            </p>
            <p>
                “Not confirmed” means that the cabinet will ask you to confirm the number when you first sign. More:{" "}
                <Ref to="signing-how" />.
            </p>
            <h2>Positions and permissions</h2>
            <p>
                The “Positions” card lists all your positions and marks the main one “Primary”. The “My permissions” card describes what you
                can do in the cabinet. If you lack a permission, contact the administrator.
            </p>
            <h2>Language, theme and colors</h2>
            <Table caption="Settings of the cabinet's look" columns={["Card", "What to choose", "Where it applies"]}>
                <tr>
                    <th scope="row">Interface language</th>
                    <td>Ukrainian or English.</td>
                    <td>On all your devices.</td>
                </tr>
                <tr>
                    <th scope="row">Theme</th>
                    <td>Light or dark. At first, the cabinet follows the theme of your device.</td>
                    <td>Only in this browser.</td>
                </tr>
                <tr>
                    <th scope="row">Colors</th>
                    <td>A ready-made set or your own colors for the current theme.</td>
                    <td>On all your devices.</td>
                </tr>
            </Table>
            <p>
                You see new colors at once, but they stay only after you click <Ui>Save colors</Ui>. If the text becomes hard to read, the
                cabinet warns you. To return to the usual look, choose the <Ui>Default</Ui> set and save.
            </p>
            <p>
                Before you sign in, you can change the language on the sign-in page itself: the button with the name of the other language.
            </p>
            <Related topics={["profile-photo", "profile-security", "account-security-tips"]} />
        </>
    );
}
