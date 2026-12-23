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
                Shows the status: <Ui>Enabled</Ui> or <Ui>Not set up</Ui>. Changed your phone? Move the sign-in to the new one yourself:
            </p>
            <Steps>
                <li>
                    Click <Ui>Replace the authenticator</Ui>.
                </li>
                <li>
                    Enter a code from the previous authenticator. If the old phone is gone, enter one of the recovery codes. Click{" "}
                    <Ui>Continue</Ui>.
                </li>
                <li>
                    Scan the QR code with the new app and enter its first code in the <Ui>Code from the new app</Ui> field. You have 15
                    minutes; until then the previous authenticator works.
                </li>
                <li>
                    Click <Ui>Link the new authenticator</Ui> and save the 10 new recovery codes.
                </li>
            </Steps>
            <p>
                The previous authenticator and the old recovery codes stop working, the sign-ins on other devices end, and the passkeys
                stay. You get an email about the replacement.
            </p>
            <p>
                Neither the old phone nor recovery codes? Ask the administrator to reset the authenticator. At the next sign-in the cabinet
                first sends a code to your email and only then lets you link a new one: the password alone is not enough.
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
            <p>
                Before a passkey is removed the cabinet may ask for the second factor: a code from the app or another passkey.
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
            <h2>Emails about changes</h2>
            <p>
                The cabinet emails you when the password is changed, an authenticator is linked or reset, recovery codes are created or
                used, a passkey is added or removed, and when your right password and a wrong code are entered in a browser you have never
                signed in from (at most once a day). If it was not you, change the password and contact the administrator.
            </p>
        </>
    );
}
