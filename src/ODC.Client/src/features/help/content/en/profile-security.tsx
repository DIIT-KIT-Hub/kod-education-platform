import profileSecurityImage from "@/features/help/images/en/profile-security.webp";
import { Figure, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-security" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The <Ui>Security</Ui> tab has five cards. The first four are described below, the <Ui>Other devices</Ui> card — in “
                <Ref to="profile-sessions">Signing out on other devices</Ref>”.
            </p>
            <Figure
                src={profileSecurityImage}
                alt="Account security"
                caption="Profile → Security: the password, passkeys, recovery codes and sign-ins on other devices."
            />
            <h2>Password</h2>
            <p>
                The <Ui>Change password</Ui> button opens the password change form (see “
                <Ref to="account-change-password">Changing your password</Ref>”).
            </p>
            <h2>Two-factor authentication</h2>
            <p>
                Shows the status: <Ui>Enabled</Ui> or <Ui>Not set up</Ui>. Changed your phone? Ask the administrator to reset your
                authenticator — you will set up the new one the next time you sign in.
            </p>
            <h2>Passkeys</h2>
            <p>
                A passkey signs you in without the password and the code: the device checks you itself, by a fingerprint, your face or a
                PIN. The passkey is kept on the device or in a password manager and works only on the cabinet's real site, so a fake one
                cannot lure it out. Your fingerprint, face and device PIN are never sent to the cabinet.
            </p>
            <Steps>
                <li>
                    Click <Ui>Add passkey</Ui>.
                </li>
                <li>
                    Enter a name in the <Ui>Name of the new passkey</Ui> field, to recognize it in the list later, and the current code from
                    the authenticator app.
                </li>
                <li>
                    Click <Ui>Add passkey</Ui> and confirm in the window of the browser or the device.
                </li>
                <li>The passkey appears in the list, and you get an email about it.</li>
            </Steps>
            <p>
                The <Ui>Synced</Ui> mark means that a password manager keeps the passkey on several of your devices. One without it lives on
                a single device, so add another. You can have up to 10 passkeys. The password and the authenticator stay: use them where
                there is no passkey.
            </p>
            <p>
                Lost a device? Remove its passkey from the list and click <Ui>Sign out on other devices</Ui>. When an administrator resets
                the password or the authenticator, all passkeys are removed: add them again after signing in.
            </p>
            <h2>Recovery codes</h2>
            <p>Shows how many codes are left. If you are running low on codes or suspect someone has seen them, create a new set:</p>
            <Steps>
                <li>
                    Click <Ui>Create new codes</Ui> — a field for the code opens.
                </li>
                <li>
                    Open the authenticator app and enter the current 6-digit code in the <Ui>Code from the authenticator app</Ui> field.
                    This is an extra confirmation: without your phone the codes cannot be changed, even by someone who has access to your
                    signed-in browser.
                </li>
                <li>
                    Click <Ui>Create new codes</Ui> and confirm with <Ui>Create codes</Ui>: the old codes will stop working.
                </li>
                <li>
                    10 new codes appear. Click <Ui>Copy</Ui> and save them — they will not be shown again. The old codes no longer work.
                </li>
            </Steps>
            <p>
                A wrong code shows the message “The code is incorrect or has already been used. Enter the next code from the app.” Wrong
                codes count towards the failed attempts limit (5 attempts — blocked for 15 minutes, each next lockout twice as long).
            </p>
        </>
    );
}
