import profileImage from "@/features/help/images/en/profile.webp";
import { Figure, Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-overview" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Profile</Ui> in the menu or click your name at the bottom of the side menu. The profile has two tabs:{" "}
                <Ui>Profile</Ui> and <Ui>Security</Ui>.
            </p>
            <Figure src={profileImage} alt="The profile page" caption="My profile: the photo, contacts, positions, language and theme." />
            <p>
                On the <Ui>Profile</Ui> tab:
            </p>
            <ul>
                <li>
                    <strong>Card</strong> — full name, email, the <Ui>2FA enabled</Ui> badge and the time of your last sign-in.
                </li>
                <li>
                    <strong>Positions</strong> — all your positions: title, unit and role. Your primary position is marked <Ui>Primary</Ui>.
                    Click a position to open the unit's page. If you have no positions — “No positions assigned. Contact the HR department.”
                </li>
                <li>
                    <strong>Available modules</strong> — the modules of the cabinet open to you. Expand <Ui>All my permissions</Ui> to see
                    each permission with its description.
                </li>
                <li>
                    <strong>Contacts</strong> — <Ui>Email (sign-in name)</Ui> and <Ui>Phone</Ui>. Enter the number in the +380… format and
                    click <Ui>Save</Ui> — “Changes saved.” appears.
                </li>
                <li>
                    <strong>Confirm the address</strong> — this card appears while your e-mail address is not confirmed (a new or changed
                    one). Click <Ui>Send code</Ui>, enter the six-digit code from the e-mail in <Ui>Code from the email</Ui> and click{" "}
                    <Ui>Confirm</Ui>. The code is valid for 10 minutes; if you asked for a new one, the code from the previous e-mail works
                    too. Until the address is confirmed, the cabinet's e-mails to it do not contain your name, and your taxpayer ID cannot
                    be confirmed by a signature.
                </li>
                <li>
                    <strong>Taxpayer ID</strong> — your taxpayer ID (RNOKPP), without which you cannot sign (or <Ui>Not entered</Ui>), and a
                    badge: <Ui>Confirmed</Ui> — the number is already tied to your account by a signature of your key;{" "}
                    <Ui>Not confirmed</Ui> — the signing window asks for it before your first signature (see “
                    <Ref to="signing-how">How electronic signatures work in ODC</Ref>”). The administrator enters the number on your
                    employee card. A system administrator who manages every organization enters their own: type the 10 digits in the{" "}
                    <Ui>Taxpayer ID</Ui> field and click <Ui>Save</Ui>. A changed number must be confirmed by a signature again.
                </li>
            </ul>
            <p>
                Your name, email and positions are changed by the administrator of your organization or the HR department. If the data is
                wrong or you lack access to a module, contact them or the system administrator.
            </p>
            <p>
                A user administrator who manages every organization of their positions (the system administrator always) sees{" "}
                <Ui>Personal data</Ui> instead of this card and changes their own last name, first name, middle name and email. The new
                email becomes the login at once, so the change is confirmed with a code from the authenticator app (the{" "}
                <Ui>Code from the authenticator app</Ui> field appears under the email), and the previous address is told about the change.
                Positions are changed in the user administration.
            </p>
            <p>
                <strong>Interface language.</strong> The cabinet is available in Ukrainian and English. In the <Ui>Interface language</Ui>{" "}
                card, choose <Ui>Українська</Ui> or <Ui>English</Ui> — the language changes at once, without reloading the page. The
                language is saved in your profile and applies on all your devices.
            </p>
            <p>
                <strong>Theme.</strong> In the <Ui>Theme</Ui> card, choose <Ui>Light</Ui> or <Ui>Dark</Ui>. Your choice is remembered in
                this browser; until you choose, the theme follows your system settings.
            </p>
            <p>
                <strong>Colors.</strong> In the <Ui>Colors</Ui> card, you can change the colors of the theme you are using: choose a
                ready-made set (<Ui>Ocean</Ui>, <Ui>Forest</Ui>, <Ui>Lavender</Ui>, <Ui>Sunset</Ui>, <Ui>Sand</Ui>) or set your own{" "}
                <Ui>Accent color</Ui>, <Ui>Page background</Ui>, <Ui>Card background</Ui> and <Ui>Text color</Ui>, with the color picker or
                as a code such as #1f6feb. You see the changes at once; click <Ui>Save colors</Ui> to keep them or <Ui>Cancel</Ui> to go
                back. Saved colors apply on all your devices, separately for the light and the dark theme. If the chosen colors make the
                text or the buttons hard to see, <Ui>Save colors</Ui> shows warnings under the fields and asks first; you can still keep
                them with <Ui>Save anyway</Ui>. To return to the usual look, choose <Ui>Default</Ui> and save.
            </p>
        </>
    );
}
