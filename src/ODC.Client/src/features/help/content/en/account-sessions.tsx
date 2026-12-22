import { LogOut, Menu } from "lucide-react";
import { Icon } from "@/shared/ui/Icon";
import { Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-sessions" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>A sign-in works in the browser on the device where you signed in, and it ends automatically:</p>
            <ul>
                <li>
                    after <strong>1 hour of inactivity</strong> — when you do not move the pointer, touch the screen or type in any tab of
                    the cabinet. An open page alone does not prolong the sign-in;
                </li>
                <li>
                    no later than <strong>12 hours after sign-in</strong>, even if you have been working all the time — then just sign in
                    again;
                </li>
                <li>
                    when you close the browser, if you didn't check <Ui>Remember me on this device</Ui> when signing in.
                </li>
            </ul>
            <p>
                Two minutes before an idle sign-in ends the cabinet asks <Ui>Are you still here?</Ui> — move the pointer or click{" "}
                <Ui>Continue working</Ui>. Five minutes before the 12-hour limit it warns that the time is running out: save your work,
                because this limit cannot be extended.
            </p>
            <p>
                To sign out, click the sign-out button <Icon icon={LogOut} /> next to your name at the bottom of the side menu (on a phone —
                in the <Icon icon={Menu} /> menu) and confirm “Sign out of the cabinet?”. This signs you out of this browser only.
            </p>
            <p>
                To end your sign-ins on other devices — for example, if you forgot to sign out on someone else's computer — click{" "}
                <Ui>Sign out on other devices</Ui> in <Ui>Profile</Ui> → <Ui>Security</Ui> (see “
                <Ref to="profile-sessions">Signing out on other devices</Ref>”).
            </p>
            <p>
                Sign-ins on other devices end <strong>within seconds</strong>: the device can no longer open or change anything. Only new
                messages on a page that is already open may keep appearing for up to 5 minutes. This happens when you change your password
                or sign out on other devices, and also when an administrator blocks the account, resets the password or the authenticator,
                or signs out all of the user's sessions.
            </p>
        </>
    );
}
